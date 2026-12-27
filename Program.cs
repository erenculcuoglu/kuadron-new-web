using System.IO.Compression;
using System.Net.Mail;
using System.Threading.RateLimiting;
using Kuadron.Web.Components;
using Kuadron.Web.Services;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Components.Forms;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.ResponseCompression;
using Microsoft.AspNetCore.StaticFiles;

var builder = WebApplication.CreateBuilder(args);

builder.WebHost.ConfigureKestrel(options =>
{
    options.AddServerHeader = false;
});

builder.Services.AddHttpContextAccessor();
builder.Services.Configure<SmtpOptions>(builder.Configuration.GetSection("Smtp"));
builder.Services.AddSingleton<SiteDataService>();
builder.Services.AddSingleton<ContactMailService>();
builder.Services.AddRazorComponents();
// Pure read-only Blazor Static SSR (zero <EditForm>/<AntiforgeryToken>; /api/contact enforces Same-Origin + RateLimiter).
// Prevents .NET 8 Blazor SSR from injecting Set-Cookie + Cache-Control: no-cache, no-store on GET pages so OutputCache & CDN caching work.
builder.Services.AddSingleton<IAntiforgery, StaticSsrNoOpAntiforgery>();
builder.Services.AddScoped<AntiforgeryStateProvider, StaticSsrAntiforgeryStateProvider>();

builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
});

builder.Services.AddHsts(options =>
{
    options.MaxAge = TimeSpan.FromDays(365);
    options.IncludeSubDomains = true;
});

builder.Services.AddResponseCompression(options =>
{
    options.EnableForHttps = true;
    options.Providers.Add<BrotliCompressionProvider>();
    options.Providers.Add<GzipCompressionProvider>();
    options.MimeTypes = ResponseCompressionDefaults.MimeTypes.Concat(
    [
        "image/svg+xml",
        "application/manifest+json",
        "application/xml",
        "text/xml",
        "text/javascript",
        "application/javascript",
        "text/markdown"
    ]).Distinct(StringComparer.OrdinalIgnoreCase);
});

builder.Services.Configure<BrotliCompressionProviderOptions>(options =>
{
    options.Level = CompressionLevel.Fastest;
});

builder.Services.Configure<GzipCompressionProviderOptions>(options =>
{
    options.Level = CompressionLevel.Optimal;
});

builder.Services.AddOutputCache(options =>
{
    options.AddPolicy("PublicPages", policy => policy.Expire(TimeSpan.FromMinutes(5)));
});

builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.OnRejected = async (context, token) =>
    {
        context.HttpContext.Response.ContentType = "application/json; charset=utf-8";
        context.HttpContext.Response.Headers.RetryAfter = "300";
        context.HttpContext.Response.Headers.CacheControl = "no-store";
        await context.HttpContext.Response.WriteAsJsonAsync(
            new { ok = false, error = "Çok fazla istek gönderildi. Lütfen birkaç dakika sonra tekrar deneyin." },
            token);
    };

    options.AddPolicy("contact-limit", httpContext =>
    {
        var clientIp = httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown";
        return RateLimitPartition.GetFixedWindowLimiter(
            partitionKey: clientIp,
            factory: _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = 5,
                Window = TimeSpan.FromMinutes(5),
                QueueLimit = 0,
                AutoReplenishment = true
            });
    });
});

var app = builder.Build();

app.UseForwardedHeaders();

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/404");
    app.UseHsts();
}

