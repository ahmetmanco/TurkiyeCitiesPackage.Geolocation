using TurkiyeCitiesPackage.Geolocation.Models;

namespace TurkiyeCitiesPackage.Geolocation.Verification;

/// <summary>Konum doğrulamasının genel sonucu.</summary>
public enum LocationVerificationStatus
{
    /// <summary>Cihaz konumu beklenen il/ilçe içinde.</summary>
    Match,

    /// <summary>Cihaz konumu beklenen il/ilçenin açıkça dışında.</summary>
    Mismatch,

    /// <summary>
    /// Karar verilemedi (sınıra çok yakın, konum doğruluğu düşük, sınır verisi yok
    /// veya sağlayıcı hatası). Ne yapılacağı uygulamanın politikasına bağlıdır.
    /// </summary>
    Inconclusive,
}

/// <summary>Sonucun ayrıntılı gerekçesi (loglama ve kullanıcıya mesaj için).</summary>
public enum LocationVerificationReason
{
    /// <summary>Konum ilçenin içinde ve sınıra güvenli uzaklıkta.</summary>
    InsideDistrict,

    /// <summary>Konum ilçenin içinde ama belirsizlik yarıçapı sınırı aşıyor.</summary>
    InsideNearBoundary,

    /// <summary>Konum aynı ilin başka bir ilçesinde.</summary>
    DifferentDistrict,

    /// <summary>Konum başka bir ilde.</summary>
    DifferentCity,

    /// <summary>Konum hiçbir ilçe sınırı içinde değil (Türkiye dışı veya deniz).</summary>
    OutsideKnownBoundaries,

    /// <summary>Konum beklenen ilçenin dışında ama sınıra belirsizlik yarıçapından yakın.</summary>
    OutsideNearBoundary,

    /// <summary>Cihazın bildirdiği konum doğruluğu (accuracy) kabul edilebilir sınırın üzerinde.</summary>
    LowAccuracy,

    /// <summary>Beklenen ilçe için sınır verisi yok (yedek sağlayıcı da sonuç vermedi).</summary>
    NoBoundaryData,

    /// <summary>Yedek geocoding sağlayıcısı (Nominatim) hata verdi.</summary>
    ProviderError,

    /// <summary>Beklenen il/ilçe kimliği TurkiyeCitiesPackage'ta yok.</summary>
    UnknownExpectedLocation,
}

/// <summary>Kullanıcının olması gereken (atandığı) il/ilçe.</summary>
/// <param name="CityId">TurkiyeCitiesPackage il kimliği.</param>
/// <param name="DistrictId">TurkiyeCitiesPackage ilçe kimliği.</param>
public readonly record struct AssignedLocation(int CityId, int DistrictId);

/// <summary>Doğrulama isteği.</summary>
/// <param name="Coordinate">Cihazın bildirdiği koordinat.</param>
/// <param name="Expected">Kullanıcının bulunması gereken il/ilçe (sunucu tarafındaki atamadan).</param>
/// <param name="AccuracyMeters">
/// Cihazın bildirdiği doğruluk yarıçapı (tarayıcıda <c>position.coords.accuracy</c>). Bilinmiyorsa <c>null</c>.
/// </param>
public sealed record LocationVerificationRequest(
    GeoCoordinate Coordinate,
    AssignedLocation Expected,
    double? AccuracyMeters = null);

/// <summary>
/// Doğrulama sonucu. Gizlilik gereği ham koordinat içermez; yalnızca karar ve
/// tespit edilen il/ilçe kimlikleri saklanır.
/// </summary>
/// <param name="Status">Genel sonuç.</param>
/// <param name="Reason">Ayrıntılı gerekçe.</param>
/// <param name="Expected">Doğrulamanın yapıldığı atama.</param>
/// <param name="DetectedCityId">Koordinatın düştüğü il (bulunduysa).</param>
/// <param name="DetectedDistrictId">Koordinatın düştüğü ilçe (bulunduysa).</param>
/// <param name="DistanceToBoundaryMeters">Beklenen ilçenin sınırına uzaklık (biliniyorsa).</param>
/// <param name="VerifiedAtUtc">Doğrulamanın yapıldığı an.</param>
public sealed record LocationVerification(
    LocationVerificationStatus Status,
    LocationVerificationReason Reason,
    AssignedLocation Expected,
    int? DetectedCityId,
    int? DetectedDistrictId,
    double? DistanceToBoundaryMeters,
    DateTimeOffset VerifiedAtUtc)
{
    /// <summary>Sonuç <see cref="LocationVerificationStatus.Match"/> mı?</summary>
    public bool IsMatch => Status == LocationVerificationStatus.Match;
}
