/**
 * TurkiyeCitiesPackage.Geolocation — Tarayıcı İstemci Yardımcısı
 *
 * Kullanıcının konumunu giriş esnasında bilgilendirici bir pop-up ile onaylatır
 * ve oturum boyunca belirli aralıklarla sunucuya (/api/location/verify) göndererek
 * sürekli konum doğrulaması yapar.
 *
 * Ham koordinat tarayıcıda (localStorage/sessionStorage) saklanmaz; yalnızca anlık
 * doğrulama isteğinde sunucuya iletilir.
 *
 * Kullanım:
 *   <script src="/api/location/client.js"></script>
 *   <script>
 *     const monitor = TurkiyeGeolocation.start({
 *       verifyUrl: "/api/location/verify",
 *       intervalMs: 120000, // 2 dakikada bir sürekli doğrulama
 *       onStatusChange: (res) => { ... }
 *     });
 *   </script>
 */
(function (global) {
    "use strict";

    const DEFAULT_OPTIONS = {
        verifyUrl: "/api/location/verify",
        intervalMs: 120_000,           // 2 dakika (sunucudaki VerificationValidFor süresinden kısa olmalı)
        geolocationTimeoutMs: 15_000,
        enableHighAccuracy: true,
        showConsentPopup: true,        // Giriş esnasında bilgilendirici pop-up göster
        headers: {},                   // Örn. { Authorization: "Bearer ..." } veya CSRF başlığı
        credentials: "same-origin",    // Cookie tabanlı oturumlar için
        popupTitle: "Konum Doğrulaması Gerekli",
        popupMessage:
            "Görev yaptığınız il ve ilçeyi doğrulayabilmek için tarayıcınızdan konum izni istenecektir. " +
            "Konum bilginiz yalnızca atandığınız ilçe ile tutarlılık kontrolü için kullanılır ve ham koordinat olarak saklanmaz.",
        popupConfirmText: "Anladım, Konumumu Doğrula",
        popupCancelText: "Vazgeç",
        onStatusChange: null,          // (response) => void
        onError: null,                 // (error) => void
    };

    /**
     * Harici CSS/kütüphane gerektirmeyen, erişilebilir bilgilendirme pop-up'ı gösterir.
     * Kullanıcı onaylarsa true, vazgeçerse false döner.
     */
    function showConsentModal(opts) {
        return new Promise((resolve) => {
            const overlay = document.createElement("div");
            overlay.setAttribute("role", "dialog");
            overlay.setAttribute("aria-modal", "true");
            overlay.style.cssText =
                "position:fixed;inset:0;background:rgba(0,0,0,0.55);display:flex;" +
                "align-items:center;justify-content:center;z-index:99999;padding:16px;" +
                "font-family:system-ui,-apple-system,Segoe UI,Roboto,sans-serif;";

            const box = document.createElement("div");
            box.style.cssText =
                "background:#fff;color:#111;max-width:440px;width:100%;border-radius:12px;" +
                "padding:24px;box-shadow:0 20px 50px rgba(0,0,0,0.25);";

            const title = document.createElement("h3");
            title.textContent = opts.popupTitle;
            title.style.cssText = "margin:0 0 12px 0;font-size:18px;font-weight:600;";

            const body = document.createElement("p");
            body.textContent = opts.popupMessage;
            body.style.cssText = "margin:0 0 20px 0;font-size:14px;line-height:1.5;color:#444;";

            const actions = document.createElement("div");
            actions.style.cssText = "display:flex;gap:8px;justify-content:flex-end;";

            const cancelBtn = document.createElement("button");
            cancelBtn.type = "button";
            cancelBtn.textContent = opts.popupCancelText;
            cancelBtn.style.cssText =
                "padding:8px 14px;border-radius:8px;border:1px solid #d1d5db;" +
                "background:#fff;color:#374151;cursor:pointer;font-size:14px;";

            const confirmBtn = document.createElement("button");
            confirmBtn.type = "button";
            confirmBtn.textContent = opts.popupConfirmText;
            confirmBtn.style.cssText =
                "padding:8px 16px;border-radius:8px;border:none;" +
                "background:#2563eb;color:#fff;cursor:pointer;font-size:14px;font-weight:500;";

            function close(accepted) {
                overlay.remove();
                resolve(accepted);
            }

            cancelBtn.addEventListener("click", () => close(false));
            confirmBtn.addEventListener("click", () => close(true));

            actions.appendChild(cancelBtn);
            actions.appendChild(confirmBtn);
            box.appendChild(title);
            box.appendChild(body);
            box.appendChild(actions);
            overlay.appendChild(box);
            document.body.appendChild(overlay);
            confirmBtn.focus();
        });
    }

    /** Tarayıcıdan tek seferlik konum alır. */
    function getCurrentPosition(opts) {
        return new Promise((resolve, reject) => {
            if (!navigator.geolocation) {
                reject(new Error("Tarayıcı konum servisini (Geolocation API) desteklemiyor."));
                return;
            }
            navigator.geolocation.getCurrentPosition(resolve, reject, {
                enableHighAccuracy: opts.enableHighAccuracy,
                timeout: opts.geolocationTimeoutMs,
                maximumAge: 30_000,
            });
        });
    }

    /**
     * Sürekli konum doğrulama oturumunu başlatır.
     * @returns {{ verifyNow: () => Promise<any>, stop: () => void }}
     */
    function start(userOptions) {
        const opts = Object.assign({}, DEFAULT_OPTIONS, userOptions || {});
        let timerId = null;
        let stopped = false;

        async function verifyNow() {
            if (stopped) return null;
            try {
                const pos = await getCurrentPosition(opts);
                const payload = {
                    latitude: pos.coords.latitude,
                    longitude: pos.coords.longitude,
                    accuracyMeters: pos.coords.accuracy,
                };

                const response = await fetch(opts.verifyUrl, {
                    method: "POST",
                    credentials: opts.credentials,
                    headers: Object.assign({ "Content-Type": "application/json" }, opts.headers),
                    body: JSON.stringify(payload),
                });

                if (!response.ok) {
                    const text = await response.text();
                    throw new Error("Konum doğrulama isteği başarısız (" + response.status + "): " + text);
                }

                const data = await response.json();
                if (typeof opts.onStatusChange === "function") {
                    opts.onStatusChange(data);
                }
                return data;
            } catch (err) {
                if (typeof opts.onError === "function") {
                    opts.onError(err);
                }
                return null;
            }
        }

        function onVisibilityChange() {
            // Kullanıcı başka sekmeden geri döndüğünde konumu hemen tazele.
            if (!stopped && document.visibilityState === "visible") {
                verifyNow();
            }
        }

        async function begin() {
            if (opts.showConsentPopup) {
                const accepted = await showConsentModal(opts);
                if (!accepted || stopped) {
                    if (typeof opts.onError === "function") {
                        opts.onError(new Error("Kullanıcı konum doğrulama onayını vermedi."));
                    }
                    return;
                }
            }

            await verifyNow();
            if (stopped) return;

            timerId = global.setInterval(verifyNow, opts.intervalMs);
            document.addEventListener("visibilitychange", onVisibilityChange);
        }

        function stop() {
            stopped = true;
            if (timerId !== null) {
                global.clearInterval(timerId);
                timerId = null;
            }
            document.removeEventListener("visibilitychange", onVisibilityChange);
        }

        // Başlatmayı asenkron tetikle; çağıran taraf dönen nesneyle stop()/verifyNow() kullanabilir.
        begin();

        return { verifyNow, stop };
    }

    global.TurkiyeGeolocation = { start, showConsentModal };
})(window);
