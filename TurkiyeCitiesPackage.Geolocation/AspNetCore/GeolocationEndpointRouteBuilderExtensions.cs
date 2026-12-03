using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using TurkiyeCitiesPackage.Geolocation.Abstractions;
using TurkiyeCitiesPackage.Geolocation.Models;
using TurkiyeCitiesPackage.Geolocation.Verification;

namespace TurkiyeCitiesPackage.Geolocation.AspNetCore;

/// <summary>Frontend'den <c>POST /verify</c> endpoint'ine gönderilen istek gövdesi.</summary>
/// <param name="Latitude">Enlem (WGS84).</param>
/// <param name="Longitude">Boylam (WGS84).</param>
/// <param name="AccuracyMeters">Tarayıcının bildirdiği doğruluk yarıçapı (<c>coords.accuracy</c>).</param>
public sealed record VerifyLocationHttpRequest(
    double Latitude,
    double Longitude,
    double? AccuracyMeters = null);

/// <summary>
/// Doğrulama ve durum endpoint'lerinin istemciye döndüğü yanıt.
/// Ham koordinat içermez; salt okunur form gösterimi için atanmış il/ilçe adlarını döner.
/// </summary>
public sealed record VerifyLocationHttpResponse(
    bool IsVerified,
    string Status,
    string Reason,
    int AssignedCityId,
    string AssignedCityName,
    int AssignedDistrictId,
    string AssignedDistrictName,
    DateTimeOffset? VerifiedAtUtc,
    DateTimeOffset? ValidUntilUtc);

/// <summary>
/// Hazır konum doğrulama endpoint'lerini ve gömülü istemci JS dosyasını uygulamaya bağlar.
/// </summary>
public static class GeolocationEndpointRouteBuilderExtensions
{
    private const string ClientScriptResourceName = "TurkiyeCitiesPackage.Geolocation.Client.turkiye-geolocation.js";

