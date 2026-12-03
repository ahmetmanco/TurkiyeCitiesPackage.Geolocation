using TurkiyeCitiesPackage.Geolocation.Models;
using TurkiyeCitiesPackage.Geolocation.Verification;

namespace TurkiyeCitiesPackage.Geolocation.Abstractions;

/// <summary>
/// Cihazın bildirdiği koordinatın, kullanıcının atandığı il ve ilçe ile
/// tutarlı olup olmadığını doğrular.
/// </summary>
/// <remarks>
/// Doğrulama yalnızca il ve ilçe düzeyinde yapılır. Ham koordinat saklanmaz veya loglanmaz;
/// dönen <see cref="LocationVerification"/> yalnızca karar ve il/ilçe kimliklerini içerir.
/// </remarks>
public interface ILocationVerifier
{
    /// <summary>Verilen koordinatı beklenen il/ilçe atamasına göre doğrular.</summary>
    /// <param name="request">Koordinat, beklenen il/ilçe ve isteğe bağlı doğruluk yarıçapı.</param>
    /// <param name="cancellationToken">İptal belirteci.</param>
    /// <returns>Ham koordinat içermeyen doğrulama sonucu.</returns>
    Task<LocationVerification> VerifyAsync(
        LocationVerificationRequest request,
        CancellationToken cancellationToken = default);

    /// <summary>Verilen koordinatı beklenen il ve ilçe kimliklerine göre doğrular.</summary>
    /// <param name="coordinate">Cihazdan gelen koordinat.</param>
    /// <param name="expectedCityId">TurkiyeCitiesPackage il kimliği (plaka kodu).</param>
    /// <param name="expectedDistrictId">TurkiyeCitiesPackage ilçe kimliği.</param>
    /// <param name="accuracyMeters">Tarayıcı/cihaz doğruluk yarıçapı (metre), bilinmiyorsa <c>null</c>.</param>
    /// <param name="cancellationToken">İptal belirteci.</param>
    Task<LocationVerification> VerifyAsync(
        GeoCoordinate coordinate,
        int expectedCityId,
        int expectedDistrictId,
        double? accuracyMeters = null,
        CancellationToken cancellationToken = default) =>
        VerifyAsync(
            new LocationVerificationRequest(
                coordinate,
                new AssignedLocation(expectedCityId, expectedDistrictId),
                accuracyMeters),
            cancellationToken);
}
