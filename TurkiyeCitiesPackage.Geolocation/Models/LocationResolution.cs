using System;
using System.Collections.Generic;
using System.Text;

namespace TurkiyeCitiesPackage.Geolocation.Models
{
    /// <summary>Konum çözümlemesinin sonucu.</summary>
    public enum LocationResolutionStatus
    {
        /// <summary>İl ve ilçe başarıyla eşleşti.</summary>
        Success,
        /// <summary>Sağlayıcı bu koordinat için adres döndürmedi.</summary>
        ProviderReturnedNoAddress,
        /// <summary>Sağlayıcının döndürdüğü il paketteki kayıtlarla eşleşmedi.</summary>
        ProvinceNotFound,
        /// <summary>İl eşleşti ama ilçe eşleşmedi.</summary>
        DistrictNotFound,
        /// <summary>Geocoding sağlayıcısı ağ, zaman aşımı veya yanıt hatası verdi.</summary>
        ProviderError
    }

    /// <summary>Çözümleme sonucu. Ham koordinat içermez.</summary>
    /// <param name="Status">Sonuç durumu.</param>
    /// <param name="Location">Başarılıysa çözülen konum, değilse <c>null</c>.</param>
    /// <param name="ProviderAddress">Sağlayıcının döndürdüğü ham il/ilçe adı (hata ayıklama için).</param>
    public sealed record LocationResolution(
        LocationResolutionStatus Status,
        ResolvedLocation? Location,
        GeoAddress? ProviderAddress)
    {
        /// <summary>Çözümleme başarılı mı?</summary>
        public bool IsSuccess => Status == LocationResolutionStatus.Success;
    }
}
