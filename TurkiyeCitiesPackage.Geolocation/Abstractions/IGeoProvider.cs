using System;
using System.Collections.Generic;
using System.Text;
using TurkiyeCitiesPackage.Geolocation.Models;

namespace TurkiyeCitiesPackage.Geolocation.Abstractions
{
    /// <summary>Koordinattan adres çözümleyen geocoding sağlayıcısı soyutlaması.</summary>
    public interface IGeoProvider
    {
        /// <summary>
        /// Koordinatı il/ilçe/mahalle adına çevirir.
        /// Sağlayıcı sonuç bulamazsa <c>null</c> döner.
        /// </summary>
        /// <param name="coordinate">Çözülecek koordinat.</param>
        /// <param name="cancellationToken">İptal belirteci.</param>
        Task<GeoAddress?> ReverseGeocodeAsync(
            GeoCoordinate coordinate,
            CancellationToken cancellationToken = default);
    }
}
