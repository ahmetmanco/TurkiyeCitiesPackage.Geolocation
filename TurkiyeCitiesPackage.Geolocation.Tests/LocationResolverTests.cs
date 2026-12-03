using TurkiyeCitiesPackage.Geolocation.Abstractions;
using TurkiyeCitiesPackage.Geolocation.Models;
using TurkiyeCitiesPackage.Geolocation.Text;

namespace TurkiyeCitiesPackage.Geolocation.Tests;

public class LocationResolverTests
{
    private static readonly CityServices Cities = new();

    private sealed class FakeGeoProvider(GeoAddress? address) : IGeoProvider
    {
        public Task<GeoAddress?> ReverseGeocodeAsync(
            GeoCoordinate coordinate, CancellationToken cancellationToken = default)
            => Task.FromResult(address);
    }

    private static LocationResolver Create(GeoAddress? address)
        => new(new FakeGeoProvider(address), Cities);

    private static readonly GeoCoordinate Any = new(39.92, 32.85);

    [Fact]
    public async Task Resolve_AnkaraCankaya_Succeeds()
    {
        var resolver = Create(new GeoAddress("Ankara", "Çankaya", "Devlet Mahallesi", "Fake"));

        var result = await resolver.ResolveAsync(Any);

        Assert.True(result.IsSuccess);
        Assert.Equal("ankara", TurkishTextNormalizer.Normalize(result.Location!.City.Name));
        Assert.Equal("cankaya", TurkishTextNormalizer.Normalize(result.Location.District.Name));
        Assert.NotEmpty(result.Location.Neighborhoods);
    }

    [Fact]
    public async Task Resolve_UppercaseNames_StillMatch()
    {
        var resolver = Create(new GeoAddress("ANKARA", "ÇANKAYA", null, "Fake"));

        var result = await resolver.ResolveAsync(Any);

        Assert.True(result.IsSuccess);
        Assert.Null(result.Location!.DetectedNeighborhood);
    }

    [Fact]
    public async Task Resolve_DetectsNeighborhood_WhenPresentInData()
    {
        var resolver = Create(new GeoAddress("Ankara", "Çankaya", "Devlet Mahallesi", "Fake"));

        var result = await resolver.ResolveAsync(Any);

        Assert.NotNull(result.Location!.DetectedNeighborhood);
    }

    [Fact]
    public async Task Resolve_UnknownProvince_ReturnsProvinceNotFound()
    {
        var resolver = Create(new GeoAddress("Atlantis", "Merkez", null, "Fake"));

        var result = await resolver.ResolveAsync(Any);

        Assert.Equal(LocationResolutionStatus.ProvinceNotFound, result.Status);
        Assert.Null(result.Location);
    }

    [Fact]
    public async Task Resolve_UnknownDistrict_ReturnsDistrictNotFound()
    {
        var resolver = Create(new GeoAddress("Ankara", "Olmayan İlçe", null, "Fake"));

        var result = await resolver.ResolveAsync(Any);

        Assert.Equal(LocationResolutionStatus.DistrictNotFound, result.Status);
    }

    [Fact]
    public async Task Resolve_NoAddressFromProvider_ReturnsProviderReturnedNoAddress()
    {
        var resolver = Create(null);

        var result = await resolver.ResolveAsync(Any);

        Assert.Equal(LocationResolutionStatus.ProviderReturnedNoAddress, result.Status);
    }
    [Fact]
    public async Task Resolve_IstanbulBakirkoy_Succeeds()
    {
        var resolver = Create(new GeoAddress("İstanbul", "Bakırköy", "Kartaltepe Mahallesi", "Fake"));

        var result = await resolver.ResolveAsync(Any);

        Assert.True(result.IsSuccess);
        Assert.Equal("bakirkoy", TurkishTextNormalizer.Normalize(result.Location!.District.Name));
        Assert.NotNull(result.Location.DetectedNeighborhood);
    }

    [Fact]
    public async Task Resolve_BoluMerkez_MatchesMerkezDistrict()
    {
        var resolver = Create(new GeoAddress("Bolu", "Bolu Merkez", "Karamanlı Mahallesi", "Fake"));

        var result = await resolver.ResolveAsync(Any);

        Assert.True(result.IsSuccess, $"Durum: {result.Status}");
        Assert.Contains("merkez", TurkishTextNormalizer.Normalize(result.Location!.District.Name));
    }

    private sealed class ThrowingGeoProvider(Exception ex) : IGeoProvider
    {
        public Task<GeoAddress?> ReverseGeocodeAsync(
            GeoCoordinate coordinate, CancellationToken cancellationToken = default)
            => Task.FromException<GeoAddress?>(ex);
    }

    [Fact]
    public async Task Resolve_ProviderThrows_ReturnsProviderError()
    {
        var resolver = new LocationResolver(new ThrowingGeoProvider(new HttpRequestException("down")), Cities);

        var result = await resolver.ResolveAsync(Any);

        Assert.Equal(LocationResolutionStatus.ProviderError, result.Status);
        Assert.Null(result.Location);
    }

    [Fact]
    public async Task Resolve_CallerCancels_PropagatesOperationCanceledException()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        var resolver = new LocationResolver(new ThrowingGeoProvider(new OperationCanceledException(cts.Token)), Cities);

        await Assert.ThrowsAsync<OperationCanceledException>(() => resolver.ResolveAsync(Any, cts.Token));
    }
}