    /// <summary>
    /// Aşağıdaki hazır endpoint'leri uygulamaya ekler:
    /// <list type="bullet">
    ///   <item><c>POST {prefix}/verify</c>: İstemciden gelen koordinatı kullanıcının atandığı il/ilçeye göre doğrular ve oturum için kaydeder.</item>
    ///   <item><c>GET {prefix}/status</c>: Mevcut doğrulama durumunu ve salt okunur atanmış il/ilçe bilgisini döner.</item>
    ///   <item><c>GET {prefix}/client.js</c>: Tarayıcıda pop-up bilgilendirme + sürekli doğrulama sağlayan gömülü JS yardımcısını sunar.</item>
    /// </list>
    /// </summary>
    /// <param name="endpoints">Route oluşturucu (<c>WebApplication</c>).</param>
    /// <param name="prefix">Endpoint öneki. Varsayılan: <c>/api/location</c>.</param>
    public static RouteGroupBuilder MapTurkiyeGeolocationEndpoints(
        this IEndpointRouteBuilder endpoints,
        string prefix = "/api/location")
    {
        ArgumentNullException.ThrowIfNull(endpoints);

        var group = endpoints.MapGroup(prefix);

        // 1. Konum doğrulama endpoint'i (oturum açmış kullanıcı zorunlu).
        group.MapPost("/verify", async (
            VerifyLocationHttpRequest body,
            HttpContext httpContext,
            IUserAssignedLocationProvider assignedProvider,
            ILocationVerifier verifier,
            ILocationVerificationStore store,
            CityServices cities,
            GeolocationOptions options,
            CancellationToken ct) =>
        {
            var userKey = VerifiedLocationHttpContextExtensions.ResolveUserKey(httpContext.User);
            if (userKey is null)
                return Results.Unauthorized();

            // Koordinat aralığını doğrula (geçersizse 400).
            GeoCoordinate coordinate;
            try
            {
                coordinate = new GeoCoordinate(body.Latitude, body.Longitude);
            }
            catch (ArgumentOutOfRangeException ex)
            {
                return Results.Problem(
                    title: "Geçersiz koordinat.",
                    detail: ex.Message,
                    statusCode: StatusCodes.Status400BadRequest);
            }

            // Kullanıcının atandığı il/ilçeyi sunucudan oku (istemciden asla alınmaz!).
            var assigned = await assignedProvider.GetAssignedLocationAsync(httpContext.User, ct)
                .ConfigureAwait(false);
            if (assigned is null)
            {
                return Results.Problem(
                    title: "Konum ataması bulunamadı.",
                    detail: "Bu kullanıcı için tanımlı il/ilçe ataması yok.",
                    statusCode: StatusCodes.Status403Forbidden);
            }

            var verification = await verifier.VerifyAsync(
                new LocationVerificationRequest(coordinate, assigned.Value, body.AccuracyMeters),
                ct).ConfigureAwait(false);

            await store.SaveAsync(userKey, verification, ct).ConfigureAwait(false);

            var city = cities.GetCityById(assigned.Value.CityId);
            var district = city is null ? null : cities.GetDistrictById(assigned.Value.CityId, assigned.Value.DistrictId);

            var isVerified = verification.Status == LocationVerificationStatus.Match ||
                             (options.AllowInconclusive && verification.Status == LocationVerificationStatus.Inconclusive);

            return Results.Ok(new VerifyLocationHttpResponse(
                IsVerified: isVerified,
                Status: verification.Status.ToString(),
                Reason: verification.Reason.ToString(),
                AssignedCityId: assigned.Value.CityId,
                AssignedCityName: city?.Name ?? string.Empty,
                AssignedDistrictId: assigned.Value.DistrictId,
                AssignedDistrictName: district?.Name ?? string.Empty,
                VerifiedAtUtc: verification.VerifiedAtUtc,
                ValidUntilUtc: isVerified ? verification.VerifiedAtUtc.Add(options.VerificationValidFor) : null));
        }).RequireAuthorization();

        // 2. Mevcut doğrulama durumu + salt okunur il/ilçe gösterimi için durum endpoint'i.
        group.MapGet("/status", async (
            HttpContext httpContext,
            IUserAssignedLocationProvider assignedProvider,
            ILocationVerificationStore store,
            CityServices cities,
            GeolocationOptions options,
            TimeProvider? time,
            CancellationToken ct) =>
        {
            var userKey = VerifiedLocationHttpContextExtensions.ResolveUserKey(httpContext.User);
            if (userKey is null)
                return Results.Unauthorized();

            var assigned = await assignedProvider.GetAssignedLocationAsync(httpContext.User, ct)
                .ConfigureAwait(false);
            if (assigned is null)
                return Results.NotFound();

            var city = cities.GetCityById(assigned.Value.CityId);
            var district = city is null ? null : cities.GetDistrictById(assigned.Value.CityId, assigned.Value.DistrictId);

            var latest = await store.GetLatestAsync(userKey, ct).ConfigureAwait(false);
            var now = (time ?? TimeProvider.System).GetUtcNow();

            if (latest is null || latest.Expected != assigned.Value)
            {
                return Results.Ok(new VerifyLocationHttpResponse(
                    IsVerified: false,
                    Status: "NotVerified",
                    Reason: "NotVerified",
                    AssignedCityId: assigned.Value.CityId,
                    AssignedCityName: city?.Name ?? string.Empty,
                    AssignedDistrictId: assigned.Value.DistrictId,
                    AssignedDistrictName: district?.Name ?? string.Empty,
                    VerifiedAtUtc: null,
                    ValidUntilUtc: null));
            }

            var expired = now - latest.VerifiedAtUtc > options.VerificationValidFor;
            var accepted = !expired &&
                           (latest.Status == LocationVerificationStatus.Match ||
                            (options.AllowInconclusive && latest.Status == LocationVerificationStatus.Inconclusive));

            return Results.Ok(new VerifyLocationHttpResponse(
                IsVerified: accepted,
                Status: expired ? "Expired" : latest.Status.ToString(),
                Reason: expired ? "Expired" : latest.Reason.ToString(),
                AssignedCityId: assigned.Value.CityId,
                AssignedCityName: city?.Name ?? string.Empty,
                AssignedDistrictId: assigned.Value.DistrictId,
                AssignedDistrictName: district?.Name ?? string.Empty,
                VerifiedAtUtc: latest.VerifiedAtUtc,
                ValidUntilUtc: accepted ? latest.VerifiedAtUtc.Add(options.VerificationValidFor) : null));
        }).RequireAuthorization();

        // 3. Gömülü istemci JS yardımcısı (<script src="/api/location/client.js"></script>).
        group.MapGet("/client.js", () =>
        {
            var stream = typeof(GeolocationEndpointRouteBuilderExtensions).Assembly
                .GetManifestResourceStream(ClientScriptResourceName);

            return stream is null
                ? Results.NotFound()
                : Results.Stream(stream, "application/javascript; charset=utf-8");
        }).AllowAnonymous();

        return group;
    }
}
