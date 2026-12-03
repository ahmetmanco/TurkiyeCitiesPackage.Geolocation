using System;
using System.Collections.Generic;
using System.Text;
using TurkiyeCitiesPackage.Geolocation.Models;

namespace TurkiyeCitiesPackage.Geolocation.Abstractions
{
    /// <summary>Koordinatı Türkiye il/ilçe/mahalle kayıtlarına çözümler.</summary>
    public interface ILocationResolver
    {
        /// <summary>Koordinattan il/ilçe/mahalle çözümler.</summary>
        /// <param name="coordinate">Çözülecek koordinat.</param>
        /// <param name="cancellationToken">İptal belirteci.</param>
        Task<LocationResolution> ResolveAsync(
            GeoCoordinate coordinate,
            CancellationToken cancellationToken = default);
    }
}
