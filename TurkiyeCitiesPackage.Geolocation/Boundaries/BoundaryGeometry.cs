namespace TurkiyeCitiesPackage.Geolocation.Boundaries;

/// <summary>
/// Bir veya birden çok poligondan oluşan (MultiPolygon) sınır geometrisi.
/// Harici bir GIS kütüphanesine bağımlı olmamak için nokta-içinde ve
/// sınıra-uzaklık hesapları burada, hafif biçimde yapılır.
/// </summary>
/// <remarks>
/// Halkalar (ring) düz bir dizi olarak tutulur: <c>[lon0, lat0, lon1, lat1, ...]</c>.
/// Delikler (iç halkalar) çift-tek (even-odd) kuralıyla doğal olarak desteklenir;
/// bu yüzden dış/iç halka ayrımı yapmaya gerek yoktur.
/// </remarks>
internal sealed class BoundaryGeometry
{
    // Ortalama dünya yarıçapı (metre). Mesafeler kısa olduğu için küresel model yeterli.
    private const double EarthRadiusMeters = 6_371_008.8;
    private const double DegToRad = Math.PI / 180.0;

    private readonly double[][] _rings;

    /// <summary>Geometriyi kapsayan dikdörtgen (hızlı ön eleme için).</summary>
    public double MinLat { get; }
    public double MaxLat { get; }
    public double MinLon { get; }
    public double MaxLon { get; }

    public BoundaryGeometry(double[][] rings)
    {
        if (rings.Length == 0)
            throw new ArgumentException("En az bir halka gerekli.", nameof(rings));

        _rings = rings;
        MinLat = MinLon = double.MaxValue;
        MaxLat = MaxLon = double.MinValue;

        foreach (var ring in rings)
        {
            for (var i = 0; i + 1 < ring.Length; i += 2)
            {
                MinLon = Math.Min(MinLon, ring[i]);
                MaxLon = Math.Max(MaxLon, ring[i]);
                MinLat = Math.Min(MinLat, ring[i + 1]);
                MaxLat = Math.Max(MaxLat, ring[i + 1]);
            }
        }
    }

    /// <summary>Nokta, kapsayan dikdörtgenin içinde mi? (ucuz ön kontrol)</summary>
    public bool BoundingBoxContains(double lat, double lon) =>
        lat >= MinLat && lat <= MaxLat && lon >= MinLon && lon <= MaxLon;

    /// <summary>
    /// Nokta geometrinin içinde mi? Ray-casting (çift-tek kuralı) kullanılır;
    /// tüm halkalar birlikte değerlendirildiği için delikler otomatik dışarıda kalır.
    /// </summary>
    public bool Contains(double lat, double lon)
    {
        if (!BoundingBoxContains(lat, lon))
            return false;

        var inside = false;
        foreach (var ring in _rings)
        {
            var n = ring.Length / 2;
            for (int i = 0, j = n - 1; i < n; j = i++)
            {
                double xi = ring[2 * i], yi = ring[2 * i + 1];
                double xj = ring[2 * j], yj = ring[2 * j + 1];

                // Yatay ışın kenarı kesiyor mu?
                if ((yi > lat) != (yj > lat) &&
                    lon < (xj - xi) * (lat - yi) / (yj - yi) + xi)
                {
                    inside = !inside;
                }
            }
        }
        return inside;
    }

    /// <summary>
    /// Noktanın sınır çizgisine en kısa uzaklığı (metre).
    /// Nokta etrafında yerel eşdikdörtgen (equirectangular) projeksiyon kullanılır;
    /// ilçe ölçeğindeki mesafeler için hata ihmal edilebilir düzeydedir.
    /// </summary>
    /// <param name="lat">Enlem.</param>
    /// <param name="lon">Boylam.</param>
    /// <param name="maxMeters">
    /// Bu değerden uzak olduğu kapsayan dikdörtgenden anlaşılan durumlarda
    /// hesap kısa kesilir ve <see cref="double.PositiveInfinity"/> döner (performans).
    /// </param>
    public double DistanceToBoundaryMeters(double lat, double lon, double maxMeters = double.PositiveInfinity)
    {
        var cosLat = Math.Cos(lat * DegToRad);
        var mPerDegLat = EarthRadiusMeters * DegToRad;
        var mPerDegLon = mPerDegLat * cosLat;

        // Nokta dikdörtgenin dışındaysa ve dikdörtgene uzaklığı bile sınırı aşıyorsa hesaplama.
        if (!double.IsPositiveInfinity(maxMeters))
        {
            var dxBox = Math.Max(0, Math.Max(MinLon - lon, lon - MaxLon)) * mPerDegLon;
            var dyBox = Math.Max(0, Math.Max(MinLat - lat, lat - MaxLat)) * mPerDegLat;
            if (dxBox * dxBox + dyBox * dyBox > maxMeters * maxMeters)
                return double.PositiveInfinity;
        }

        var best = double.PositiveInfinity;
        foreach (var ring in _rings)
        {
            var n = ring.Length / 2;
            for (int i = 0, j = n - 1; i < n; j = i++)
            {
                // Noktayı orijin kabul eden metre cinsinden düzlem koordinatları.
                var ax = (ring[2 * j] - lon) * mPerDegLon;
                var ay = (ring[2 * j + 1] - lat) * mPerDegLat;
                var bx = (ring[2 * i] - lon) * mPerDegLon;
                var by = (ring[2 * i + 1] - lat) * mPerDegLat;

                var d2 = SquaredDistanceOriginToSegment(ax, ay, bx, by);
                if (d2 < best)
                    best = d2;
            }
        }
        return Math.Sqrt(best);
    }

    // Orijinin (0,0) [a,b] doğru parçasına uzaklığının karesi.
    private static double SquaredDistanceOriginToSegment(double ax, double ay, double bx, double by)
    {
        var dx = bx - ax;
        var dy = by - ay;
        var len2 = dx * dx + dy * dy;

        // Parça üzerindeki en yakın noktanın parametresi (0..1 aralığına sıkıştırılır).
        var t = len2 == 0 ? 0 : Math.Clamp(-(ax * dx + ay * dy) / len2, 0, 1);
        var px = ax + t * dx;
        var py = ay + t * dy;
        return px * px + py * py;
    }
}
