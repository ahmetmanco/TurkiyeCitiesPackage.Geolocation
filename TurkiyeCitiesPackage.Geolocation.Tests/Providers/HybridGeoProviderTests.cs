using TurkiyeCitiesPackage.Geolocation.Abstractions;
using TurkiyeCitiesPackage.Geolocation.Models;
using TurkiyeCitiesPackage.Geolocation.Providers;

namespace TurkiyeCitiesPackage.Geolocation.Tests.Providers;

public class HybridGeoProviderTests
{
    private static readonly GeoCoordinate Besiktas = new(41.0422, 29.0083);

    private sealed class StubGeoProvider(
        Func<GeoCoordinate, CancellationToken, Task<GeoAddress?>> handler) : IGeoProvider
    {
        public int CallCount { get; private set; }

        public Task<GeoAddress?> ReverseGeocodeAsync(
            GeoCoordinate coordinate, CancellationToken cancellationToken = default)
        {
            CallCount++;
            return handler(coordinate, cancellationToken);
        }
    }

    private sealed class FakeTimeProvider(DateTimeOffset startUtc) : TimeProvider
    {
        private DateTimeOffset _now = startUtc;
        public override DateTimeOffset GetUtcNow() => _now;
        public void Advance(TimeSpan delta) => _now = _now.Add(delta);
    }

    [Fact]
    public async Task ReverseGeocode_EnrichesPrimaryAddressWithNeighborhood()
    {
        var primary = new StubGeoProvider((_, _) =>
            Task.FromResult<GeoAddress?>(new GeoAddress("İstanbul", "Beşiktaş", null, "OfflinePolygon")));
        var enrichment = new StubGeoProvider((_, _) =>
            Task.FromResult<GeoAddress?>(new GeoAddress("Istanbul", "Besiktas", "Sinanpaşa Mahallesi", "Nominatim")));

        var hybrid = new HybridGeoProvider(primary, enrichment);

        var result = await hybrid.ReverseGeocodeAsync(Besiktas);

        Assert.NotNull(result);
        Assert.Equal("İstanbul", result!.Province);
        Assert.Equal("Beşiktaş", result.District);
        Assert.Equal("Sinanpaşa Mahallesi", result.Neighborhood);
        Assert.Equal("OfflinePolygon+Nominatim", result.ProviderName);
    }

    [Fact]
    public async Task ReverseGeocode_WhenEnrichmentThrows_ReturnsOfflinePrimaryAddress()
    {
        var primary = new StubGeoProvider((_, _) =>
            Task.FromResult<GeoAddress?>(new GeoAddress("İstanbul", "Beşiktaş", null, "OfflinePolygon")));
        var enrichment = new StubGeoProvider((_, _) =>
            Task.FromException<GeoAddress?>(new HttpRequestException("429 Too Many Requests")));

        var hybrid = new HybridGeoProvider(primary, enrichment);

        var result = await hybrid.ReverseGeocodeAsync(Besiktas);

        Assert.NotNull(result);
        Assert.Equal("İstanbul", result!.Province);
        Assert.Equal("Beşiktaş", result.District);
        Assert.Null(result.Neighborhood);
        Assert.Equal("OfflinePolygon", result.ProviderName);
    }

    [Fact]
    public async Task ReverseGeocode_WhenEnrichmentTimesOut_ReturnsOfflinePrimaryAddress()
    {
        var primary = new StubGeoProvider((_, _) =>
            Task.FromResult<GeoAddress?>(new GeoAddress("İstanbul", "Beşiktaş", null, "OfflinePolygon")));
        var enrichment = new StubGeoProvider(async (_, ct) =>
        {
            await Task.Delay(TimeSpan.FromSeconds(5), ct);
            return new GeoAddress("İstanbul", "Beşiktaş", "Sinanpaşa", "Nominatim");
        });

        var hybrid = new HybridGeoProvider(
            primary,
            enrichment,
            enrichmentTimeout: TimeSpan.FromMilliseconds(50));

        var result = await hybrid.ReverseGeocodeAsync(Besiktas);

        Assert.NotNull(result);
        Assert.Equal("İstanbul", result!.Province);
        Assert.Equal("Beşiktaş", result.District);
        Assert.Null(result.Neighborhood);
    }

    [Fact]
    public async Task ReverseGeocode_CachesNearbyCoordinates_UntilCacheExpires()
    {
        var clock = new FakeTimeProvider(new DateTimeOffset(2026, 1, 1, 12, 0, 0, TimeSpan.Zero));
        var primary = new StubGeoProvider((_, _) =>
            Task.FromResult<GeoAddress?>(new GeoAddress("İstanbul", "Beşiktaş", null, "OfflinePolygon")));
        var enrichment = new StubGeoProvider((_, _) =>
            Task.FromResult<GeoAddress?>(new GeoAddress("İstanbul", "Beşiktaş", "Sinanpaşa", "Nominatim")));

        var hybrid = new HybridGeoProvider(
            primary,
            enrichment,
            cacheDuration: TimeSpan.FromMinutes(10),
            time: clock);

        var first = await hybrid.ReverseGeocodeAsync(new GeoCoordinate(41.04221, 29.00831));
        var second = await hybrid.ReverseGeocodeAsync(new GeoCoordinate(41.04224, 29.00834));

        Assert.Equal("Sinanpaşa", first!.Neighborhood);
        Assert.Equal("Sinanpaşa", second!.Neighborhood);
        Assert.Equal("OfflinePolygon+Cache", second.ProviderName);
        Assert.Equal(1, enrichment.CallCount);

        clock.Advance(TimeSpan.FromMinutes(11));

        var third = await hybrid.ReverseGeocodeAsync(new GeoCoordinate(41.04221, 29.00831));
        Assert.Equal("Sinanpaşa", third!.Neighborhood);
        Assert.Equal(2, enrichment.CallCount);
    }

    [Fact]
    public async Task ReverseGeocode_WhenPrimaryReturnsNull_FallsBackToEnrichment()
    {
        var primary = new StubGeoProvider((_, _) => Task.FromResult<GeoAddress?>(null));
        var enrichment = new StubGeoProvider((_, _) =>
            Task.FromResult<GeoAddress?>(new GeoAddress("Ankara", "Çankaya", "Devlet Mahallesi", "Nominatim")));

        var hybrid = new HybridGeoProvider(primary, enrichment);

        var result = await hybrid.ReverseGeocodeAsync(new GeoCoordinate(39.9208, 32.8541));

        Assert.NotNull(result);
        Assert.Equal("Ankara", result!.Province);
        Assert.Equal("Çankaya", result.District);
        Assert.Equal("Devlet Mahallesi", result.Neighborhood);
    }

    [Fact]
    public async Task ReverseGeocode_WhenCallerCancels_PropagatesOperationCanceledException()
    {
        using var cts = new CancellationTokenSource();
        var primary = new StubGeoProvider((_, _) =>
            Task.FromResult<GeoAddress?>(new GeoAddress("İstanbul", "Beşiktaş", null, "OfflinePolygon")));
        var enrichment = new StubGeoProvider((_, ct) =>
        {
            cts.Cancel();
            ct.ThrowIfCancellationRequested();
            return Task.FromResult<GeoAddress?>(null);
        });

        var hybrid = new HybridGeoProvider(primary, enrichment);

        await Assert.ThrowsAsync<OperationCanceledException>(
            () => hybrid.ReverseGeocodeAsync(Besiktas, cts.Token));
    }
}
