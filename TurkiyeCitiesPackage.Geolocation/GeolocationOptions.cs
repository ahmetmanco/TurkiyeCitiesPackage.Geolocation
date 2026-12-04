namespace TurkiyeCitiesPackage.Geolocation;

/// <summary>Konum çözümleme ve sürekli konum doğrulama ayarları.</summary>
public sealed class GeolocationOptions
{
    // --- Sağlayıcı ayarları --------------------------------------------------

    /// <summary>
    /// Nominatim yapılandırıldı mı?
    /// <see cref="UseNominatim"/> çağrılmadıysa paket tamamen çevrimdışı gömülü sınır poligonlarını kullanır.
    /// </summary>
    public bool IsNominatimConfigured { get; private set; }

    /// <summary>
    /// Gömülü sınır verisinde bulunmayan nadir ilçelerde doğrulama için
    /// Nominatim yedek sağlayıcısına düşülsün mü? Varsayılan: <c>false</c> (gizlilik gereği
    /// koordinatın dışarı çıkmaması için açıkça etkinleştirilmelidir).
    /// </summary>
    public bool EnableNominatimFallback { get; set; }

    /// <summary>Nominatim taban adresi. Varsayılan: genel OpenStreetMap sunucusu.</summary>
    public string NominatimBaseUrl { get; set; } = "https://nominatim.openstreetmap.org/";

    /// <summary>Nominatim için zorunlu User-Agent. Örnek: <c>MyApp/1.0 (contact@example.com)</c>.</summary>
    public string NominatimUserAgent { get; set; } = string.Empty;

    /// <summary>Nominatim isteği zaman aşımı. Varsayılan 10 saniye.</summary>
    public TimeSpan RequestTimeout { get; set; } = TimeSpan.FromSeconds(10);

    /// <summary>
    /// Hibrit mod etkin mi?
    /// <see cref="UseHybridNominatim"/> çağrıldığında il/ilçe çevrimdışı gömülü poligonlarla çözülür,
    /// mahalle/köy bilgisi ise kısa zaman aşımı ve bellek önbelleğiyle Nominatim'den zenginleştirilir.
    /// </summary>
    public bool IsHybridModeEnabled { get; private set; }

    /// <summary>
    /// Hibrit modda mahalle zenginleştirmesi için üst zaman aşımı.
    /// Aşılırsa çevrimdışı il/ilçe sonucu döndürülür. Varsayılan: 3 saniye.
    /// </summary>
    public TimeSpan NeighborhoodEnrichmentTimeout { get; set; } = TimeSpan.FromSeconds(3);

    /// <summary>
    /// Hibrit modda yakın koordinatlar (~110 m ızgara) için bellek önbelleği süresi.
    /// <see cref="TimeSpan.Zero"/> verilirse önbellekleme kapatılır. Varsayılan: 30 dakika.
    /// </summary>
    public TimeSpan NeighborhoodCacheDuration { get; set; } = TimeSpan.FromMinutes(30);

    // --- Doğrulama toleransları ve sürekli kontrol ayarları ------------------

    /// <summary>
    /// İlçe sınırının hemen dışındaki GPS sapmalarını <c>Mismatch</c> yerine <c>Inconclusive</c>
    /// saymak için taban tolerans mesafesi (metre). Varsayılan: 300 m.
    /// </summary>
    public double BoundaryToleranceMeters { get; set; } = 300;

    /// <summary>
    /// Cihazın bildirdiği doğruluk yarıçapının (<c>coords.accuracy</c>) sınır toleransına
    /// katkısı için üst sınır (metre). Varsayılan: 1500 m.
    /// </summary>
    public double MaxAccuracyAllowanceMeters { get; set; } = 1500;

    /// <summary>
    /// Cihazın bildirdiği doğruluk yarıçapı bu değerin üzerindeyse (örn. kaba IP/baz istasyonu konumu)
    /// doğrulama yapılmaz ve <c>Inconclusive / LowAccuracy</c> döner. Varsayılan: 5000 m.
    /// </summary>
    public double MaxAllowedAccuracyMeters { get; set; } = 5000;

    /// <summary>
    /// Bir kullanıcının son başarılı konum doğrulamasının geçerli sayılacağı süre.
    /// Sürekli doğrulama akışında istemci bu süreden daha sık (ör. 1-2 dakikada bir)
    /// konum göndermelidir. Varsayılan: 5 dakika.
    /// </summary>
    public TimeSpan VerificationValidFor { get; set; } = TimeSpan.FromMinutes(5);

    /// <summary>
    /// <c>[RequireVerifiedLocation]</c> filtresi <c>Inconclusive</c> (ör. sınıra çok yakın veya
    /// düşük GPS doğruluğu) sonucuna izin versin mi?
    /// Varsayılan: <c>false</c> (yalnızca <c>Match</c> kabul edilir).
    /// </summary>
    public bool AllowInconclusive { get; set; }

    /// <summary>
    /// İsteğe bağlı olarak OpenStreetMap Nominatim sağlayıcısını yapılandırır.
    /// </summary>
    /// <param name="userAgent">Uygulamanı tanıtan User-Agent, örn. <c>MyApp/1.0 (contact@example.com)</c>.</param>
    /// <param name="baseUrl">Kendi Nominatim sunucun varsa adresi.</param>
    /// <param name="enableVerificationFallback">
    /// Sınır verisi bulunmayan nadir ilçelerde doğrulama için Nominatim'e düşülsün mü?
    /// </param>
    public GeolocationOptions UseNominatim(
        string userAgent,
        string? baseUrl = null,
        bool enableVerificationFallback = false)
    {
        IsNominatimConfigured = true;
        IsHybridModeEnabled = false;
        NominatimUserAgent = userAgent;
        EnableNominatimFallback = enableVerificationFallback;
        if (!string.IsNullOrWhiteSpace(baseUrl))
            NominatimBaseUrl = baseUrl;
        return this;
    }