// Security headers + clean Cache-Control on public HTML responses
app.Use(async (context, next) =>
{
    var headers = context.Response.Headers;
    headers["X-Content-Type-Options"] = "nosniff";
    headers["X-Frame-Options"] = "SAMEORIGIN";
    headers["Referrer-Policy"] = "strict-origin-when-cross-origin";
    headers["Permissions-Policy"] = "camera=(), microphone=(), geolocation=(), payment=(), usb=()";
    headers["Cross-Origin-Opener-Policy"] = "same-origin";
    headers["X-Permitted-Cross-Domain-Policies"] = "none";

    var csp = "default-src 'self'; " +
              "base-uri 'self'; " +
              "object-src 'none'; " +
              "frame-ancestors 'self'; " +
              "form-action 'self'; " +
              "script-src 'self' 'unsafe-inline' https://www.googletagmanager.com; " +
              "style-src 'self' 'unsafe-inline' https://fonts.googleapis.com; " +
              "font-src 'self' https://fonts.gstatic.com data:; " +
              "img-src 'self' data: https:; " +
              "media-src 'self'; " +
              "connect-src 'self' https://www.google-analytics.com https://region1.google-analytics.com https://www.googletagmanager.com; " +
              "manifest-src 'self'";
    if (context.Request.IsHttps)
    {
        csp += "; upgrade-insecure-requests";
    }
    headers["Content-Security-Policy"] = csp;

    context.Response.OnStarting(() =>
    {
        var method = context.Request.Method;
        var isReadMethod = HttpMethods.IsGet(method) || HttpMethods.IsHead(method);
        var contentType = context.Response.ContentType ?? "";
        var isHtml = contentType.StartsWith("text/html", StringComparison.OrdinalIgnoreCase);

        if (isHtml)
        {
            var siteData = context.RequestServices.GetRequiredService<SiteDataService>();
            var effectivePath = SiteDataService.GetEffectivePath(context);
            context.Response.Headers.ContentLanguage = siteData.DetectLocale(effectivePath);
            context.Response.Headers["Link"] = "<https://www.kuadron.com/llms.txt>; rel=\"alternate\"; type=\"text/plain\"";
        }

        if (context.Response.StatusCode == StatusCodes.Status404NotFound ||
            context.Request.Path.Equals("/404", StringComparison.OrdinalIgnoreCase))
        {
            context.Response.Headers.CacheControl = "no-store";
        }
        else if (isReadMethod &&
                 isHtml &&
                 context.Response.StatusCode == StatusCodes.Status200OK &&
                 !context.Response.Headers.ContainsKey("Set-Cookie") &&
                 string.IsNullOrEmpty(context.Response.Headers.CacheControl))
        {
            context.Response.Headers.CacheControl = "public, max-age=300, stale-while-revalidate=60";
        }

        return Task.CompletedTask;
    });

    await next();
});

app.UseResponseCompression();

// Pre-index available AVIF variants under wwwroot/uploads for zero-overhead content negotiation
var avifVariants = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
var uploadsRoot = Path.Combine(app.Environment.WebRootPath ?? "", "uploads");
if (Directory.Exists(uploadsRoot))
{
    foreach (var file in Directory.EnumerateFiles(uploadsRoot, "*.avif", SearchOption.AllDirectories))
    {
        var rel = Path.GetRelativePath(app.Environment.WebRootPath!, file).Replace('\\', '/');
        avifVariants.Add("/" + rel);
    }
}

// Transparent Accept: image/avif negotiation for /uploads/*.jpg (preserves original URLs & OG JPEG compatibility)
app.Use(async (context, next) =>
{
    if (HttpMethods.IsGet(context.Request.Method) || HttpMethods.IsHead(context.Request.Method))
    {
        var path = context.Request.Path.Value ?? "";
        if (path.StartsWith("/uploads/", StringComparison.OrdinalIgnoreCase) &&
            path.EndsWith(".jpg", StringComparison.OrdinalIgnoreCase) &&
            !path.Equals("/uploads/og-kuadron.jpg", StringComparison.OrdinalIgnoreCase))
        {
            var avifPath = string.Concat(path.AsSpan(0, path.Length - 4), ".avif");
            if (avifVariants.Contains(avifPath))
            {
                context.Response.Headers.Append("Vary", "Accept");
                var accept = context.Request.Headers.Accept.ToString();
                if (accept.Contains("image/avif", StringComparison.OrdinalIgnoreCase))
                {
                    context.Request.Path = avifPath;
                }
            }
        }
    }

    await next();
});

var contentTypeProvider = new FileExtensionContentTypeProvider();
contentTypeProvider.Mappings[".txt"] = "text/plain; charset=utf-8";
contentTypeProvider.Mappings[".avif"] = "image/avif";
contentTypeProvider.Mappings[".webp"] = "image/webp";
contentTypeProvider.Mappings[".svgz"] = "image/svg+xml";
contentTypeProvider.Mappings[".webmanifest"] = "application/manifest+json";
contentTypeProvider.Mappings[".woff2"] = "font/woff2";
contentTypeProvider.Mappings[".mp4"] = "video/mp4";

app.UseStaticFiles(new StaticFileOptions
{
    ContentTypeProvider = contentTypeProvider,
    OnPrepareResponse = ctx =>
    {
        var path = ctx.Context.Request.Path.Value ?? "";
        var hasVersionQuery = ctx.Context.Request.Query.ContainsKey("v");

        if (path.Equals("/robots.txt", StringComparison.OrdinalIgnoreCase) ||
            path.Equals("/sitemap.xml", StringComparison.OrdinalIgnoreCase) ||
            path.Equals("/llms.txt", StringComparison.OrdinalIgnoreCase) ||
            path.Equals("/llms-full.txt", StringComparison.OrdinalIgnoreCase))
        {
            ctx.Context.Response.Headers.CacheControl = "public, max-age=3600";
        }
        else if (path.EndsWith(".mp4", StringComparison.OrdinalIgnoreCase))
        {
            ctx.Context.Response.Headers.CacheControl = "public, max-age=2592000";
        }
        else if (hasVersionQuery ||
                 path.StartsWith("/assets/icons/", StringComparison.OrdinalIgnoreCase) ||
                 path.StartsWith("/assets/fonts/", StringComparison.OrdinalIgnoreCase))
        {
            ctx.Context.Response.Headers.CacheControl = "public, max-age=31536000, immutable";
        }
        else
        {
            ctx.Context.Response.Headers.CacheControl = "public, max-age=604800, stale-while-revalidate=86400";
        }
    }
});

