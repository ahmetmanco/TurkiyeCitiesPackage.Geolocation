using System.Security.Claims;
using TurkiyeCitiesPackage.Geolocation.Verification;

namespace TurkiyeCitiesPackage.Geolocation.Abstractions;

/// <summary>
/// Giriş yapmış kullanıcının (ör. sandık görevlisinin) sunucu tarafında atandığı
/// il ve ilçe kimliklerini döndüren uygulama sözleşmesi.
/// </summary>
/// <remarks>
/// Güvenlik ilkesi: İl ve ilçe bilgisi hiçbir zaman istemciden (form veya GPS) alınmamalı,
/// doğrudan sunucudaki atama kaydından okunmalıdır.
/// </remarks>
public interface IUserAssignedLocationProvider
{
    /// <summary>Kullanıcının atandığı il ve ilçeyi döner; atama yoksa <c>null</c>.</summary>
    /// <param name="user">Giriş yapmış kullanıcı (<c>HttpContext.User</c>).</param>
    /// <param name="cancellationToken">İptal belirteci.</param>
    Task<AssignedLocation?> GetAssignedLocationAsync(
        ClaimsPrincipal user,
        CancellationToken cancellationToken = default);
}
