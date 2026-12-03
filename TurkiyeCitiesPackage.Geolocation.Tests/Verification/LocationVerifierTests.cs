using TurkiyeCitiesPackage.Geolocation.Boundaries;
using TurkiyeCitiesPackage.Geolocation.Models;
using TurkiyeCitiesPackage.Geolocation.Providers;
using TurkiyeCitiesPackage.Geolocation.Text;
using TurkiyeCitiesPackage.Geolocation.Verification;

namespace TurkiyeCitiesPackage.Geolocation.Tests.Verification;

public class LocationVerifierTests
{
    private static readonly CityServices Cities = new();
    private static readonly DistrictBoundaryIndex Boundaries = new();

    private static int FindDistrictId(int cityId, string districtName) =>
        Cities.GetDistrictsByCityId(cityId)
            .Single(d => TurkishTextNormalizer.AreEquivalent(d.Name, districtName))
            .Id;

    private static LocationVerifier CreateVerifier(Action<GeolocationOptions>? configure = null)
    {
        var options = new GeolocationOptions();
        configure?.Invoke(options);
        options.Validate();
        return new LocationVerifier(Boundaries, Cities, options);
    }

    [Fact]
    public void EmbeddedBoundaryIndex_LoadsOver950Districts()
    {
        Assert.True(Boundaries.Count >= 950, $"Beklenen >= 950, bulunan: {Boundaries.Count}");
        Assert.Contains("ODbL", Boundaries.License);
    }

    [Fact]
    public async Task Verify_InsideExpectedDistrict_ReturnsMatch()
    {
        // İstanbul / Bakırköy (Özgürlük Meydanı civarı)
        var bakirkoyId = FindDistrictId(34, "Bakırköy");
        var verifier = CreateVerifier();

        var result = await verifier.VerifyAsync(
            new GeoCoordinate(40.9801, 28.8721),
            expectedCityId: 34,
            expectedDistrictId: bakirkoyId,
            accuracyMeters: 25);

        Assert.Equal(LocationVerificationStatus.Match, result.Status);
        Assert.True(result.IsMatch);
        Assert.Equal(34, result.DetectedCityId);
        Assert.Equal(bakirkoyId, result.DetectedDistrictId);
    }

    [Fact]
    public async Task Verify_DifferentDistrictSameCity_ReturnsMismatchDifferentDistrict()
    {
        // Koordinat: İstanbul / Kadıköy, beklenen: İstanbul / Bakırköy
        var bakirkoyId = FindDistrictId(34, "Bakırköy");
        var kadikoyId = FindDistrictId(34, "Kadıköy");
        var verifier = CreateVerifier();

        var result = await verifier.VerifyAsync(
            new GeoCoordinate(40.9903, 29.0290),
            expectedCityId: 34,
            expectedDistrictId: bakirkoyId,
            accuracyMeters: 30);

        Assert.Equal(LocationVerificationStatus.Mismatch, result.Status);
        Assert.Equal(LocationVerificationReason.DifferentDistrict, result.Reason);
        Assert.Equal(34, result.DetectedCityId);
        Assert.Equal(kadikoyId, result.DetectedDistrictId);
    }

    [Fact]
    public async Task Verify_DifferentCity_ReturnsMismatchDifferentCity()
    {
        // Koordinat: Ankara / Çankaya (Kızılay), beklenen: İstanbul / Bakırköy
        var bakirkoyId = FindDistrictId(34, "Bakırköy");
        var verifier = CreateVerifier();

        var result = await verifier.VerifyAsync(
            new GeoCoordinate(39.9208, 32.8541),
            expectedCityId: 34,
            expectedDistrictId: bakirkoyId);

        Assert.Equal(LocationVerificationStatus.Mismatch, result.Status);
        Assert.Equal(LocationVerificationReason.DifferentCity, result.Reason);
        Assert.Equal(6, result.DetectedCityId);
    }

