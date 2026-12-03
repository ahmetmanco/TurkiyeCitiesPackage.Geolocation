using TurkiyeCitiesPackage.Geolocation.Abstractions;
using TurkiyeCitiesPackage.Geolocation.Boundaries;
using TurkiyeCitiesPackage.Geolocation.Models;
using TurkiyeCitiesPackage.Geolocation.Text;

namespace TurkiyeCitiesPackage.Geolocation.Verification;

/// <summary>
/// Gömülü Türkiye il/ilçe sınır poligonlarını kullanarak konum doğrulaması yapar.
/// Sınır verisi bulunmayan nadir ilçelerde isteğe bağlı olarak harici sağlayıcıya
/// (örn. Nominatim) düşebilir.
/// </summary>
public sealed class LocationVerifier : ILocationVerifier
{
    private readonly DistrictBoundaryIndex _boundaries;
    private readonly CityServices _cities;
    private readonly GeolocationOptions _options;
    private readonly IGeoProvider? _fallbackProvider;
    private readonly TimeProvider _time;

    /// <summary>Yeni konum doğrulayıcı oluşturur.</summary>
    /// <param name="boundaries">Gömülü ilçe sınır dizini.</param>
    /// <param name="cities">TurkiyeCitiesPackage veri servisi.</param>
    /// <param name="options">Doğrulama toleransları ve sağlayıcı ayarları.</param>
    /// <param name="fallbackProvider">
    /// İsteğe bağlı yedek sağlayıcı (örn. Nominatim). Yalnızca sınır verisi olmayan ilçelerde
    /// ve <see cref="GeolocationOptions.EnableNominatimFallback"/> açıksa çağrılır.
    /// </param>
    /// <param name="time">Zaman sağlayıcısı (testlerde sahte saat vermek için).</param>
    public LocationVerifier(
        DistrictBoundaryIndex boundaries,
        CityServices cities,
        GeolocationOptions options,
        IGeoProvider? fallbackProvider = null,
        TimeProvider? time = null)
    {
        _boundaries = boundaries ?? throw new ArgumentNullException(nameof(boundaries));
        _cities = cities ?? throw new ArgumentNullException(nameof(cities));
        _options = options ?? throw new ArgumentNullException(nameof(options));
        _fallbackProvider = fallbackProvider;
        _time = time ?? TimeProvider.System;
    }

