using System.Collections.Concurrent;
using System.Globalization;
using TurkiyeCitiesPackage.Geolocation.Abstractions;
using TurkiyeCitiesPackage.Geolocation.Models;

namespace TurkiyeCitiesPackage.Geolocation.Providers;

/// <summary>
/// Çevrimdışı birincil sağlayıcı (ör. <see cref="PolygonGeoProvider"/>) ile il/ilçeyi garantili
/// ve milisaniyeler içinde çözer; mahalle/köy bilgisini ise isteğe bağlı bir zenginleştirme
/// sağlayıcısından (ör. <see cref="NominatimGeoProvider"/>) kısa zaman aşımı ve koordinat ızgarası
/// önbelleğiyle tamamlar.
/// </summary>
/// <remarks>
/// Zenginleştirme sağlayıcısı hız sınırına (HTTP 429) takılırsa, zaman aşımına uğrarsa veya
/// internet bağlantısı yoksa hata fırlatılmaz; birincil sağlayıcının döndürdüğü il ve ilçe
/// sonucu korunarak döndürülür.
/// </remarks>
public sealed class HybridGeoProvider : IGeoProvider
{
    private const int MaxCacheEntries = 2000;

    private readonly IGeoProvider _primaryProvider;
    private readonly Func<IGeoProvider> _enrichmentProviderFactory;
    private readonly TimeSpan _enrichmentTimeout;
    private readonly TimeSpan _cacheDuration;
    private readonly TimeProvider _time;
    private readonly ConcurrentDictionary<string, CacheEntry> _cache = new();

    /// <summary>Yeni hibrit geocoding sağlayıcısı oluşturur.</summary>
    /// <param name="primaryProvider">İl/ilçe için birincil (genellikle çevrimdışı) sağlayıcı.</param>
    /// <param name="enrichmentProvider">Mahalle/köy zenginleştirmesi için ikincil sağlayıcı.</param>
    /// <param name="enrichmentTimeout">Zenginleştirme isteği üst zaman aşımı. Varsayılan: 3 saniye.</param>
    /// <param name="cacheDuration">Yakın koordinatlar (~110 m ızgara) için önbellek süresi. Varsayılan: 30 dakika.</param>
    /// <param name="time">Zaman sağlayıcısı (testlerde sahte saat vermek için).</param>
    public HybridGeoProvider(
        IGeoProvider primaryProvider,
        IGeoProvider enrichmentProvider,
        TimeSpan? enrichmentTimeout = null,
        TimeSpan? cacheDuration = null,
        TimeProvider? time = null)
        : this(
            primaryProvider,
            () => enrichmentProvider ?? throw new ArgumentNullException(nameof(enrichmentProvider)),
            enrichmentTimeout,
            cacheDuration,
            time)
    {
        ArgumentNullException.ThrowIfNull(enrichmentProvider);
    }

    internal HybridGeoProvider(
        IGeoProvider primaryProvider,
        Func<IGeoProvider> enrichmentProviderFactory,
        TimeSpan? enrichmentTimeout = null,
        TimeSpan? cacheDuration = null,
        TimeProvider? time = null)
    {
        _primaryProvider = primaryProvider ?? throw new ArgumentNullException(nameof(primaryProvider));
        _enrichmentProviderFactory = enrichmentProviderFactory ?? throw new ArgumentNullException(nameof(enrichmentProviderFactory));
        _enrichmentTimeout = enrichmentTimeout ?? TimeSpan.FromSeconds(3);
        _cacheDuration = cacheDuration ?? TimeSpan.FromMinutes(30);
        _time = time ?? TimeProvider.System;

        if (_enrichmentTimeout <= TimeSpan.Zero)
            throw new ArgumentOutOfRangeException(nameof(enrichmentTimeout), "Zaman aşımı sıfırdan büyük olmalı.");

        if (_cacheDuration < TimeSpan.Zero)
            throw new ArgumentOutOfRangeException(nameof(cacheDuration), "Önbellek süresi negatif olamaz.");
    }

    /// <inheritdoc />
    public async Task<GeoAddress?> ReverseGeocodeAsync(
        GeoCoordinate coordinate,
        CancellationToken cancellationToken = default)
    {
        var primary = await _primaryProvider.ReverseGeocodeAsync(coordinate, cancellationToken)
            .ConfigureAwait(false);

        if (primary is null)
            return await TryFallbackAsync(coordinate, cancellationToken).ConfigureAwait(false);

        if (!string.IsNullOrWhiteSpace(primary.Neighborhood))
            return primary;

        var cacheKey = BuildGridKey(coordinate);
        if (_cacheDuration > TimeSpan.Zero && TryGetCached(cacheKey, out var cachedNeighborhood))
        {
            return primary with
            {
                Neighborhood = cachedNeighborhood,
                ProviderName = $"{primary.ProviderName}+Cache"
            };
        }

        GeoAddress? enriched;
        try
        {
            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeoutCts.CancelAfter(_enrichmentTimeout);

            var enrichmentProvider = _enrichmentProviderFactory();
            enriched = await enrichmentProvider.ReverseGeocodeAsync(coordinate, timeoutCts.Token)
                .ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch
        {
            // Zenginleştirme başarısız/zaman aşımı: birincil çevrimdışı il/ilçe sonucu korunur.
            return primary;
        }

        if (_cacheDuration > TimeSpan.Zero)
            SetCache(cacheKey, enriched?.Neighborhood);

        return enriched is null
            ? primary
            : primary with
            {
                Neighborhood = enriched.Neighborhood,
                ProviderName = $"{primary.ProviderName}+{enriched.ProviderName}"
            };
    }

    private async Task<GeoAddress?> TryFallbackAsync(
        GeoCoordinate coordinate,
        CancellationToken cancellationToken)
    {
        try
        {
            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeoutCts.CancelAfter(_enrichmentTimeout);

            var enrichmentProvider = _enrichmentProviderFactory();
            return await enrichmentProvider.ReverseGeocodeAsync(coordinate, timeoutCts.Token)
                .ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch
        {
            return null;
        }
    }

    private static string BuildGridKey(GeoCoordinate coordinate)
        => string.Create(
            CultureInfo.InvariantCulture,
            $"{Math.Round(coordinate.Latitude, 3):F3},{Math.Round(coordinate.Longitude, 3):F3}");

    private bool TryGetCached(string key, out string? neighborhood)
    {
        if (_cache.TryGetValue(key, out var entry) && entry.ExpiresAtUtc > _time.GetUtcNow())
        {
            neighborhood = entry.Neighborhood;
            return true;
        }

        neighborhood = null;
        return false;
    }

    private void SetCache(string key, string? neighborhood)
    {
        if (_cache.Count >= MaxCacheEntries)
            _cache.Clear();

        _cache[key] = new CacheEntry(neighborhood, _time.GetUtcNow().Add(_cacheDuration));
    }

    private sealed record CacheEntry(string? Neighborhood, DateTimeOffset ExpiresAtUtc);
}
