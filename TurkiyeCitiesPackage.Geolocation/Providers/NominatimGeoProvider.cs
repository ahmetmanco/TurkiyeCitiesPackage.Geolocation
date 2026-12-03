using System.Globalization;
using TurkiyeCitiesPackage.Geolocation.Abstractions;
using TurkiyeCitiesPackage.Geolocation.Models;

namespace TurkiyeCitiesPackage.Geolocation.Providers;

/// <summary>OpenStreetMap Nominatim ile reverse geocoding yapar.</summary>
/// <remarks>
/// Nominatim kullanım politikası: kimliği belirten bir User-Agent zorunludur
/// ve saniyede en fazla 1 istek atılmalıdır. Yoğun üretim kullanımı için kendi
/// Nominatim sunucunuzu veya ticari bir sağlayıcıyı tercih edin.
/// </remarks>
public sealed class NominatimGeoProvider : IGeoProvider
{
    private readonly HttpClient _http;

    /// <summary>Yeni sağlayıcı oluşturur. HttpClient'ın User-Agent başlığı ayarlı olmalıdır.</summary>
    /// <param name="http">Yapılandırılmış HttpClient.</param>
    public NominatimGeoProvider(HttpClient http) => _http = http;

    /// <inheritdoc />
    public async Task<GeoAddress?> ReverseGeocodeAsync(
        GeoCoordinate coordinate,
        CancellationToken cancellationToken = default)
    {
        var lat = coordinate.Latitude.ToString("0.######", CultureInfo.InvariantCulture);
        var lon = coordinate.Longitude.ToString("0.######", CultureInfo.InvariantCulture);

        var url = $"reverse?format=jsonv2&addressdetails=1&zoom=18&accept-language=tr&lat={lat}&lon={lon}";

        using var response = await _http.GetAsync(url, cancellationToken).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();

        var json = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        return NominatimResponseParser.Parse(json);
    }
}