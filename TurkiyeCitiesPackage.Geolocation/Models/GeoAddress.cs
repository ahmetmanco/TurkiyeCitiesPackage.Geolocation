using System;
using System.Collections.Generic;
using System.Text;

namespace TurkiyeCitiesPackage.Geolocation.Models
{
    /// <summary>Sağlayıcının döndürdüğü, henüz paketteki kayıtlarla eşleştirilmemiş adres.</summary>
    public sealed record GeoAddress(
        string? Province,
        string? District,
        string? Neighborhood,
        string ProviderName);
}
