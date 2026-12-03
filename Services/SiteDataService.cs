using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text.Json;
using Kuadron.Web.Models;
using Microsoft.AspNetCore.Diagnostics;

namespace Kuadron.Web.Services;

public sealed class SiteDataService
{
    public const string SiteOrigin = "https://www.kuadron.com";

    private readonly IWebHostEnvironment _env;
    private readonly SiteContentBundle _siteBundle;
    private readonly PressArchiveBundle _pressBundle;
    private readonly ConcurrentDictionary<string, (DateTime LastWriteUtc, string Hash)> _assetVersions = new(StringComparer.OrdinalIgnoreCase);

    public SiteDataService(IWebHostEnvironment env)
    {
        _env = env;
        var jsonOptions = new JsonSerializerOptions
        {
            PropertyNameCaseInsensitive = true
        };

        var dataDir = Path.Combine(env.ContentRootPath, "Data");
        _siteBundle = JsonSerializer.Deserialize<SiteContentBundle>(
            File.ReadAllText(Path.Combine(dataDir, "site-content.json")), jsonOptions) ?? new();

        _pressBundle = JsonSerializer.Deserialize<PressArchiveBundle>(
            File.ReadAllText(Path.Combine(dataDir, "press-archive.json")), jsonOptions) ?? new();
    }

    public CompanyInfoModel Company => _siteBundle.Company;
    public IReadOnlyList<RoutePairModel> Routes => _siteBundle.Routes;

    public static string GetEffectivePath(HttpContext? httpContext)
    {
        if (httpContext is null) return "/";
        var reExecute = httpContext.Features.Get<IStatusCodeReExecuteFeature>();
        if (!string.IsNullOrWhiteSpace(reExecute?.OriginalPath))
        {
            return reExecute.OriginalPath;
        }
        return httpContext.Request.Path.Value ?? "/";
    }

    public string DetectLocale(string pathname)
    {
        if (string.IsNullOrWhiteSpace(pathname)) return "tr";
        var clean = pathname.Split('?', '#')[0];
        return clean.Equals("/en", StringComparison.OrdinalIgnoreCase)
            || clean.StartsWith("/en/", StringComparison.OrdinalIgnoreCase)
            ? "en"
            : "tr";
    }

    public LocaleSiteContent GetLocale(string lang) =>
        _siteBundle.Content.TryGetValue(lang == "en" ? "en" : "tr", out var content)
            ? content
            : _siteBundle.Content["tr"];

    public IReadOnlyList<PressArchiveItem> GetPressArchive(string lang) =>
        lang == "en" ? _pressBundle.En : _pressBundle.Tr;

    public static string NormalizePath(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) return "/";
        var clean = path.Split('?', '#')[0].TrimEnd('/');
        return string.IsNullOrEmpty(clean) ? "/" : clean;
    }

    /// <summary>
    /// Canonical path policy: NO trailing slash except root "/".
    /// </summary>
    public static string CanonicalPath(string path) => NormalizePath(path);

    public bool HasBilingualAlternate(string pathname)
    {
        var norm = NormalizePath(pathname);
        return _siteBundle.Routes.Any(pair =>
            string.Equals(NormalizePath(pair.Tr), norm, StringComparison.OrdinalIgnoreCase) ||
            string.Equals(NormalizePath(pair.En), norm, StringComparison.OrdinalIgnoreCase));
    }

    public string GetAlternateUrl(string pathname, string targetLang)
    {
        var norm = NormalizePath(pathname);
        foreach (var pair in _siteBundle.Routes)
        {
            if (string.Equals(NormalizePath(pair.Tr), norm, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(NormalizePath(pair.En), norm, StringComparison.OrdinalIgnoreCase))
            {
                return NormalizePath(targetLang == "tr" ? pair.Tr : pair.En);
            }
        }
        return targetLang == "tr" ? "/" : "/en";
    }

    /// <summary>
    /// Computes a short content hash for a static file under wwwroot (auto-refreshes if mtime changes).
    /// Returns a URL-safe version query value for cache-busting (e.g. "css/site.css?v=&lt;hash&gt;").
    /// </summary>
    public string GetAssetVersion(string webPath)
    {
        if (string.IsNullOrWhiteSpace(webPath) || string.IsNullOrEmpty(_env.WebRootPath))
        {
            return "1";
        }

        var relative = webPath.Split('?', '#')[0].TrimStart('/').Replace('/', Path.DirectorySeparatorChar);
        var fullPath = Path.GetFullPath(Path.Combine(_env.WebRootPath, relative));
        var webRootFull = Path.GetFullPath(_env.WebRootPath);

        if (!fullPath.StartsWith(webRootFull, StringComparison.OrdinalIgnoreCase) || !File.Exists(fullPath))
        {
            return "1";
        }

        var lastWriteUtc = File.GetLastWriteTimeUtc(fullPath);
        if (_assetVersions.TryGetValue(fullPath, out var cached) && cached.LastWriteUtc == lastWriteUtc)
        {
            return cached.Hash;
        }

        using var stream = File.OpenRead(fullPath);
        var hashBytes = SHA256.HashData(stream);
        var shortHash = Convert.ToHexString(hashBytes, 0, 6).ToLowerInvariant();
        _assetVersions[fullPath] = (lastWriteUtc, shortHash);
        return shortHash;
    }

    public string GetVersionedAssetPath(string webPath)
    {
        var clean = webPath.Split('?', '#')[0];
        return $"{clean}?v={GetAssetVersion(clean)}";
    }
}
