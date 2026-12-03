using TurkiyeCitiesPackage.Geolocation.Text;

namespace TurkiyeCitiesPackage.Geolocation.Text;

/// <summary>
/// Dış kaynaktan gelen ilçe adını TurkiyeCitiesPackage ilçe kaydıyla eşleştirir.
/// Hem Nominatim çözümlemesinde hem de sınır verisi üretiminde aynı kurallar kullanılsın
/// diye <see cref="LocationResolver"/> içinden buraya taşındı.
/// </summary>
internal static class DistrictNameMatcher
{
    /// <summary>İlçe kaydını bulur; eşleşme yoksa <c>null</c>.</summary>
    /// <param name="districts">İlin ilçeleri.</param>
    /// <param name="provinceName">İl adı (ör. "Bolu").</param>
    /// <param name="districtName">Kaynaktaki ilçe adı (ör. "Bolu Merkez", "Merkez", "Bolu").</param>
    public static District? Find(IEnumerable<District> districts, string? provinceName, string? districtName)
    {
        var list = districts as IReadOnlyCollection<District> ?? districts.ToList();
        var name = TurkishTextNormalizer.Normalize(districtName);
        if (name.Length == 0)
            return null;

        var province = TurkishTextNormalizer.Normalize(provinceName);

        // 1. Doğrudan eşleşme
        var match = list.FirstOrDefault(d => TurkishTextNormalizer.Normalize(d.Name) == name);
        if (match is not null)
            return match;

        // 2. Parantez içindeki "(merkez)", "(merkez ilce)" vb. ya da "merkezi", "district" gibi ekleri temizle
        var cleaned = CleanAdminSuffixes(name);
        if (cleaned != name)
        {
            match = list.FirstOrDefault(d => TurkishTextNormalizer.Normalize(d.Name) == cleaned);
            if (match is not null)
                return match;
            name = cleaned;
        }

        // 3. "Bolu Merkez" gibi adlarda il adı önekini at ve tekrar dene
        if (province.Length > 0 && name.StartsWith(province + " ", StringComparison.Ordinal))
        {
            var rest = name[(province.Length + 1)..];
            match = list.FirstOrDefault(d => TurkishTextNormalizer.Normalize(d.Name) == rest);
            if (match is not null)
                return match;
            name = rest;
        }

        // 4. "Merkez" sonekini at ("Gediz Merkez" → "Gediz"; "Merkezefendi" etkilenmez)
        if (name.EndsWith(" merkez", StringComparison.Ordinal))
        {
            var withoutMerkez = name[..^" merkez".Length];
            match = list.FirstOrDefault(d => TurkishTextNormalizer.Normalize(d.Name) == withoutMerkez);
            if (match is not null)
                return match;
            name = withoutMerkez;
        }

        // 5. Kaynak ilçe yerine il adını ya da "Merkez" döndürdüyse Merkez ilçesine düş
        if (name == province || name == "merkez")
            return list.FirstOrDefault(d => TurkishTextNormalizer.Normalize(d.Name) == "merkez");

        return null;
    }

    // OSM / geoBoundaries kayıtlarında geçen "(merkez)", "(merkez ilce)", "merkezi", "district" gibi sonekleri sadeleştirir.
    private static string CleanAdminSuffixes(string normalized)
    {
        string[] suffixes =
        [
            " (merkez ilce)",
            " (merkez)",
            " merkezi",
            " district",
        ];

        foreach (var suffix in suffixes)
        {
            if (normalized.EndsWith(suffix, StringComparison.Ordinal))
                return normalized[..^suffix.Length].TrimEnd();
        }
        return normalized;
    }
}
