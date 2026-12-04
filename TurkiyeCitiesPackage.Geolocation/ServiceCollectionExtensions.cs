using Microsoft.Extensions.DependencyInjection.Extensions;
using TurkiyeCitiesPackage;
using TurkiyeCitiesPackage.Geolocation;
using TurkiyeCitiesPackage.Geolocation.Abstractions;
using TurkiyeCitiesPackage.Geolocation.Boundaries;
using TurkiyeCitiesPackage.Geolocation.Providers;
using TurkiyeCitiesPackage.Geolocation.Verification;

namespace Microsoft.Extensions.DependencyInjection;

/// <summary>TurkiyeCitiesPackage.Geolocation için DI uzantıları.</summary>
public static class ServiceCollectionExtensions
{
    private const string NominatimHttpClientName = "TurkiyeGeolocation.Nominatim";

    /// <summary>
    /// Koordinattan il/ilçe çözümleme (<see cref="ILocationResolver"/>) ve
    /// sürekli konum doğrulama (<see cref="ILocationVerifier"/>, <see cref="ILocationVerificationStore"/>)
    /// servislerini ekler.
    /// </summary>
    /// <remarks>
    /// Varsayılan olarak pakete gömülü çevrimdışı Türkiye ilçe sınır poligonlarını kullanır;
    /// ek yapılandırma veya harici API gerektirmez. İsteğe bağlı olarak
    /// <see cref="GeolocationOptions.UseNominatim"/> ile OpenStreetMap Nominatim de etkinleştirilebilir.
    /// </remarks>
    /// <param name="services">Servis koleksiyonu.</param>
    /// <param name="configure">İsteğe bağlı ayarlar (toleranslar, doğrulama süresi, Nominatim vb.).</param>
    public static IServiceCollection AddTurkiyeGeolocation(
        this IServiceCollection services,
        Action<GeolocationOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(services);

        var options = new GeolocationOptions();
        configure?.Invoke(options);
        options.Validate(); // hata uygulama açılışında, kayıt sırasında fark edilir

        services.Replace(ServiceDescriptor.Singleton(options));
        services.TryAddSingleton<CityServices>(); // yapıcıda JSON yüklediği için tek örnek
        services.TryAddSingleton<DistrictBoundaryIndex>(); // gömülü sınır poligonları (ilk kullanımda yüklenir)
        services.TryAddSingleton<ILocationVerificationStore, MemoryLocationVerificationStore>();

        if (options.IsNominatimConfigured)
        {
            // Nominatim istemcisinde koordinatlar sorgu parametresinde (lat/lon) taşındığı için
            // varsayılan HttpClient URL loglayıcıları kaldırılır (KVKK / gizlilik).
            services.AddHttpClient(NominatimHttpClientName, http =>
                {
                    http.BaseAddress = options.GetNormalizedNominatimBaseUri();
                    http.Timeout = options.RequestTimeout;
                    http.DefaultRequestHeaders.UserAgent.ParseAdd(options.NominatimUserAgent);
                })
                .RemoveAllLoggers();

            if (options.IsHybridModeEnabled)
            {
                services.TryAddSingleton<PolygonGeoProvider>();

                // Hibrit sağlayıcı bellek içi koordinat ızgarası önbelleğini koruması için singleton kaydedilir;
                // her zenginleştirme çağrısında IHttpClientFactory üzerinden taze Nominatim istemcisi üretilir.
                services.Replace(ServiceDescriptor.Singleton<IGeoProvider>(sp =>
                {
                    var primary = sp.GetRequiredService<PolygonGeoProvider>();
                    var factory = sp.GetRequiredService<IHttpClientFactory>();
                    return new HybridGeoProvider(
                        primary,
                        () => new NominatimGeoProvider(factory.CreateClient(NominatimHttpClientName)),
                        options.NeighborhoodEnrichmentTimeout,
                        options.NeighborhoodCacheDuration,
                        sp.GetService<TimeProvider>());
                }));
            }
            else
            {
                services.Replace(ServiceDescriptor.Transient<IGeoProvider>(sp =>
                {
                    var factory = sp.GetRequiredService<IHttpClientFactory>();
                    return new NominatimGeoProvider(factory.CreateClient(NominatimHttpClientName));
                }));
            }
        }
        else
        {
            // Varsayılan: tamamen çevrimdışı gömülü ilçe sınır poligonları.
            services.TryAddSingleton<IGeoProvider, PolygonGeoProvider>();
        }

        services.TryAddTransient<ILocationResolver, LocationResolver>();

        services.TryAddTransient<ILocationVerifier>(sp =>
        {
            // Yedek sağlayıcı yalnızca Nominatim fallback açıkça etkinse bağlanır.
            IGeoProvider? fallback = options.EnableNominatimFallback
                ? new NominatimGeoProvider(
                    sp.GetRequiredService<IHttpClientFactory>().CreateClient(NominatimHttpClientName))
                : null;

            return new LocationVerifier(
                sp.GetRequiredService<DistrictBoundaryIndex>(),
                sp.GetRequiredService<CityServices>(),
                sp.GetRequiredService<GeolocationOptions>(),
                fallback,
                sp.GetService<TimeProvider>());
        });

        return services;
    }

    /// <summary>
    /// Uygulamanın kullanıcı konum atama sağlayıcısını (<see cref="IUserAssignedLocationProvider"/>) kaydeder.
    /// </summary>
    /// <typeparam name="TProvider">Kullanıcının atandığı il/ilçeyi dönen sınıf.</typeparam>
    /// <param name="services">Servis koleksiyonu.</param>
    public static IServiceCollection AddAssignedLocationProvider<TProvider>(this IServiceCollection services)
        where TProvider : class, IUserAssignedLocationProvider
    {
        ArgumentNullException.ThrowIfNull(services);
        services.TryAddScoped<IUserAssignedLocationProvider, TProvider>();
        return services;
    }
}
