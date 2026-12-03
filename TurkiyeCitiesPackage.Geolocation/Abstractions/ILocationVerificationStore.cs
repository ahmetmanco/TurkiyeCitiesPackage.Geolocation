using TurkiyeCitiesPackage.Geolocation.Verification;

namespace TurkiyeCitiesPackage.Geolocation.Abstractions;

/// <summary>
/// Kullanıcıların son konum doğrulama sonuçlarını saklar.
/// Varsayılan olarak bellek içi (<see cref="MemoryLocationVerificationStore"/>) kayıtlıdır;
/// çok sunuculu (load-balanced) ortamlarda Redis/veritabanı tabanlı özel bir uygulama ile değiştirilebilir.
/// </summary>
/// <remarks>
/// <see cref="LocationVerification"/> ham koordinat içermez; yalnızca karar, il/ilçe kimlikleri
/// ve doğrulama zamanı saklanır.
/// </remarks>
public interface ILocationVerificationStore
{
    /// <summary>Kullanıcının en son doğrulama sonucunu kaydeder (öncekinin üzerine yazar).</summary>
    /// <param name="userKey">Kullanıcıyı tekil tanımlayan anahtar (örn. kullanıcı kimliği).</param>
    /// <param name="verification">Doğrulama sonucu.</param>
    /// <param name="cancellationToken">İptal belirteci.</param>
    Task SaveAsync(string userKey, LocationVerification verification, CancellationToken cancellationToken = default);

    /// <summary>Kullanıcının son doğrulama sonucunu döner; kayıt yoksa <c>null</c>.</summary>
    /// <param name="userKey">Kullanıcıyı tekil tanımlayan anahtar.</param>
    /// <param name="cancellationToken">İptal belirteci.</param>
    Task<LocationVerification?> GetLatestAsync(string userKey, CancellationToken cancellationToken = default);

    /// <summary>Kullanıcının doğrulama kaydını siler (ör. oturum kapatılırken).</summary>
    /// <param name="userKey">Kullanıcıyı tekil tanımlayan anahtar.</param>
    /// <param name="cancellationToken">İptal belirteci.</param>
    Task ClearAsync(string userKey, CancellationToken cancellationToken = default);
}
