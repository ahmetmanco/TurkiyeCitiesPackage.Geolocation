// -----------------------------------------------------------------------------
// BoundaryDataGenerator
//
// geoBoundaries (OpenStreetMap kaynaklı, ODbL 1.0) Türkiye ADM1 (il) ve ADM2 (ilçe)
// GeoJSON dosyalarını okuyup her ilçeyi TurkiyeCitiesPackage kimlikleriyle eşleştirir
// ve paketin içine gömülen sıkıştırılmış veri dosyasını üretir.
//
// Kullanım:
//   dotnet run --project tools/BoundaryDataGenerator -- <ADM1.geojson> <ADM2.geojson> <çıktı.json.gz>
//
// Kaynak dosyalar:
//   https://github.com/wmgeolab/geoBoundaries/tree/main/releaseData/gbOpen/TUR
// -----------------------------------------------------------------------------

using System.IO.Compression;
using System.Text.Json;
using TurkiyeCitiesPackage;
using TurkiyeCitiesPackage.Geolocation.Boundaries;
using TurkiyeCitiesPackage.Geolocation.Text;

if (args.Length != 3)
{
    Console.Error.WriteLine("Kullanım: BoundaryDataGenerator <ADM1.geojson> <ADM2.geojson> <çıktı.json.gz>");
    return 1;
}

var cities = new CityServices();
var provinces = ReadFeatures(args[0]);
var districts = ReadFeatures(args[1]);
Console.WriteLine($"İl poligonu: {provinces.Count}, ilçe poligonu: {districts.Count}");

// İl poligonlarını plaka koduna göre hazırla ("TR-34" → 34). TurkiyeCitiesPackage'ta il Id = plaka kodu.
var provinceGeoms = provinces
    .Select(p => (CityId: int.Parse(p.Iso["TR-".Length..]), Geometry: new BoundaryGeometry(p.Rings)))
    .ToList();

// Kaynak veri (OSM/geoBoundaries) ile TurkiyeCitiesPackage 2.0.0 arasında yazım/dil farkı olan ilçeler.
// Anahtar: kaynaktaki normalize ilçe adı → TurkiyeCitiesPackage'taki ilçe adı.
var globalAliases = new Dictionary<string, string>(StringComparer.Ordinal)
{
    ["imbros"] = "Gökçeada",
    ["prince islands"] = "Adalar",
    ["19 mayis"] = "Ondokuz Mayıs",
    ["marmaraereglisi"] = "Marmara Ereğlisi",
    ["karakeceli"] = "Karakeçili",
    // TurkiyeCitiesPackage 2.0.0 veri dosyasındaki bilinen yazım farkları:
    ["acipayam"] = "Acıpaşam",
    ["mihalgazi"] = "Mihakgazi",
};

var entries = new Dictionary<(int, int), DistrictBoundaryEntry>();
var unmatched = new List<string>();

foreach (var feature in districts)
{
    // 1. İlçenin düşebileceği aday illeri oy sırasına göre bul.
    //    (Sadeleştirilmiş poligonlarda sınır köşeleri komşu ile taşabildiği için
    //    en çok oy alan ilde isim eşleşmezse oy alan diğer illere de bakılır.)
    var candidateCityIds = RankCandidateProvinces(feature.Rings, provinceGeoms);
    if (candidateCityIds.Count == 0)
    {
        unmatched.Add($"[il bulunamadı] {feature.Name}");
        continue;
    }

    var normalizedFeatureName = TurkishTextNormalizer.Normalize(feature.Name);
    var lookupName = globalAliases.GetValueOrDefault(normalizedFeatureName, feature.Name);

    int? matchedCityId = null;
    District? matchedDistrict = null;

    foreach (var cid in candidateCityIds)
    {
        var city = cities.GetCityById(cid);
        if (city is null)
            continue;

        var cityDistricts = cities.GetDistrictsByCityId(cid);
        var found = DistrictNameMatcher.Find(cityDistricts, city.Name, lookupName);
        if (found is not null)
        {
            matchedCityId = cid;
            matchedDistrict = found;
            break;
        }
    }

    if (matchedCityId is null || matchedDistrict is null)
    {
        var primaryCity = cities.GetCityById(candidateCityIds[0])?.Name ?? candidateCityIds[0].ToString();
        unmatched.Add($"[ilçe eşleşmedi] {primaryCity} / {feature.Name}");
        continue;
    }

    // 2. Aynı ilçeye birden çok parça düşerse halkaları birleştir (MultiPolygon).
    var key = (matchedCityId.Value, matchedDistrict.Id);
    if (entries.TryGetValue(key, out var existing))
    {
        existing.Rings = [.. existing.Rings, .. feature.Rings];
    }
    else
    {
        entries[key] = new DistrictBoundaryEntry
        {
            CityId = matchedCityId.Value,
            DistrictId = matchedDistrict.Id,
            Name = feature.Name,
            Rings = feature.Rings,
        };
    }
}

