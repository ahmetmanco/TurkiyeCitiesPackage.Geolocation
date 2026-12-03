using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.Extensions.DependencyInjection;
using TurkiyeCitiesPackage.Geolocation.Abstractions;
using TurkiyeCitiesPackage.Geolocation.Verification;

namespace TurkiyeCitiesPackage.Geolocation.AspNetCore;

/// <summary>
/// Controller veya action seviyesinde güncel ve başarılı konum doğrulaması zorunlu kılar.
/// </summary>
/// <remarks>
/// <list type="bullet">
///   <item>Kullanıcı oturum açmamışsa <c>401 Unauthorized</c> döner.</item>
///   <item>Konum hiç doğrulanmamış, süresi dolmuş, ataması değişmiş veya <c>Mismatch</c> ise <c>403 Forbidden</c> (<see cref="ProblemDetails"/>) döner.</item>
///   <item>Başarılıysa doğrulanmış kayıt <see cref="VerifiedLocationHttpContextExtensions.GetVerifiedLocation"/> ile okunabilir.</item>
/// </list>
/// </remarks>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method)]
public sealed class RequireVerifiedLocationAttribute : Attribute, IFilterFactory
{
    /// <summary>
    /// Bu endpoint için <see cref="LocationVerificationStatus.Inconclusive"/> sonucuna izin verilsin mi?
    /// Belirtilmezse <see cref="GeolocationOptions.AllowInconclusive"/> ayarı kullanılır.
    /// </summary>
    public bool AllowInconclusive { get; set; }

    private bool _hasExplicitAllowInconclusive;

    /// <summary>Varsayılan ayarlarla konum doğrulama filtresi oluşturur.</summary>
    public RequireVerifiedLocationAttribute() { }

    /// <summary>Endpoint bazında <c>Inconclusive</c> politikasını belirterek filtre oluşturur.</summary>
    /// <param name="allowInconclusive"><c>Inconclusive</c> sonucuna izin verilsin mi?</param>
    public RequireVerifiedLocationAttribute(bool allowInconclusive)
    {
        AllowInconclusive = allowInconclusive;
        _hasExplicitAllowInconclusive = true;
    }

    /// <inheritdoc />
    public bool IsReusable => false;

    /// <inheritdoc />
    public IFilterMetadata CreateInstance(IServiceProvider serviceProvider) =>
        new VerifiedLocationActionFilter(
            serviceProvider.GetRequiredService<ILocationVerificationStore>(),
            serviceProvider.GetRequiredService<GeolocationOptions>(),
            serviceProvider.GetService<IUserAssignedLocationProvider>(),
            serviceProvider.GetService<TimeProvider>() ?? TimeProvider.System,
            _hasExplicitAllowInconclusive ? AllowInconclusive : null);
}

/// <summary>Minimal API endpoint'lerine konum doğrulama filtresi ekler.</summary>
public static class VerifiedLocationEndpointFilterExtensions
{
    /// <summary>Endpoint'e güncel konum doğrulaması zorunluluğu ekler.</summary>
    /// <param name="builder">Endpoint oluşturucu.</param>
    /// <param name="allowInconclusive">
    /// <c>Inconclusive</c> sonucuna izin verilsin mi? <c>null</c> ise genel ayar kullanılır.
    /// </param>
    public static TBuilder RequireVerifiedLocation<TBuilder>(
        this TBuilder builder,
        bool? allowInconclusive = null) where TBuilder : IEndpointConventionBuilder
    {
        builder.AddEndpointFilter(new VerifiedLocationEndpointFilter(allowInconclusive));
        return builder;
    }
}

/// <summary>MVC / API Controller için iç filtre.</summary>
internal sealed class VerifiedLocationActionFilter(
    ILocationVerificationStore store,
    GeolocationOptions options,
    IUserAssignedLocationProvider? assignedProvider,
    TimeProvider time,
    bool? allowInconclusiveOverride) : IAsyncActionFilter
{
    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        var check = await VerifiedLocationGuard.CheckAsync(
            context.HttpContext,
            store,
            options,
            assignedProvider,
            time,
            allowInconclusiveOverride,
            context.HttpContext.RequestAborted).ConfigureAwait(false);

        if (!check.IsAllowed)
        {
            context.Result = check.StatusCode == StatusCodes.Status401Unauthorized
                ? new UnauthorizedResult()
                : new ObjectResult(check.Problem) { StatusCode = check.StatusCode };
            return;
        }

        context.HttpContext.SetVerifiedLocation(check.Verification!);
        await next().ConfigureAwait(false);
    }
}