    [Fact]
    public async Task Verify_OutsideTurkey_ReturnsMismatchOutsideKnownBoundaries()
    {
        var bakirkoyId = FindDistrictId(34, "Bakırköy");
        var verifier = CreateVerifier();

        // Londra koordinatı
        var result = await verifier.VerifyAsync(
            new GeoCoordinate(51.5074, -0.1278),
            expectedCityId: 34,
            expectedDistrictId: bakirkoyId);

        Assert.Equal(LocationVerificationStatus.Mismatch, result.Status);
        Assert.Equal(LocationVerificationReason.OutsideKnownBoundaries, result.Reason);
        Assert.Null(result.DetectedCityId);
    }

    [Fact]
    public async Task Verify_LowAccuracy_ReturnsInconclusive()
    {
        var bakirkoyId = FindDistrictId(34, "Bakırköy");
        var verifier = CreateVerifier(o => o.MaxAllowedAccuracyMeters = 2000);

        var result = await verifier.VerifyAsync(
            new GeoCoordinate(40.9801, 28.8721),
            expectedCityId: 34,
            expectedDistrictId: bakirkoyId,
            accuracyMeters: 7500);

        Assert.Equal(LocationVerificationStatus.Inconclusive, result.Status);
        Assert.Equal(LocationVerificationReason.LowAccuracy, result.Reason);
    }

    [Fact]
    public async Task Verify_UnknownExpectedLocation_ReturnsInconclusive()
    {
        var verifier = CreateVerifier();

        var result = await verifier.VerifyAsync(
            new GeoCoordinate(40.9801, 28.8721),
            expectedCityId: 999,
            expectedDistrictId: 999);

        Assert.Equal(LocationVerificationStatus.Inconclusive, result.Status);
        Assert.Equal(LocationVerificationReason.UnknownExpectedLocation, result.Reason);
    }

    [Fact]
    public async Task Verify_JustOutsideSyntheticBoundary_WithinTolerance_ReturnsInconclusive()
    {
        var bakirkoyId = FindDistrictId(34, "Bakırköy");
        // 40.0..40.1 enlem, 29.0..29.1 boylam arası küçük kare poligon
        var square = new double[] { 29.0, 40.0, 29.1, 40.0, 29.1, 40.1, 29.0, 40.1, 29.0, 40.0 };
        var index = new DistrictBoundaryIndex(() => new BoundaryDataFile
        {
            Districts = [new DistrictBoundaryEntry { CityId = 34, DistrictId = bakirkoyId, Name = "Test", Rings = [square] }]
        });

        var options = new GeolocationOptions { BoundaryToleranceMeters = 300 };
        var verifier = new LocationVerifier(index, Cities, options);

        // Güney sınırının ~111 m dışında (0.001 derece ≈ 111 m < 300 m tolerans)
        var result = await verifier.VerifyAsync(
            new GeoCoordinate(39.999, 29.05),
            expectedCityId: 34,
            expectedDistrictId: bakirkoyId);

        Assert.Equal(LocationVerificationStatus.Inconclusive, result.Status);
        Assert.Equal(LocationVerificationReason.OutsideNearBoundary, result.Reason);
        Assert.NotNull(result.DistanceToBoundaryMeters);
        Assert.InRange(result.DistanceToBoundaryMeters!.Value, 90, 140);
    }

    [Fact]
    public async Task PolygonGeoProvider_ResolvesProvinceAndDistrictOffline()
    {
        var provider = new PolygonGeoProvider(Boundaries, Cities);

        var address = await provider.ReverseGeocodeAsync(new GeoCoordinate(39.9208, 32.8541));

        Assert.NotNull(address);
        Assert.True(TurkishTextNormalizer.AreEquivalent("Ankara", address!.Province));
        Assert.True(TurkishTextNormalizer.AreEquivalent("Çankaya", address.District));
        Assert.Null(address.Neighborhood);
        Assert.Equal(PolygonGeoProvider.ProviderDisplayName, address.ProviderName);
    }

    [Fact]
    public void GeoCoordinate_ToString_MasksRawCoordinates()
    {
        var coord = new GeoCoordinate(40.9801, 28.8721);

        var text = coord.ToString();

        Assert.DoesNotContain("40.9801", text);
        Assert.DoesNotContain("28.8721", text);
    }
}
