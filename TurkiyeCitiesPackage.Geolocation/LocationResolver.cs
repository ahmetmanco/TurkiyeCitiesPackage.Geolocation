using TurkiyeCitiesPackage.Geolocation.Abstractions;
using TurkiyeCitiesPackage.Geolocation.Models;
using TurkiyeCitiesPackage.Geolocation.Text;

namespace TurkiyeCitiesPackage.Geolocation;

/// <summary>Geocoding sonucunu TurkiyeCitiesPackage kayıtlarıyla eşleştirir.</summary>
public sealed class LocationResolver : ILocationResolver
{
    private readonly IGeoProvider _provider;
    private readonly CityServices _cities;

    /// <summary>Yeni çözümleyici oluşturur.</summary>
    /// <param name="provider">Geocoding sağlayıcısı.</param>
    /// <param name="cities">İl/ilçe/mahalle veri servisi (singleton olmalı).</param>
    public LocationResolver(IGeoProvider provider, CityServices cities)
    {
        _provider = provider;
        _cities = cities;
    }

    /// <inheritdoc />
    public async Task<LocationResolution> ResolveAsync(
        GeoCoordinate coordinate,
        CancellationToken cancellationToken = default)
    {
        GeoAddress? address;
        try
        {
            address = await _provider.ReverseGeocodeAsync(coordinate, cancellationToken)
                .ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // Çağıran taraf isteği iptal ettiyse hatayı aynen yukarı ilet.
            throw;
        }
        catch
        {
            return new LocationResolution(LocationResolutionStatus.ProviderError, null, null);
        }

        return address is null
            ? new LocationResolution(LocationResolutionStatus.ProviderReturnedNoAddress, null, null)
            : Match(address);
    }

    /// <summary>Sağlayıcıdan gelen adresi paketteki il/ilçe/mahalle kayıtlarıyla eşleştirir.</summary>
    /// <param name="address">Sağlayıcının ham adresi.</param>
    public LocationResolution Match(GeoAddress address)
    {
        var city = _cities.GetAllCities()
            .FirstOrDefault(c => TurkishTextNormalizer.AreEquivalent(c.Name, address.Province));

        if (city is null)
            return new LocationResolution(LocationResolutionStatus.ProvinceNotFound, null, address);

        var districts = _cities.GetDistrictsByCityId(city.Id);
        var district = FindDistrict(districts, address);

        if (district is null)
            return new LocationResolution(LocationResolutionStatus.DistrictNotFound, null, address);

        var neighborhoods = _cities.GetNeighborhoodsByDistrictId(city.Id, district.Id);
        var detected = FindNeighborhood(neighborhoods, address.Neighborhood);

        return new LocationResolution(
            LocationResolutionStatus.Success,
            new ResolvedLocation(city, district, neighborhoods, detected),
            address);
    }

    // Eşleştirme kuralları sınır verisi üreticisiyle ortak kullanılsın diye DistrictNameMatcher'a taşındı.
    private static District? FindDistrict(List<District> districts, GeoAddress address) =>
        DistrictNameMatcher.Find(districts, address.Province, address.District);

    private static Neighborhood? FindNeighborhood(List<Neighborhood> neighborhoods, string? name)
    {
        var target = TurkishTextNormalizer.NormalizeNeighborhood(name);
        if (target.Length == 0)
            return null;

        return neighborhoods.FirstOrDefault(
            n => TurkishTextNormalizer.NormalizeNeighborhood(n.Name) == target);
    }
}