/// <summary>Minimal API için iç endpoint filtresi.</summary>
internal sealed class VerifiedLocationEndpointFilter(bool? allowInconclusiveOverride) : IEndpointFilter
{
    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        var services = context.HttpContext.RequestServices;
        var check = await VerifiedLocationGuard.CheckAsync(
            context.HttpContext,
            services.GetRequiredService<ILocationVerificationStore>(),
            services.GetRequiredService<GeolocationOptions>(),
            services.GetService<IUserAssignedLocationProvider>(),
            services.GetService<TimeProvider>() ?? TimeProvider.System,
            allowInconclusiveOverride,
            context.HttpContext.RequestAborted).ConfigureAwait(false);

        if (!check.IsAllowed)
        {
            return check.StatusCode == StatusCodes.Status401Unauthorized
                ? Results.Unauthorized()
                : Results.Problem(check.Problem!);
        }

        context.HttpContext.SetVerifiedLocation(check.Verification!);
        return await next(context).ConfigureAwait(false);
    }
}

/// <summary>Hem MVC hem Minimal API filtrelerinin ortak kullandığı doğrulama denetimi.</summary>
internal static class VerifiedLocationGuard
{
    internal sealed record GuardResult(
        bool IsAllowed,
        int StatusCode,
        ProblemDetails? Problem,
        LocationVerification? Verification);

    public static async Task<GuardResult> CheckAsync(
        HttpContext httpContext,
        ILocationVerificationStore store,
        GeolocationOptions options,
        IUserAssignedLocationProvider? assignedProvider,
        TimeProvider time,
        bool? allowInconclusiveOverride,
        CancellationToken ct)
    {
        var userKey = VerifiedLocationHttpContextExtensions.ResolveUserKey(httpContext.User);
        if (userKey is null)
            return new GuardResult(false, StatusCodes.Status401Unauthorized, null, null);

        var latest = await store.GetLatestAsync(userKey, ct).ConfigureAwait(false);
        if (latest is null)
        {
            return Forbidden(
                "location_verification_required",
                "Konum doğrulaması gerekli.",
                "Bu işlemi yapabilmek için önce konum izni verip konumunuzu doğrulamalısınız.");
        }

        // Süre kontrolü: son doğrulama yapılandırılan süreden eskiyse yeniden doğrulama iste.
        var age = time.GetUtcNow() - latest.VerifiedAtUtc;
        if (age > options.VerificationValidFor)
        {
            return Forbidden(
                "location_verification_expired",
                "Konum doğrulama süresi doldu.",
                "Konum bilginiz güncel değil. Lütfen konum doğrulamasını yenileyin.");
        }

        // Güncel atama kontrolü: kullanıcının sandık/ilçe ataması değiştiyse eski doğrulama geçersizdir.
        if (assignedProvider is not null)
        {
            var currentAssigned = await assignedProvider.GetAssignedLocationAsync(httpContext.User, ct)
                .ConfigureAwait(false);

            if (currentAssigned is null || currentAssigned.Value != latest.Expected)
            {
                return Forbidden(
                    "location_assignment_changed",
                    "Konum ataması değişti.",
                    "Atandığınız il/ilçe bilgisi güncellendiği için konumunuzu yeniden doğrulamalısınız.");
            }
        }

        var allowInconclusive = allowInconclusiveOverride ?? options.AllowInconclusive;
        var accepted = latest.Status == LocationVerificationStatus.Match ||
                       (allowInconclusive && latest.Status == LocationVerificationStatus.Inconclusive);

        if (!accepted)
        {
            var code = latest.Status == LocationVerificationStatus.Mismatch
                ? "location_mismatch"
                : "location_inconclusive";

            var title = latest.Status == LocationVerificationStatus.Mismatch
                ? "Konum atanan ilçe ile eşleşmiyor."
                : "Konum kesin olarak doğrulanamadı.";

            return Forbidden(code, title, $"Doğrulama gerekçesi: {latest.Reason}");
        }

        return new GuardResult(true, StatusCodes.Status200OK, null, latest);
    }

    private static GuardResult Forbidden(string errorCode, string title, string detail)
    {
        var problem = new ProblemDetails
        {
            Status = StatusCodes.Status403Forbidden,
            Title = title,
            Detail = detail,
        };
        problem.Extensions["code"] = errorCode;
        return new GuardResult(false, StatusCodes.Status403Forbidden, problem, null);
    }
}