// Paketteki ama sınır verisi olmayan ilçeleri raporla.
var missing = cities.GetAllCities()
    .SelectMany(c => cities.GetDistrictsByCityId(c.Id).Select(d => (City: c, District: d)))
    .Where(x => !entries.ContainsKey((x.City.Id, x.District.Id)))
    .Select(x => $"{x.City.Name} / {x.District.Name}")
    .ToList();

Console.WriteLine($"Eşleşen ilçe: {entries.Count}");
Console.WriteLine($"Eşleşmeyen kaynak kaydı: {unmatched.Count}");
unmatched.ForEach(u => Console.WriteLine("  " + u));
Console.WriteLine($"Sınır verisi olmayan paket ilçesi: {missing.Count}");
missing.ForEach(m => Console.WriteLine("  " + m));

var output = new BoundaryDataFile
{
    Source = "geoBoundaries (William & Mary geoLab) — OpenStreetMap katkıcıları, osm-boundaries.com",
    License = "ODbL-1.0 (© OpenStreetMap contributors)",
    Version = "geoBoundaries gbOpen TUR ADM2 2021, kaynak güncelleme 2023-01-19",
    Districts = entries.Values.OrderBy(e => e.CityId).ThenBy(e => e.DistrictId).ToList(),
};

Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(args[2]))!);
await using (var fs = File.Create(args[2]))
await using (var gz = new GZipStream(fs, CompressionLevel.SmallestSize))
{
    await JsonSerializer.SerializeAsync(gz, output);
}
Console.WriteLine($"Yazıldı: {args[2]} ({new FileInfo(args[2]).Length / 1024} KB)");
return 0;

// --- Yardımcılar -------------------------------------------------------------

static List<int> RankCandidateProvinces(double[][] rings, List<(int CityId, BoundaryGeometry Geometry)> provinces)
{
    var votes = new Dictionary<int, int>();

    // Önce poligonun kapsayan dikdörtgen merkezine ağır oy ver (sınır köşelerinden daha güvenilir).
    var geom = new BoundaryGeometry(rings);
    var centerLat = (geom.MinLat + geom.MaxLat) / 2.0;
    var centerLon = (geom.MinLon + geom.MaxLon) / 2.0;
    foreach (var (cityId, pGeom) in provinces)
    {
        if (pGeom.Contains(centerLat, centerLon))
        {
            votes[cityId] = votes.GetValueOrDefault(cityId) + 50;
            break;
        }
    }

    // Ardından köşe noktalarından oy topla.
    foreach (var ring in rings)
    {
        var step = Math.Max(1, ring.Length / 2 / 200);
        for (var i = 0; i + 1 < ring.Length; i += 2 * step)
        {
            foreach (var (cityId, pGeom) in provinces)
            {
                if (pGeom.Contains(ring[i + 1], ring[i]))
                {
                    votes[cityId] = votes.GetValueOrDefault(cityId) + 1;
                    break;
                }
            }
        }
    }

    // Hiç oy alamayan durumlar (küçük adalar vb.) için en yakın il sınırını ekle.
    if (votes.Count == 0)
    {
        var nearest = provinces
            .OrderBy(p => p.Geometry.DistanceToBoundaryMeters(centerLat, centerLon))
            .Take(3)
            .Select(p => p.CityId)
            .ToList();
        return nearest;
    }

    return votes.OrderByDescending(v => v.Value).Select(v => v.Key).ToList();
}

static List<Feature> ReadFeatures(string path)
{
    using var doc = JsonDocument.Parse(File.ReadAllBytes(path));
    var list = new List<Feature>();

    foreach (var f in doc.RootElement.GetProperty("features").EnumerateArray())
    {
        var props = f.GetProperty("properties");
        var geom = f.GetProperty("geometry");
        var rings = new List<double[]>();

        switch (geom.GetProperty("type").GetString())
        {
            case "Polygon":
                foreach (var ring in geom.GetProperty("coordinates").EnumerateArray())
                    rings.Add(ReadRing(ring));
                break;
            case "MultiPolygon":
                foreach (var poly in geom.GetProperty("coordinates").EnumerateArray())
                    foreach (var ring in poly.EnumerateArray())
                        rings.Add(ReadRing(ring));
                break;
        }

        list.Add(new Feature(
            props.GetProperty("shapeName").GetString() ?? string.Empty,
            props.TryGetProperty("shapeISO", out var iso) ? iso.GetString() ?? string.Empty : string.Empty,
            [.. rings]));
    }
    return list;
}

// [[lon, lat], ...] → [lon, lat, lon, lat, ...]; 5 ondalık (~1 m) yeterli ve dosyayı küçültür.
static double[] ReadRing(JsonElement ring)
{
    var flat = new List<double>();
    foreach (var pt in ring.EnumerateArray())
    {
        flat.Add(Math.Round(pt[0].GetDouble(), 5));
        flat.Add(Math.Round(pt[1].GetDouble(), 5));
    }
    return [.. flat];
}

internal sealed record Feature(string Name, string Iso, double[][] Rings);
