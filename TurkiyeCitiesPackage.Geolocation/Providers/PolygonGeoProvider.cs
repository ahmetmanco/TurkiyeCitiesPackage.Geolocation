using TurkiyeCitiesPackage.Geolocation.Abstractions;
using TurkiyeCitiesPackage.Geolocation.Boundaries;
using TurkiyeCitiesPackage.Geolocation.Models;

namespace TurkiyeCitiesPackage.Geolocation.Providers;

/// <summary>
/// Pakete gömülü il/ilçe sınır poligonlarını kullanarak tamamen çevrimdışı
/// reverse geocoding yapar.
/// </summary>
/// <remarks>
/// <list type="bullet">
///   <item>Ham koordinat sunucudan dışarı çıkmaz (KVKK / gizlilik açısından güvenli).</item>
///   <item>Harici API hız sınırı veya ağ gecikmesi yoktur; mikrosaniyeler içinde sonuç döner.</item>
///   <item>Sadece il ve ilçe düzeyinde çözümleme yapar (<see cref="GeoAddress.Neighborhood"/> her zaman <c>null</c>).</item>
/// </list>
/// </remarks>
public sealed class PolygonGeoProvider : IGeoProvider
{
    /// <summary>Sağlayıcı adı.</summary>
    public const string ProviderDisplayName = "EmbeddedPolygon";

    private readonly DistrictBoundaryIndex _index;
    private readonly CityServices _cities;

    /// <summary>Yeni çevrimdışı poligon sağlayıcısı oluşturur.</summary>
    /// <param name="index">Gömülü ilçe sınır dizini.</param>
    /// <param name="cities">TurkiyeCitiesPackage il/ilçe veri servisi.</param>
    public PolygonGeoProvider(DistrictBoundaryIndex index, CityServices cities)
    {
        _index = index ?? throw new ArgumentNullException(nameof(index));
        _cities = cities ?? throw new ArgumentNullException(nameof(cities));
    }

    /// <inheritdoc />
    public Task<GeoAddress?> ReverseGeocodeAsync(
        GeoCoordinate coordinate,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var boundary = _index.FindContaining(coordinate.Latitude, coordinate.Longitude);
        if (boundary is null)
            return Task.FromResult<GeoAddress?>(null);

        var city = _cities.GetCityById(boundary.CityId);
        var district = _cities.GetDistrictById(boundary.CityId, boundary.DistrictId);
        if (city is null || district is null)
            return Task.FromResult<GeoAddress?>(null);

        var address = new GeoAddress(
            Province: city.Name,
            District: district.Name,
            Neighborhood: null,
            ProviderName: ProviderDisplayName);

        return Task.FromResult<GeoAddress?>(address);
    }
}
