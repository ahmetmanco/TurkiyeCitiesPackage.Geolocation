using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using TurkiyeCitiesPackage.Geolocation.Verification;

namespace TurkiyeCitiesPackage.Geolocation.AspNetCore;

/// <summary>
/// <see cref="HttpContext"/> üzerinden doğrulanmış konum bilgisine erişim uzantıları.
/// </summary>
public static class VerifiedLocationHttpContextExtensions
{
    internal const string VerifiedLocationItemKey = "TurkiyeCitiesPackage.Geolocation.VerifiedLocation";

    /// <summary>
    /// <see cref="RequireVerifiedLocationAttribute"/> veya <c>.RequireVerifiedLocation()</c>
    /// filtresinden geçmiş bir istekte doğrulanmış konum bilgisini döner.
    /// </summary>
    /// <remarks>
    /// Controller/endpoint içinde il ve ilçe kimliğini istemciden almak yerine
    /// <c>HttpContext.GetVerifiedLocation()!.Expected</c> üzerinden okumanız önerilir.
    /// </remarks>
    /// <param name="context">Geçerli HTTP bağlamı.</param>
    /// <returns>Doğrulanmış konum kaydı; filtre çalışmadıysa <c>null</c>.</returns>
    public static LocationVerification? GetVerifiedLocation(this HttpContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        return context.Items.TryGetValue(VerifiedLocationItemKey, out var value)
            ? value as LocationVerification
            : null;
    }

    internal static void SetVerifiedLocation(this HttpContext context, LocationVerification verification) =>
        context.Items[VerifiedLocationItemKey] = verification;

    /// <summary>Oturum açmış kullanıcıyı doğrulama deposu için tekil anahtara çevirir.</summary>
    internal static string? ResolveUserKey(ClaimsPrincipal? user)
    {
        if (user?.Identity?.IsAuthenticated != true)
            return null;

        return user.FindFirstValue(ClaimTypes.NameIdentifier)
            ?? user.FindFirstValue("sub")
            ?? user.Identity.Name;
    }
}
