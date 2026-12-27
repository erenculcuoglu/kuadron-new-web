// Kuadron kurumsal web sitesi: üst menü, tema, proje sektör filtresi, erişilebilir ürün sekmeleri (Reportql & TORK), modallar, karusel, basın arşivi ve form yönetimi.
(function () {
    'use strict';

    // 1. Tema Yönetimi (Açık / Koyu)
    var meta = document.querySelector('meta[name="color-scheme"]');
    function applyTheme(theme) {
        var value = theme === 'light' || theme === 'dark' ? theme : null;
        if (value) document.documentElement.dataset.theme = value;
        else delete document.documentElement.dataset.theme;
        if (meta) meta.content = value || 'light dark';
    }

    document.querySelectorAll('[data-theme-toggle]').forEach(function (button) {
        button.addEventListener('click', function () {
            var current = document.documentElement.dataset.theme ||
                (window.matchMedia('(prefers-color-scheme: dark)').matches ? 'dark' : 'light');
            var next = current === 'dark' ? 'light' : 'dark';
            applyTheme(next);
            try { localStorage.setItem('color-scheme', next); } catch (e) { }
        });
    });

    window.addEventListener('storage', function (event) {
        if (event.key === 'color-scheme' || event.key === null) applyTheme(event.newValue);
    });

    // 2. Üst Menü <details> Açılır Panelleri
    var disclosures = document.querySelectorAll('.nav-disclosure');
    disclosures.forEach(function (item) {
        item.addEventListener('toggle', function () {
            if (item.open) {
                disclosures.forEach(function (other) {
                    if (other !== item) other.open = false;
                });
            }
        });

        item.querySelectorAll('a[href]').forEach(function (link) {
            link.addEventListener('click', function () {
                item.open = false;
            });
        });
    });

    document.addEventListener('keydown', function (event) {
        if (event.key !== 'Escape') return;
        var active = document.activeElement;
        disclosures.forEach(function (item) {
            if (!item.open) return;
            item.open = false;
            if (active && item.contains(active)) {
                var summary = item.querySelector('summary');
                if (summary) summary.focus();
            }
        });
    });

    document.addEventListener('click', function (event) {
        disclosures.forEach(function (item) {
            if (event.target instanceof Node && !item.contains(event.target)) {
                item.open = false;
            }
        });
    });

    // 2a. Referans Şeridi Hareket Duraklat / Devam Ettir ([data-motion])
    document.querySelectorAll('[data-motion]').forEach(function (pause) {
        pause.addEventListener('click', function () {
            var partners = pause.closest('.partners');
            if (!partners) return;
            var paused = partners.classList.toggle('paused');
            pause.setAttribute('aria-pressed', String(paused));
            var isEn = document.documentElement.lang === 'en';
            pause.setAttribute('aria-label', paused
                ? (isEn ? 'Resume scrolling' : 'Hareketi devam ettir')
                : (isEn ? 'Pause scrolling' : 'Hareketi duraklat'));
        });
    });

    // 2b. Hash / Bölüm Bağlantılarında Hassas Kaydırma + Akordeon / Ürün Aktivasyonu
    function activateStageProductIfMatching(id) {
        if (!id) return;
        var stageTab = document.querySelector('[data-product-stage] [data-stage-product="' + CSS.escape(id) + '"]');
        if (stageTab && typeof stageTab.click === 'function') {
            stageTab.click();
        }
    }

    function scrollToHashTarget(hash, smooth) {
        if (!hash || hash === '#') return false;
        var id = decodeURIComponent(hash.replace(/^#/, ''));
        activateStageProductIfMatching(id);
        var target = document.getElementById(id);
        if (!target) return false;
        if (target.matches('details.case')) {
            target.open = true;
        }
        var header = document.querySelector('header');
        var headerOffset = (header ? header.getBoundingClientRect().height : 64) + 12;
        var top = Math.max(0, target.getBoundingClientRect().top + window.scrollY - headerOffset);
        var reduced = window.matchMedia('(prefers-reduced-motion: reduce)').matches;
        window.scrollTo({
            top: top,
            behavior: (smooth && !reduced) ? 'smooth' : 'instant'
        });
        return true;
    }

    document.querySelectorAll('a[href*="#"]').forEach(function (link) {
        link.addEventListener('click', function (event) {
            var rawHref = link.getAttribute('href');
            if (!rawHref) return;
            var url;
            try { url = new URL(rawHref, window.location.origin); } catch (e) { return; }
            var normCurrent = window.location.pathname.replace(/\/+$/, '') || '/';
            var normTarget = url.pathname.replace(/\/+$/, '') || '/';
            if (normCurrent !== normTarget || !url.hash) return;
            var targetId = decodeURIComponent(url.hash.replace(/^#/, ''));
            if (!document.getElementById(targetId)) return;
            event.preventDefault();
            var parentDialog = link.closest('dialog');
            if (parentDialog && parentDialog.open) {
                parentDialog.close();
                window.requestAnimationFrame(function () {
                    scrollToHashTarget(url.hash, true);
                    history.pushState(null, '', url.hash);
                });
            } else if (scrollToHashTarget(url.hash, true)) {
                history.pushState(null, '', url.hash);
            }
        });
    });

    if (window.location.hash) {
        window.requestAnimationFrame(function () {
            scrollToHashTarget(window.location.hash, false);
        });
        window.addEventListener('load', function () {
            scrollToHashTarget(window.location.hash, false);
        }, { once: true });
    }

    // 3. Native <dialog> Modallar ve Mobil Çekmece
    document.querySelectorAll('[data-open-dialog]').forEach(function (trigger) {
        trigger.addEventListener('click', function () {
            var targetId = trigger.getAttribute('data-open-dialog');
            if (!targetId) return;
            var dialog = document.getElementById(targetId);
            if (!dialog || typeof dialog.showModal !== 'function') return;
            dialog.showModal();
        });
    });

    document.querySelectorAll('dialog').forEach(function (dialog) {
        dialog.querySelectorAll('[data-close-dialog]').forEach(function (el) {
            el.addEventListener('click', function () { dialog.close(); });
        });

        if (!('closedBy' in HTMLDialogElement.prototype)) {
            dialog.addEventListener('click', function (event) {
                if (event.target !== dialog) return;
                var rect = dialog.getBoundingClientRect();
                var isDialogContent =
                    rect.top <= event.clientY &&
                    event.clientY <= rect.top + rect.height &&
                    rect.left <= event.clientX &&
                    event.clientX <= rect.left + rect.width;
                if (isDialogContent) return;
                dialog.close();
            });
        }
    });

    // 4. Birleşik WAI-ARIA Sekme Yöneticisi (İç İçe Sekme Güvenli + Klavye Desteği)
    document.querySelectorAll('[role="tablist"]').forEach(function (tablist) {
        var tabs = Array.prototype.filter.call(
            tablist.querySelectorAll('[role="tab"]'),
            function (tab) { return tab.closest('[role="tablist"]') === tablist; }
        );
        if (tabs.length === 0) return;

        var panels = tabs.map(function (tab) {
            var panelId = tab.getAttribute('aria-controls');
            return panelId ? document.getElementById(panelId) : null;
        });

        var rqlRoot = tablist.closest('[data-rql-console]');
        var rqlSqlEl = rqlRoot ? rqlRoot.querySelector('[data-rql-sql-code]') : null;
        var rqlBadgeEl = rqlRoot ? rqlRoot.querySelector('[data-rql-active-label]') : null;

        function selectTab(index) {
            var activeTab = tabs[index];
            tabs.forEach(function (tab, i) {
                var active = i === index;
                tab.classList.toggle('is-active', active);
                tab.setAttribute('aria-selected', active ? 'true' : 'false');
                tab.tabIndex = active ? 0 : -1;
            });
            panels.forEach(function (panel, i) {
                if (panel) panel.hidden = i !== index;
            });

            if (activeTab && rqlRoot) {
                var sqlText = activeTab.getAttribute('data-format-sql');
                var badgeText = activeTab.getAttribute('data-format-badge');
                if (rqlSqlEl && sqlText) rqlSqlEl.textContent = sqlText;
                if (rqlBadgeEl && badgeText) rqlBadgeEl.textContent = badgeText;
            }
        }

        tabs.forEach(function (tab, idx) {
            tab.addEventListener('click', function () { selectTab(idx); });
            tab.addEventListener('keydown', function (e) {
                var nextIndex = null;
                if (e.key === 'ArrowRight') nextIndex = (idx + 1) % tabs.length;
                else if (e.key === 'ArrowLeft') nextIndex = (idx - 1 + tabs.length) % tabs.length;
                else if (e.key === 'Home') nextIndex = 0;
                else if (e.key === 'End') nextIndex = tabs.length - 1;
                if (nextIndex === null) return;
                e.preventDefault();
                selectTab(nextIndex);
                if (tabs[nextIndex]) tabs[nextIndex].focus();
            });
        });
    });

    // 4b. Ana Sayfa Referans Projeler Sektör Filtresi (Tümü / Kamu & Federasyon / Kurumsal & Sanayi)
    document.querySelectorAll('[data-project-filter-root]').forEach(function (root) {
        var buttons = root.querySelectorAll('[data-project-filter]');
        var cards = root.querySelectorAll('[data-project-card]');
        var grid = root.querySelector('[data-project-grid]');
        var statusEl = root.querySelector('[data-project-filter-status]');
        var isEn = document.documentElement.lang === 'en';
        if (buttons.length === 0 || cards.length === 0) return;

        buttons.forEach(function (btn) {
            btn.addEventListener('click', function () {
                var filter = btn.getAttribute('data-project-filter') || 'all';
                var visible = 0;

                buttons.forEach(function (b) {
                    var active = b === btn;
                    b.classList.toggle('is-active', active);
                    b.setAttribute('aria-pressed', active ? 'true' : 'false');
                });

                cards.forEach(function (card) {
                    var sector = (card.getAttribute('data-project-sector') || '').toLowerCase();
                    var show = filter === 'all' || sector === filter;
                    card.hidden = !show;
                    if (show) visible++;
                });

                if (grid) {
                    grid.classList.toggle('is-filtered', filter !== 'all');
                    var first = grid.querySelector('details:not([hidden])');
                    if (first && !grid.querySelector('details[open]:not([hidden])')) {
                        first.open = true;
                    }
                }

                if (statusEl) {
                    statusEl.textContent = isEn
                        ? visible + ' projects displayed.'
                        : visible + ' proje listeleniyor.';
                }
            });
        });
    });

    // 5. Müşteri Deneyimleri Karuseli
    var track = document.querySelector('[data-testimonial-track]');
    var prev = document.querySelector('[data-testimonial-prev]');
    var next = document.querySelector('[data-testimonial-next]');
    if (track && prev && next) {
        var move = function (direction) {
            var firstWidth = track.firstElementChild ? track.firstElementChild.getBoundingClientRect().width : track.clientWidth;
            var trackStyle = window.getComputedStyle(track);
            var gap = parseFloat(trackStyle.columnGap || trackStyle.gap) || 0;
            track.scrollBy({
                left: direction * (firstWidth + gap),
                behavior: window.matchMedia('(prefers-reduced-motion: reduce)').matches ? 'instant' : 'smooth'
            });
        };
        var updateCarousel = function () {
            prev.disabled = track.scrollLeft < 2;
            next.disabled = track.scrollLeft + track.clientWidth >= track.scrollWidth - 2;
        };
        prev.addEventListener('click', function () { move(-1); });
        next.addEventListener('click', function () { move(1); });
        track.addEventListener('scroll', updateCarousel, { passive: true });
        if (typeof ResizeObserver !== 'undefined') {
            new ResizeObserver(updateCarousel).observe(track);
        }
        updateCarousel();
    }

    // 6. Basın Arşivi Arama ve Yıl Filtresi (/haberler ve /en/news)
    var pressSearch = document.getElementById('press-search');
    var yearBtns = document.querySelectorAll('[data-year-filter]');
    var pressItems = document.querySelectorAll('[data-press-item]');
    var pressEmpty = document.getElementById('press-empty-state');
    if (pressItems.length > 0) {
        var activeYear = 'all';
        var filterArchive = function () {
            var query = ((pressSearch && pressSearch.value) || '').trim().toLowerCase();
            var visibleCount = 0;
            pressItems.forEach(function (el) {
                var matchesYear = activeYear === 'all' || el.dataset.year === activeYear;
                var matchesQuery = !query || (el.dataset.search || '').includes(query);
                var show = matchesYear && matchesQuery;
                el.classList.toggle('hidden', !show);
                if (show) visibleCount++;
            });
            if (pressEmpty) pressEmpty.classList.toggle('hidden', visibleCount > 0);
        };
        if (pressSearch) pressSearch.addEventListener('input', filterArchive);
        yearBtns.forEach(function (btn) {
            btn.addEventListener('click', function () {
                activeYear = btn.getAttribute('data-year-filter') || 'all';
                yearBtns.forEach(function (b) {
                    var isCurrent = b === btn;
                    b.setAttribute('aria-pressed', isCurrent ? 'true' : 'false');
                    b.classList.toggle('is-active', isCurrent);
                });
                filterArchive();
            });
        });
    }

    // 7. Form Doğrulama ve Gönderim
    var touched = new WeakSet();
    function isField(target) {
        return (target instanceof HTMLInputElement || target instanceof HTMLTextAreaElement || target instanceof HTMLSelectElement)
            && target.classList.contains('k-input');
    }
    function updateField(field) {
        var invalid = !field.validity.valid;
        field.classList.toggle('user-invalid-fallback', invalid);
        field.classList.toggle('user-valid-fallback', !invalid && field.value !== '');
        field.setAttribute('aria-invalid', String(invalid));

        var errorId = field.getAttribute('aria-errormessage');
        if (!errorId) return;
        var descriptions = new Set((field.getAttribute('aria-describedby') || '').split(/\s+/).filter(Boolean));
        if (invalid) descriptions.add(errorId);
        else descriptions.delete(errorId);
        if (descriptions.size) field.setAttribute('aria-describedby', Array.from(descriptions).join(' '));
        else field.removeAttribute('aria-describedby');
    }

    document.addEventListener('blur', function (event) {
        if (!isField(event.target)) return;
        touched.add(event.target);
        updateField(event.target);
    }, true);

    document.addEventListener('input', function (event) {
        if (isField(event.target) && touched.has(event.target)) updateField(event.target);
    });

    document.addEventListener('change', function (event) {
        if (isField(event.target) && touched.has(event.target)) updateField(event.target);
    });

    document.addEventListener('invalid', function (event) {
        if (!isField(event.target)) return;
        touched.add(event.target);
        updateField(event.target);
    }, true);

    document.addEventListener('reset', function (event) {
        if (!(event.target instanceof HTMLFormElement)) return;
        Array.from(event.target.elements).forEach(function (field) {
            if (!isField(field)) return;
            touched.delete(field);
            field.classList.remove('user-invalid-fallback', 'user-valid-fallback');
            field.removeAttribute('aria-invalid');
            var errorId = field.getAttribute('aria-errormessage');
            var descriptions = (field.getAttribute('aria-describedby') || '').split(/\s+/)
                .filter(function (id) { return id && id !== errorId; });
            if (descriptions.length) field.setAttribute('aria-describedby', descriptions.join(' '));
            else field.removeAttribute('aria-describedby');
        });
    }, true);

    document.querySelectorAll('form[data-kuadron-form]').forEach(function (form) {
        var pending = false;
        var english = document.documentElement.lang === 'en';
        var feedback = form.querySelector('[data-form-feedback]');
        var showFeedback = function (message, state) {
            if (!feedback) return;
            feedback.setAttribute('role', state === 'error' ? 'alert' : 'status');
            feedback.setAttribute('aria-live', state === 'error' ? 'assertive' : 'polite');
            feedback.dataset.state = state;
            feedback.textContent = message;
            feedback.classList.remove('hidden');
        };

        form.addEventListener('submit', async function (event) {
            event.preventDefault();
            if (pending || !form.reportValidity()) return;
            var data = new FormData(form);
            if (data.get('_gotcha')) return;
            var endpoint = form.dataset.endpoint;

            if (!endpoint) {
                var lines = [];
                data.forEach(function (value, key) {
                    if (key !== '_gotcha' && typeof value === 'string' && value.trim()) {
                        lines.push(key + ': ' + value.trim());
                    }
                });
                var subject = english ? 'Kuadron website enquiry' : 'Kuadron web başvurusu';
                var email = form.dataset.fallbackEmail || 'info@kuadron.com';
                window.location.href = 'mailto:' + email + '?subject=' + encodeURIComponent(subject) + '&body=' + encodeURIComponent(lines.join('\n'));
                showFeedback(form.dataset.fallbackText || (english
                    ? 'Send the message from your email app. This site has not sent it.'
                    : 'Mesajı e-posta uygulamanızdan gönderin. Site üzerinden gönderilmedi.'), 'notice');
                return;
            }

            var button = form.querySelector('button[type="submit"]');
            var label = form.querySelector('[data-submit-label]');
            var originalLabel = form.dataset.submitText || (label && label.textContent) || '';
            pending = true;
            form.setAttribute('aria-busy', 'true');
            if (feedback) feedback.classList.add('hidden');
            if (button) button.disabled = true;
            if (label) label.textContent = form.dataset.submittingText || (english ? 'Sending…' : 'Gönderiliyor…');

            try {
                var response = await fetch(endpoint, {
                    method: 'POST',
                    headers: { Accept: 'application/json' },
                    body: data
                });
                if (!response.ok) throw new Error('Submission failed');
                form.reset();
                showFeedback(form.dataset.successText || (english ? 'Message received.' : 'Mesajınız alındı.'), 'success');
            } catch (err) {
                showFeedback(english
                    ? 'The message could not be sent. Your entries are still here. Try again or use the email link.'
                    : 'Mesaj gönderilemedi. Yazdıklarınız korundu. Tekrar deneyin veya e-posta bağlantısını kullanın.', 'error');
            } finally {
                pending = false;
                form.removeAttribute('aria-busy');
                if (button) button.disabled = false;
                if (label) label.textContent = originalLabel;
            }
        });
    });

    // 8. Çerez ve Analitik İzin Yönetimi
    var banner = document.getElementById('kuadron-cookie-banner');
    var consentKey = 'kuadron-analytics-consent';
    var gaId = (banner && banner.dataset.analyticsId) || '';
    var validId = /^G-[A-Z0-9]+$/.test(gaId);
    var loaded = false;

    function loadAnalytics() {
        if (loaded || !validId) return;
        loaded = true;
        window['ga-disable-' + gaId] = false;
        window.dataLayer = window.dataLayer || [];
        window.gtag = function () { window.dataLayer.push(arguments); };
        window.gtag('js', new Date());
        window.gtag('config', gaId);
        var script = document.createElement('script');
        script.async = true;
        script.src = 'https://www.googletagmanager.com/gtag/js?id=' + encodeURIComponent(gaId);
        document.head.appendChild(script);
    }

    function selectConsent(accepted) {
        try { localStorage.setItem(consentKey, accepted ? 'accepted' : 'rejected'); } catch (e) { }
        if (banner) banner.classList.add('hidden');
        if (accepted) loadAnalytics();
        else {
            window['ga-disable-' + gaId] = true;
            if (loaded) window.location.reload();
        }
    }

    var savedConsent = null;
    try { savedConsent = localStorage.getItem(consentKey); } catch (e) { }
    if (savedConsent === 'accepted') loadAnalytics();
    else if (savedConsent !== 'rejected' && validId && banner) banner.classList.remove('hidden');

    if (banner) {
        var acceptBtn = banner.querySelector('[data-cookie-accept]');
        var rejectBtn = banner.querySelector('[data-cookie-reject]');
        if (acceptBtn) acceptBtn.addEventListener('click', function () { selectConsent(true); });
        if (rejectBtn) rejectBtn.addEventListener('click', function () { selectConsent(false); });
    }

    document.querySelectorAll('[data-cookie-settings]').forEach(function (button) {
        button.addEventListener('click', function () {
            if (!banner) return;
            banner.classList.remove('hidden');
            var firstBtn = banner.querySelector('button');
            if (firstBtn) firstBtn.focus();
        });
    });

    // 9. Enerjim Sensin Çift Medya (Monokrom Belgesel Video + Final Sahnesi)
    var prefersReducedMotion = window.matchMedia && window.matchMedia('(prefers-reduced-motion: reduce)').matches;
    document.querySelectorAll('[data-announcement-reel]').forEach(function (reel) {
        var tabs = Array.prototype.slice.call(reel.querySelectorAll('[data-reel-tab]'));
        var views = Array.prototype.slice.call(reel.querySelectorAll('[data-reel-view]'));
        var videoPanel = reel.querySelector('[data-reel-view="video"]');
        var video = reel.querySelector('[data-reel-video]');
        var toggleBtn = reel.querySelector('[data-reel-toggle]');
        var statusEl = reel.querySelector('[data-reel-status]');
        var userPaused = prefersReducedMotion;
        var activeTab = 'video';
        var inViewport = true;

        function syncVideoUi(paused) {
            if (videoPanel) {
                videoPanel.classList.toggle('is-paused', paused);
                videoPanel.setAttribute('data-reel-paused', paused ? 'true' : 'false');
            }
            if (toggleBtn) {
                toggleBtn.setAttribute('aria-pressed', paused ? 'true' : 'false');
                var nextLabel = paused
                    ? (toggleBtn.getAttribute('data-play-label') || 'Play video')
                    : (toggleBtn.getAttribute('data-pause-label') || 'Pause video');
                toggleBtn.setAttribute('aria-label', nextLabel);
            }
            if (statusEl) {
                statusEl.textContent = paused
                    ? (statusEl.getAttribute('data-paused-label') || 'PAUSED')
                    : (statusEl.getAttribute('data-playing-label') || 'REC');
            }
        }

        function safePlay() {
            if (!video) return;
            var p = video.play();
            if (p && typeof p.then === 'function') {
                p.then(function () { syncVideoUi(false); }).catch(function () { syncVideoUi(true); });
            } else {
                syncVideoUi(video.paused);
            }
        }

        function updatePlayback() {
            if (!video) return;
            if (activeTab === 'video' && inViewport && !userPaused) {
                safePlay();
            } else {
                video.pause();
                syncVideoUi(true);
            }
        }

        function activateTab(key, focusTab) {
            activeTab = key;
            tabs.forEach(function (btn) {
                var isCurrent = btn.getAttribute('data-reel-tab') === key;
                btn.setAttribute('aria-selected', isCurrent ? 'true' : 'false');
                btn.setAttribute('tabindex', isCurrent ? '0' : '-1');
                btn.classList.toggle('is-active', isCurrent);
                if (isCurrent && focusTab) btn.focus();
            });
            views.forEach(function (panel) {
                var match = panel.getAttribute('data-reel-view') === key;
                panel.hidden = !match;
            });
            updatePlayback();
        }

        tabs.forEach(function (btn, idx) {
            btn.addEventListener('click', function () {
                activateTab(btn.getAttribute('data-reel-tab') || 'video', false);
            });
            btn.addEventListener('keydown', function (e) {
                if (e.key === 'ArrowRight' || e.key === 'ArrowLeft') {
                    e.preventDefault();
                    var nextIdx = (idx + (e.key === 'ArrowRight' ? 1 : -1) + tabs.length) % tabs.length;
                    activateTab(tabs[nextIdx].getAttribute('data-reel-tab') || 'video', true);
                }
            });
        });

        if (toggleBtn && video) {
            toggleBtn.addEventListener('click', function () {
                if (video.paused) {
                    userPaused = false;
                    safePlay();
                } else {
                    userPaused = true;
                    video.pause();
                    syncVideoUi(true);
                }
            });
        }

        if (video) {
            video.addEventListener('play', function () { syncVideoUi(false); });
            video.addEventListener('pause', function () { syncVideoUi(true); });
            if (prefersReducedMotion) {
                video.removeAttribute('autoplay');
                video.pause();
                syncVideoUi(true);
            } else {
                syncVideoUi(false);
            }
        }

        if (video && 'IntersectionObserver' in window) {
            var observer = new IntersectionObserver(function (entries) {
                entries.forEach(function (entry) {
                    inViewport = entry.isIntersecting;
                    updatePlayback();
                });
            }, { threshold: 0.15 });
            observer.observe(reel);
        }
    });
})();
