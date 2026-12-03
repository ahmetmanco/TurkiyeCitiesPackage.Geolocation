using System.Text.Json.Serialization;

namespace TurkiyeCitiesPackage.Geolocation.Boundaries;

/// <summary>
/// Pakete gömülü sınır veri dosyasının şeması
/// (<c>Data/district-boundaries.json.gz</c>).
/// Dosya <c>tools/BoundaryDataGenerator</c> aracıyla üretilir.
/// </summary>
/// <remarks>Alan adları dosya boyutunu küçültmek için kısa tutulmuştur.</remarks>
internal sealed class BoundaryDataFile
{
    /// <summary>Verinin kaynağı (atıf için).</summary>
    [JsonPropertyName("source")]
    public string Source { get; set; } = string.Empty;

    /// <summary>Verinin lisansı (OSM kaynaklı veri için ODbL 1.0).</summary>
    [JsonPropertyName("license")]
    public string License { get; set; } = string.Empty;

    /// <summary>Kaynak verinin sürümü / güncellenme tarihi.</summary>
    [JsonPropertyName("version")]
    public string Version { get; set; } = string.Empty;

    /// <summary>İlçe sınırları.</summary>
    [JsonPropertyName("districts")]
    public List<DistrictBoundaryEntry> Districts { get; set; } = [];
}

/// <summary>Tek bir ilçenin sınır kaydı.</summary>
internal sealed class DistrictBoundaryEntry
{
    /// <summary>TurkiyeCitiesPackage il kimliği (plaka kodu ile aynı).</summary>
    [JsonPropertyName("c")]
    public int CityId { get; set; }

    /// <summary>TurkiyeCitiesPackage ilçe kimliği.</summary>
    [JsonPropertyName("d")]
    public int DistrictId { get; set; }

    /// <summary>Kaynak veride geçen ilçe adı (hata ayıklama için).</summary>
    [JsonPropertyName("n")]
    public string Name { get; set; } = string.Empty;

    /// <summary>Tüm halkalar; her biri <c>[lon, lat, lon, lat, ...]</c> biçiminde.</summary>
    [JsonPropertyName("r")]
    public double[][] Rings { get; set; } = [];
}
