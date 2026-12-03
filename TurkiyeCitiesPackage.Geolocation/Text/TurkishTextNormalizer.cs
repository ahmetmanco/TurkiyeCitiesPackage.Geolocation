using System;
using System.Collections.Generic;
using System.Text;

namespace TurkiyeCitiesPackage.Geolocation.Text
{
    /// <summary>İl/ilçe adlarını karşılaştırma için sadeleştirir (küçük harf, ASCII benzeri, tek boşluk).</summary>
    public static class TurkishTextNormalizer
    {
        /// <summary>
        /// Metni karşılaştırmaya uygun biçime çevirir. Türkçe karakterleri sadeleştirir,
        /// tire ve kesme işaretini boşluğa çevirir, fazla boşlukları teke indirir.
        /// </summary>
        /// <param name="value">Normalize edilecek il/ilçe/mahalle adı.</param>
        /// <returns>Normalize edilmiş metin. Girdi boşsa boş string döner.</returns>
        public static string Normalize(string? value)
        {
            if (string.IsNullOrWhiteSpace(value))
                return string.Empty;

            // Ayrık (NFD) gelen Türkçe karakterleri (örn. 's' + çengel) birleşik (NFC) biçime getir.
            value = value.Normalize(NormalizationForm.FormC);

            var sb = new StringBuilder(value.Length);
            var lastWasSpace = true; // baştaki boşlukları atlamak için

            foreach (var ch in value)
            {
                if (char.IsWhiteSpace(ch) || ch == '-' || ch == '\'' || ch == '’')
                {
                    if (!lastWasSpace)
                    {
                        sb.Append(' ');
                        lastWasSpace = true;
                    }
                    continue;
                }

                sb.Append(Map(ch));
                lastWasSpace = false;
            }

            return sb.ToString().TrimEnd();
        }
        /// <summary>
        /// İki adın normalize edildikten sonra aynı olup olmadığını döner.
        /// Normalize sonucu boş olan adlar eşleşmiş sayılmaz.
        /// </summary>
        
        public static bool AreEquivalent(string? a, string? b)
        {
            var na = Normalize(a);
            return na.Length > 0 && na == Normalize(b);
        }

        private static char Map(char ch) => ch switch
        {
            'İ' or 'I' or 'ı' or 'i' or 'î' or 'Î' => 'i',
            'Ş' or 'ş' => 's',
            'Ğ' or 'ğ' => 'g',
            'Ü' or 'ü' or 'û' or 'Û' => 'u',
            'Ö' or 'ö' => 'o',
            'Ç' or 'ç' => 'c',
            'â' or 'Â' => 'a',
            _ => char.ToLowerInvariant(ch)
        };

        private static readonly string[] NeighborhoodSuffixes =
    [" mahallesi", " mahalle", " mah.", " mah", " mh.", " mh", " koyu"];

        /// <summary>
        /// Mahalle/köy adını karşılaştırma için sadeleştirir. Sondaki "Mahallesi", "Mah." gibi ekleri atar.
        /// </summary>
        /// <param name="value">Mahalle adı.</param>
        public static string NormalizeNeighborhood(string? value)
        {
            var n = Normalize(value);
            foreach (var suffix in NeighborhoodSuffixes)
            {
                if (n.EndsWith(suffix, StringComparison.Ordinal))
                    return n[..^suffix.Length].TrimEnd();
            }
            return n;
        }
    }
}

