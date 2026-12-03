using System;
using System.Collections.Generic;
using System.Text;
using TurkiyeCitiesPackage;

namespace TurkiyeCitiesPackage.Geolocation.Models
{
    /// <summary>Koordinattan çözülen ve TurkiyeCitiesPackage kayıtlarıyla eşleşen konum.</summary>
    /// <param name="City">Eşleşen il.</param>
    /// <param name="District">Eşleşen ilçe.</param>
    /// <param name="Neighborhoods">İlçenin tüm mahalleleri.</param>
    /// <param name="DetectedNeighborhood">Sağlayıcının bildirdiği mahalle, listede bulunduysa. Yoksa <c>null</c>.</param>
    public sealed record ResolvedLocation(
        City City,
        District District,
        IReadOnlyList<Neighborhood> Neighborhoods,
        Neighborhood? DetectedNeighborhood);
}