    /// <inheritdoc />
    public Task<LocationVerification> VerifyAsync(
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

    /// <inheritdoc />
    public async Task<LocationVerification> VerifyAsync(
        LocationVerificationRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        cancellationToken.ThrowIfCancellationRequested();

        var now = _time.GetUtcNow();
        var expected = request.Expected;

        // 1. Beklenen il/ilçe TurkiyeCitiesPackage'ta gerçekten var mı?
        var expectedCity = _cities.GetCityById(expected.CityId);
        var expectedDistrict = expectedCity is null
            ? null
            : _cities.GetDistrictById(expected.CityId, expected.DistrictId);

        if (expectedCity is null || expectedDistrict is null)
        {
            return new LocationVerification(
                LocationVerificationStatus.Inconclusive,
                LocationVerificationReason.UnknownExpectedLocation,
                expected,
                DetectedCityId: null,
                DetectedDistrictId: null,
                DistanceToBoundaryMeters: null,
                VerifiedAtUtc: now);
        }

        // 2. Cihazın bildirdiği GPS doğruluğu çok kötüyse (ör. > 5 km, IP/baz istasyonu tahmini) karar verme.
        if (request.AccuracyMeters is double accuracy)
        {
            if (double.IsNaN(accuracy) || accuracy < 0)
                throw new ArgumentOutOfRangeException(nameof(request), "AccuracyMeters negatif veya NaN olamaz.");

            if (accuracy > _options.MaxAllowedAccuracyMeters)
            {
                return new LocationVerification(
                    LocationVerificationStatus.Inconclusive,
                    LocationVerificationReason.LowAccuracy,
                    expected,
                    DetectedCityId: null,
                    DetectedDistrictId: null,
                    DistanceToBoundaryMeters: null,
                    VerifiedAtUtc: now);
            }
        }

        // 3. Gömülü sınır poligonu ile doğrulama (çevrimdışı, mikrosaniye hızında, sıfır veri çıkışı).
        var expectedBoundary = _boundaries.Get(expected.CityId, expected.DistrictId);
        if (expectedBoundary is null)
        {
            // Nadir durum: bu ilçe için gömülü sınır yok; açıksa yedek sağlayıcıya (Nominatim) düş.
            return await VerifyWithFallbackAsync(request, expectedCity, expectedDistrict, now, cancellationToken)
                .ConfigureAwait(false);
        }

        var lat = request.Coordinate.Latitude;
        var lon = request.Coordinate.Longitude;

        // 3a. Nokta beklenen ilçenin poligonu içindeyse: doğrudan Match.
        //     Sınıra uzaklık bilgi amaçlı hesaplanır (ilçe içindeki görevli sınıra yakın diye engellenmez).
        if (expectedBoundary.Geometry.Contains(lat, lon))
        {
            var distance = expectedBoundary.Geometry.DistanceToBoundaryMeters(
                lat, lon, maxMeters: _options.MaxAccuracyAllowanceMeters + _options.BoundaryToleranceMeters);

            var isNearBoundary = !double.IsPositiveInfinity(distance) &&
                                 distance < EffectiveToleranceMeters(request.AccuracyMeters);

            return new LocationVerification(
                LocationVerificationStatus.Match,
                isNearBoundary ? LocationVerificationReason.InsideNearBoundary : LocationVerificationReason.InsideDistrict,
                expected,
                DetectedCityId: expected.CityId,
                DetectedDistrictId: expected.DistrictId,
                DistanceToBoundaryMeters: double.IsPositiveInfinity(distance) ? null : Math.Round(distance, 1),
                VerifiedAtUtc: now);
        }

        // 3b. Nokta beklenen ilçenin dışında: hangi ilçeye düştüğünü ve sınıra uzaklığını bul.
        var detected = _boundaries.FindContaining(lat, lon);
        var tolerance = EffectiveToleranceMeters(request.AccuracyMeters);
        var distanceToExpected = expectedBoundary.Geometry.DistanceToBoundaryMeters(
            lat, lon, maxMeters: tolerance + 1);

        // Sınırın hemen dışındaysa (GPS sapması olası), doğrudan Mismatch demek yerine Inconclusive dön.
        if (distanceToExpected <= tolerance)
        {
            return new LocationVerification(
                LocationVerificationStatus.Inconclusive,
                LocationVerificationReason.OutsideNearBoundary,
                expected,
                DetectedCityId: detected?.CityId,
                DetectedDistrictId: detected?.DistrictId,
                DistanceToBoundaryMeters: Math.Round(distanceToExpected, 1),
                VerifiedAtUtc: now);
        }

        var reason = detected switch
        {
            null => LocationVerificationReason.OutsideKnownBoundaries,
            var d when d.CityId == expected.CityId => LocationVerificationReason.DifferentDistrict,
            _ => LocationVerificationReason.DifferentCity,
        };

        return new LocationVerification(
            LocationVerificationStatus.Mismatch,
            reason,
            expected,
            DetectedCityId: detected?.CityId,
            DetectedDistrictId: detected?.DistrictId,
            DistanceToBoundaryMeters: double.IsPositiveInfinity(distanceToExpected)
                ? null
                : Math.Round(distanceToExpected, 1),
            VerifiedAtUtc: now);
    }

    // Sınır yakınlık toleransı: taban tolerans ile cihazın doğruluk yarıçapının büyüğü (üst sınırla kısıtlı).
    private double EffectiveToleranceMeters(double? accuracyMeters)
    {
        var accContribution = accuracyMeters.HasValue
            ? Math.Min(accuracyMeters.Value, _options.MaxAccuracyAllowanceMeters)
            : 0;
        return Math.Max(_options.BoundaryToleranceMeters, accContribution);
    }

    private async Task<LocationVerification> VerifyWithFallbackAsync(
        LocationVerificationRequest request,
        City expectedCity,
        District expectedDistrict,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        if (!_options.EnableNominatimFallback || _fallbackProvider is null)
        {
            return new LocationVerification(
                LocationVerificationStatus.Inconclusive,
                LocationVerificationReason.NoBoundaryData,
                request.Expected,
                DetectedCityId: null,
                DetectedDistrictId: null,
                DistanceToBoundaryMeters: null,
                VerifiedAtUtc: now);
        }

        GeoAddress? address;
        try
        {
            address = await _fallbackProvider.ReverseGeocodeAsync(request.Coordinate, cancellationToken)
                .ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // İsteği çağıran taraf iptal ettiyse hatayı yutma.
            throw;
        }
        catch
        {
            return new LocationVerification(
                LocationVerificationStatus.Inconclusive,
                LocationVerificationReason.ProviderError,
                request.Expected,
                DetectedCityId: null,
                DetectedDistrictId: null,
                DistanceToBoundaryMeters: null,
                VerifiedAtUtc: now);
        }

        if (address is null)
        {
            return new LocationVerification(
                LocationVerificationStatus.Inconclusive,
                LocationVerificationReason.NoBoundaryData,
                request.Expected,
                DetectedCityId: null,
                DetectedDistrictId: null,
                DistanceToBoundaryMeters: null,
                VerifiedAtUtc: now);
        }

        var detectedCity = _cities.GetAllCities()
            .FirstOrDefault(c => TurkishTextNormalizer.AreEquivalent(c.Name, address.Province));

        if (detectedCity is null)
        {
            return new LocationVerification(
                LocationVerificationStatus.Mismatch,
                LocationVerificationReason.OutsideKnownBoundaries,
                request.Expected,
                DetectedCityId: null,
                DetectedDistrictId: null,
                DistanceToBoundaryMeters: null,
                VerifiedAtUtc: now);
        }

        var detectedDistrict = DistrictNameMatcher.Find(
            _cities.GetDistrictsByCityId(detectedCity.Id),
            detectedCity.Name,
            address.District);

        if (detectedCity.Id == expectedCity.Id && detectedDistrict?.Id == expectedDistrict.Id)
        {
            return new LocationVerification(
                LocationVerificationStatus.Match,
                LocationVerificationReason.InsideDistrict,
                request.Expected,
                DetectedCityId: detectedCity.Id,
                DetectedDistrictId: detectedDistrict.Id,
                DistanceToBoundaryMeters: null,
                VerifiedAtUtc: now);
        }

        var reason = detectedCity.Id != expectedCity.Id
            ? LocationVerificationReason.DifferentCity
            : LocationVerificationReason.DifferentDistrict;

        return new LocationVerification(
            LocationVerificationStatus.Mismatch,
            reason,
            request.Expected,
            DetectedCityId: detectedCity.Id,
            DetectedDistrictId: detectedDistrict?.Id,
            DistanceToBoundaryMeters: null,
            VerifiedAtUtc: now);
    }
}