// Legacy .html / old slug 301 redirects (canonical policy: no trailing slash except "/")
var legacyRedirects = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
{
    ["/index.html"] = "/",
    ["/hakkimizda.html"] = "/hakkimizda",
    ["/bayilik.html"] = "/",
    ["/haberler.html"] = "/haberler",
    ["/yazilim-gelistirme.html"] = "/yazilim-gelistirme",
    ["/urun-gelistirme-ve-pazarlama.html"] = "/urun-gelistirme",
    ["/urun-gelistirme-ve-pazarlama"] = "/urun-gelistirme",
    ["/dijital-donusum-danismanligi.html"] = "/dijital-donusum-ve-yz-danismanligi",
    ["/dijital-donusum-danismanligi"] = "/dijital-donusum-ve-yz-danismanligi",
    ["/cerez-politikasi.html"] = "/cerez-politikasi",
    ["/en/index.html"] = "/en",
    ["/en/about-us.html"] = "/en/about-us",
    ["/en/franchising.html"] = "/en",
    ["/en/news.html"] = "/en/news",
    ["/en/software-development.html"] = "/en/software-development",
    ["/en/product-development-and-marketing.html"] = "/en/product-development",
    ["/en/product-development-and-marketing"] = "/en/product-development",
    ["/en/digital-transformation-consultancy.html"] = "/en/digital-transformation-and-ai-consultancy",
    ["/en/digital-transformation-consultancy"] = "/en/digital-transformation-and-ai-consultancy",
    ["/en/cookie-policy.html"] = "/en/cookie-policy",
};

app.Use(async (context, next) =>
{
    var reqPath = context.Request.Path.Value ?? "/";
    var trimmed = reqPath.Length > 1 ? reqPath.TrimEnd('/') : reqPath;
    if (string.IsNullOrEmpty(trimmed))
    {
        trimmed = "/";
    }

    var query = context.Request.QueryString.Value ?? "";

    if (legacyRedirects.TryGetValue(trimmed, out var target))
    {
        context.Response.Redirect(target + query, permanent: true);
        return;
    }

    // Canonical URL enforcement: 301 strip trailing slash for GET/HEAD non-root, non-API paths
    if ((HttpMethods.IsGet(context.Request.Method) || HttpMethods.IsHead(context.Request.Method)) &&
        reqPath.Length > 1 &&
        reqPath.EndsWith('/') &&
        !reqPath.StartsWith("/api/", StringComparison.OrdinalIgnoreCase))
    {
        context.Response.Redirect(trimmed + query, permanent: true);
        return;
    }

    await next();
});

// Support HEAD requests on Blazor SSR routes (prevents 405 for monitors & link checkers)
app.Use(async (context, next) =>
{
    if (HttpMethods.IsHead(context.Request.Method) &&
        !context.Request.Path.StartsWithSegments("/api", StringComparison.OrdinalIgnoreCase))
    {
        var originalBody = context.Response.Body;
        context.Request.Method = HttpMethods.Get;
        context.Response.Body = Stream.Null;
        try
        {
            await next();
        }
        finally
        {
            context.Request.Method = HttpMethods.Head;
            context.Response.Body = originalBody;
        }
        return;
    }

    await next();
});

app.UseStatusCodePagesWithReExecute("/404");

app.UseRouting();

// Ensure direct /404 hits return HTTP 404 (not 200) and are never cached
app.Use(async (context, next) =>
{
    if (context.Request.Path.Equals("/404", StringComparison.OrdinalIgnoreCase))
    {
        var statusCodeFeature = context.Features.Get<IStatusCodePagesFeature>();
        if (statusCodeFeature is not null)
        {
            statusCodeFeature.Enabled = false;
        }

        context.Response.StatusCode = StatusCodes.Status404NotFound;
        context.Response.Headers.CacheControl = "no-store";
    }

    await next();
});

app.UseRateLimiter();
app.UseOutputCache();
app.UseAntiforgery();

