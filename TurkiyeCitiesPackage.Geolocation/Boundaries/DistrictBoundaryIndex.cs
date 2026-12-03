using System.IO.Compression;
using System.Text.Json;

namespace TurkiyeCitiesPackage.Geolocation.Boundaries;

/// <summary>Bir ilçenin sınır geometrisi ve TurkiyeCitiesPackage kimlikleri.</summary>
/// <param name="CityId">İl kimliği.</param>
/// <param name="DistrictId">İlçe kimliği.</param>
/// <param name="Name">Kaynak veride geçen ilçe adı.</param>
/// <param name="Geometry">İlçe sınır geometrisi.</param>
internal sealed record DistrictBoundary(int CityId, int DistrictId, string Name, BoundaryGeometry Geometry);

/// <summary>
/// İl/ilçe sınırlarına hızlı erişim sağlayan dizin.
/// Pakete gömülü veriyi ilk kullanımda bir kez yükler ve bellekte tutar (thread-safe).
/// </summary>
/// <remarks>DI içinde singleton olarak kaydedilir.</remarks>
public sealed class DistrictBoundaryIndex
{
    /// <summary>Gömülü veri dosyasının manifest kaynak adı.</summary>
    internal const string EmbeddedResourceName = "TurkiyeCitiesPackage.Geolocation.Data.district-boundaries.json.gz";

    // Lazy: veri (~birkaç MB) uygulama açılışını yavaşlatmasın, ilk doğrulamada yüklensin.
    private readonly Lazy<Loaded> _data;

    /// <summary>Pakete gömülü sınır verisini kullanan dizin oluşturur.</summary>
    public DistrictBoundaryIndex()
        : this(() => LoadEmbedded())
    {
    }

    /// <summary>Test ve özel veri kaynakları için: veriyi verilen fabrikadan yükler.</summary>
    internal DistrictBoundaryIndex(Func<BoundaryDataFile> loader)
    {
        _data = new Lazy<Loaded>(() => Build(loader()), LazyThreadSafetyMode.ExecutionAndPublication);
    }

    /// <summary>Verinin kaynağı (atıf metni).</summary>
    public string Source => _data.Value.File.Source;

    /// <summary>Verinin lisansı.</summary>
    public string License => _data.Value.File.License;

    /// <summary>Dizindeki ilçe sayısı.</summary>
    public int Count => _data.Value.All.Count;

    /// <summary>Belirtilen ilçe için sınır verisi var mı?</summary>
    /// <param name="cityId">İl kimliği.</param>
    /// <param name="districtId">İlçe kimliği.</param>
    public bool HasDistrict(int cityId, int districtId) =>
        _data.Value.ByKey.ContainsKey((cityId, districtId));

    /// <summary>İlçe sınırını döndürür; veri yoksa <c>null</c>.</summary>
    internal DistrictBoundary? Get(int cityId, int districtId) =>
        _data.Value.ByKey.GetValueOrDefault((cityId, districtId));

    /// <summary>İldeki tüm ilçe sınırları.</summary>
    internal IReadOnlyList<DistrictBoundary> GetByCity(int cityId) =>
        _data.Value.ByCity.GetValueOrDefault(cityId) ?? [];

    /// <summary>Noktayı içeren ilçeyi bulur; Türkiye dışındaysa veya veri yoksa <c>null</c>.</summary>
    /// <param name="latitude">Enlem.</param>
    /// <param name="longitude">Boylam.</param>
    internal DistrictBoundary? FindContaining(double latitude, double longitude)
    {
        // ~1000 ilçe için doğrusal tarama + dikdörtgen ön elemesi mikro saniyeler sürer;
        // R-tree gibi karmaşık bir yapıya şimdilik gerek yok.
        foreach (var d in _data.Value.All)
        {
            if (d.Geometry.Contains(latitude, longitude))
                return d;
        }
        return null;
    }

    /// <summary>Gömülü kaynaktan (gzip'li JSON) veri dosyasını okur.</summary>
    internal static BoundaryDataFile LoadEmbedded()
    {
        using var stream = typeof(DistrictBoundaryIndex).Assembly.GetManifestResourceStream(EmbeddedResourceName)
            ?? throw new InvalidOperationException($"Gömülü sınır verisi bulunamadı: {EmbeddedResourceName}");
        using var gzip = new GZipStream(stream, CompressionMode.Decompress);
        return JsonSerializer.Deserialize<BoundaryDataFile>(gzip)
            ?? throw new InvalidOperationException("Sınır verisi okunamadı.");
    }

    private static Loaded Build(BoundaryDataFile file)
    {
        var all = file.Districts
            .Where(e => e.Rings.Length > 0)
            .Select(e => new DistrictBoundary(e.CityId, e.DistrictId, e.Name, new BoundaryGeometry(e.Rings)))
            .ToList();

        return new Loaded(
            file,
            all,
            all.ToDictionary(d => (d.CityId, d.DistrictId)),
            all.GroupBy(d => d.CityId).ToDictionary(g => g.Key, g => (IReadOnlyList<DistrictBoundary>)g.ToList()));
    }

    private sealed record Loaded(
        BoundaryDataFile File,
        IReadOnlyList<DistrictBoundary> All,
        Dictionary<(int, int), DistrictBoundary> ByKey,
        Dictionary<int, IReadOnlyList<DistrictBoundary>> ByCity);
}