    /// <summary>
    /// Hibrit modu etkinleştirir: il ve ilçe her zaman çevrimdışı gömülü sınır poligonlarıyla
    /// (&lt;1 ms, ağ bağımsız) çözülür; mahalle/köy bilgisi ise kısa zaman aşımı ve bellek önbelleğiyle
    /// Nominatim'den zenginleştirilir. Nominatim yanıt vermezse, hız sınırına takılırsa veya internet
    /// yoksa il ve ilçe sonucu etkilenmez.
    /// </summary>
    /// <param name="userAgent">Uygulamanı tanıtan User-Agent, örn. <c>MyApp/1.0 (contact@example.com)</c>.</param>
    /// <param name="baseUrl">Kendi Nominatim sunucun varsa adresi.</param>
    /// <param name="enrichmentTimeout">Mahalle zenginleştirme üst zaman aşımı (varsayılan: 3 sn).</param>
    /// <param name="cacheDuration">Yakın koordinatlar için önbellek süresi (varsayılan: 30 dk).</param>
    /// <param name="enableVerificationFallback">
    /// Sınır verisi bulunmayan nadir ilçelerde doğrulama için Nominatim'e düşülsün mü?
    /// </param>
    public GeolocationOptions UseHybridNominatim(
        string userAgent,
        string? baseUrl = null,
        TimeSpan? enrichmentTimeout = null,
        TimeSpan? cacheDuration = null,
        bool enableVerificationFallback = false)
    {
        IsNominatimConfigured = true;
        IsHybridModeEnabled = true;
        NominatimUserAgent = userAgent;
        EnableNominatimFallback = enableVerificationFallback;
        if (!string.IsNullOrWhiteSpace(baseUrl))
            NominatimBaseUrl = baseUrl;
        if (enrichmentTimeout.HasValue)
            NeighborhoodEnrichmentTimeout = enrichmentTimeout.Value;
        if (cacheDuration.HasValue)
            NeighborhoodCacheDuration = cacheDuration.Value;
        return this;
    }

    internal void Validate()
    {
        if (BoundaryToleranceMeters < 0 || double.IsNaN(BoundaryToleranceMeters))
            throw new ArgumentException("BoundaryToleranceMeters negatif olamaz.", nameof(BoundaryToleranceMeters));

        if (MaxAccuracyAllowanceMeters < 0 || double.IsNaN(MaxAccuracyAllowanceMeters))
            throw new ArgumentException("MaxAccuracyAllowanceMeters negatif olamaz.", nameof(MaxAccuracyAllowanceMeters));

        if (MaxAllowedAccuracyMeters <= 0 || double.IsNaN(MaxAllowedAccuracyMeters))
            throw new ArgumentException("MaxAllowedAccuracyMeters sıfırdan büyük olmalı.", nameof(MaxAllowedAccuracyMeters));

        if (VerificationValidFor <= TimeSpan.Zero)
            throw new ArgumentException("VerificationValidFor sıfırdan büyük olmalı.", nameof(VerificationValidFor));

        if (EnableNominatimFallback && !IsNominatimConfigured)
            throw new ArgumentException("EnableNominatimFallback açmak için UseNominatim çağrılmalıdır.", nameof(EnableNominatimFallback));

        // Nominatim yapılandırıldıysa (veya UserAgent alanı doğrudan doldurulduysa) doğrula.
        if (IsNominatimConfigured || !string.IsNullOrWhiteSpace(NominatimUserAgent))
        {
            IsNominatimConfigured = true;
            using var probe = new HttpRequestMessage();
            if (string.IsNullOrWhiteSpace(NominatimUserAgent) ||
                !probe.Headers.UserAgent.TryParseAdd(NominatimUserAgent))
            {
                throw new ArgumentException(
                    "Geçerli bir User-Agent gerekli. Örnek: \"MyApp/1.0 (contact@example.com)\". " +
                    "E-posta adresi parantez içinde yazılmalı.",
                    nameof(NominatimUserAgent));
            }

            if (!Uri.TryCreate(NominatimBaseUrl, UriKind.Absolute, out _))
                throw new ArgumentException("NominatimBaseUrl geçerli bir mutlak adres olmalı.", nameof(NominatimBaseUrl));

            if (RequestTimeout <= TimeSpan.Zero)
                throw new ArgumentException("RequestTimeout sıfırdan büyük olmalı.", nameof(RequestTimeout));

            if (IsHybridModeEnabled)
            {
                if (NeighborhoodEnrichmentTimeout <= TimeSpan.Zero)
                    throw new ArgumentException("NeighborhoodEnrichmentTimeout sıfırdan büyük olmalı.", nameof(NeighborhoodEnrichmentTimeout));

                if (NeighborhoodCacheDuration < TimeSpan.Zero)
                    throw new ArgumentException("NeighborhoodCacheDuration negatif olamaz.", nameof(NeighborhoodCacheDuration));
            }
        }
    }

    // Validate() ayarı değiştirmesin; göreli "reverse?..." adresi için sonda '/' garantisi burada sağlanır.
    internal Uri GetNormalizedNominatimBaseUri()
    {
        var url = NominatimBaseUrl.EndsWith('/') ? NominatimBaseUrl : NominatimBaseUrl + "/";
        return new Uri(url);
    }
}