app.MapPost("/api/contact", async (HttpContext http, ContactMailService mailService, CancellationToken ct) =>
{
    http.Response.Headers.CacheControl = "no-store";

    // Same-origin CSRF guard for browser POSTs
    var originHeader = http.Request.Headers.Origin.ToString();
    if (!string.IsNullOrWhiteSpace(originHeader))
    {
        if (!Uri.TryCreate(originHeader, UriKind.Absolute, out var originUri) ||
            !string.Equals(originUri.Host, http.Request.Host.Host, StringComparison.OrdinalIgnoreCase))
        {
            return Results.Json(new { ok = false, error = "Geçersiz istek kaynağı." }, statusCode: StatusCodes.Status403Forbidden);
        }
    }

    if (http.Request.ContentLength is > 32_768)
    {
        return Results.Json(new { ok = false, error = "İstek boyutu sınırı aşıldı." }, statusCode: StatusCodes.Status413PayloadTooLarge);
    }

    if (!http.Request.HasFormContentType)
    {
        return Results.BadRequest(new { ok = false, error = "Invalid form content type." });
    }

    var form = await http.Request.ReadFormAsync(ct);

    // Honeypot spam filter
    if (!string.IsNullOrWhiteSpace(form["_gotcha"]))
    {
        return Results.Ok(new { ok = true, spamFiltered = true });
    }

    var name = form["name"].ToString().Trim();
    var email = form["email"].ToString().Trim();
    var phone = form["phone"].ToString().Trim();
    var message = form["message"].ToString().Trim();
    var companyCity = form["company_city"].ToString().Trim();

    if (name.Length < 2 || name.Length > 120)
    {
        return Results.BadRequest(new { ok = false, error = "Lütfen geçerli bir isim ve soyisim girin." });
    }

    if (email.Length < 5 || email.Length > 254 ||
        email.Contains('\r') || email.Contains('\n') ||
        !MailAddress.TryCreate(email, out _))
    {
        return Results.BadRequest(new { ok = false, error = "Lütfen geçerli bir e-posta adresi girin." });
    }

    if (phone.Length > 40)
    {
        return Results.BadRequest(new { ok = false, error = "Telefon numarası çok uzun." });
    }

    if (companyCity.Length > 160)
    {
        return Results.BadRequest(new { ok = false, error = "Firma / şehir bilgisi çok uzun." });
    }

    var isModalApplication = !string.IsNullOrWhiteSpace(companyCity);
    if (!isModalApplication && (message.Length < 5 || message.Length > 2000))
    {
        return Results.BadRequest(new { ok = false, error = "Lütfen mesajınızı girin (en az 5 karakter)." });
    }

    if (isModalApplication && message.Length > 2000)
    {
        return Results.BadRequest(new { ok = false, error = "Mesaj alanı 2000 karakteri aşamaz." });
    }

    var referer = http.Request.Headers.Referer.ToString();
    var clientIp = http.Connection.RemoteIpAddress?.ToString();

    var submission = new ContactSubmission(
        Name: name,
        Email: email,
        Phone: string.IsNullOrWhiteSpace(phone) ? null : phone,
        Message: string.IsNullOrWhiteSpace(message) ? null : message,
        CompanyCity: string.IsNullOrWhiteSpace(companyCity) ? null : companyCity,
        PageUrl: string.IsNullOrWhiteSpace(referer) ? null : referer,
        ClientIp: clientIp);

    var result = await mailService.SendAsync(submission, ct);
    if (!result.Success)
    {
        return Results.Json(
            new { ok = false, error = result.ErrorMessage ?? "E-posta gönderilemedi." },
            statusCode: StatusCodes.Status502BadGateway);
    }

    return Results.Ok(new { ok = true, delivery = result.DeliveryMode });
})
.RequireRateLimiting("contact-limit")
.DisableAntiforgery();

app.MapRazorComponents<App>()
    .DisableAntiforgery()
    .CacheOutput("PublicPages");

app.Run();

internal sealed class StaticSsrAntiforgeryStateProvider : AntiforgeryStateProvider
{
    public override AntiforgeryRequestToken? GetAntiforgeryToken() => null;
}

internal sealed class StaticSsrNoOpAntiforgery : IAntiforgery
{
    private static readonly AntiforgeryTokenSet EmptyTokens =
        new(requestToken: "", cookieToken: null, formFieldName: "__RequestVerificationToken", headerName: "RequestVerificationToken");

    public AntiforgeryTokenSet GetAndStoreTokens(HttpContext httpContext) => EmptyTokens;

    public AntiforgeryTokenSet GetTokens(HttpContext httpContext) => EmptyTokens;

    public Task<bool> IsRequestValidAsync(HttpContext httpContext) => Task.FromResult(false);

    public void SetCookieTokenAndHeader(HttpContext httpContext) { }

    public Task ValidateRequestAsync(HttpContext httpContext) =>
        throw new AntiforgeryValidationException("Antiforgery validation is disabled for read-only SSR pages.");
}
