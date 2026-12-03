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
        NominatimUserAgent = userAgent;
        EnableNominatimFallback = enableVerificationFallback;
        if (!string.IsNullOrWhiteSpace(baseUrl))
            NominatimBaseUrl = baseUrl;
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
        }
    }

    // Validate() ayarı değiştirmesin; göreli "reverse?..." adresi için sonda '/' garantisi burada sağlanır.
    internal Uri GetNormalizedNominatimBaseUri()
    {
        var url = NominatimBaseUrl.EndsWith('/') ? NominatimBaseUrl : NominatimBaseUrl + "/";
        return new Uri(url);
    }
}
