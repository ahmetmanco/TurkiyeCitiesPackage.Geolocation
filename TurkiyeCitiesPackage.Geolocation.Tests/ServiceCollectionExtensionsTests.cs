using Microsoft.Extensions.DependencyInjection;
using TurkiyeCitiesPackage.Geolocation.Abstractions;
using TurkiyeCitiesPackage.Geolocation.Providers;
using TurkiyeCitiesPackage.Geolocation.Verification;

namespace TurkiyeCitiesPackage.Geolocation.Tests;

public class ServiceCollectionExtensionsTests
{
    private const string ValidUserAgent = "TestApp/1.0 (test@example.com)";

    [Fact]
    public void AddTurkiyeGeolocation_WithoutConfiguration_UsesEmbeddedPolygonProvider()
    {
        var services = new ServiceCollection();
        services.AddTurkiyeGeolocation();
        using var provider = services.BuildServiceProvider();

        Assert.IsType<PolygonGeoProvider>(provider.GetRequiredService<IGeoProvider>());
        Assert.IsType<LocationResolver>(provider.GetRequiredService<ILocationResolver>());
        Assert.IsType<LocationVerifier>(provider.GetRequiredService<ILocationVerifier>());
        Assert.IsType<MemoryLocationVerificationStore>(provider.GetRequiredService<ILocationVerificationStore>());
    }

    [Fact]
    public void AddTurkiyeGeolocation_WithNominatim_UsesNominatimProvider()
    {
        var services = new ServiceCollection();
        services.AddTurkiyeGeolocation(o => o.UseNominatim(ValidUserAgent));
        using var provider = services.BuildServiceProvider();

        Assert.IsType<NominatimGeoProvider>(provider.GetRequiredService<IGeoProvider>());
        Assert.IsType<LocationResolver>(provider.GetRequiredService<ILocationResolver>());
    }

    [Fact]
    public void AddTurkiyeGeolocation_WithHybridNominatim_UsesHybridGeoProviderAsSingleton()
    {
        var services = new ServiceCollection();
        services.AddTurkiyeGeolocation(o => o.UseHybridNominatim(ValidUserAgent));
        using var provider = services.BuildServiceProvider();

        var first = provider.GetRequiredService<IGeoProvider>();
        var second = provider.GetRequiredService<IGeoProvider>();

        Assert.IsType<HybridGeoProvider>(first);
        Assert.Same(first, second);
        Assert.IsType<LocationResolver>(provider.GetRequiredService<ILocationResolver>());
    }

    [Fact]
    public void AddTurkiyeGeolocation_Throws_ForInvalidHybridEnrichmentTimeout()
    {
        var services = new ServiceCollection();

        Assert.Throws<ArgumentException>(() =>
            services.AddTurkiyeGeolocation(o => o.UseHybridNominatim(
                ValidUserAgent,
                enrichmentTimeout: TimeSpan.Zero)));
    }

    [Fact]
    public void AddTurkiyeGeolocation_Throws_ForNegativeHybridCacheDuration()
    {
        var services = new ServiceCollection();

        Assert.Throws<ArgumentException>(() =>
            services.AddTurkiyeGeolocation(o => o.UseHybridNominatim(
                ValidUserAgent,
                cacheDuration: TimeSpan.FromSeconds(-1))));
    }

    [Fact]
    public void AddTurkiyeGeolocation_RegistersCityServicesAsSingleton()
    {
        var services = new ServiceCollection();
        services.AddTurkiyeGeolocation();
        using var provider = services.BuildServiceProvider();

        var a = provider.GetRequiredService<CityServices>();
        var b = provider.GetRequiredService<CityServices>();

        Assert.Same(a, b);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("app/1.0 mail@example.com")] // e-posta parantezsiz geçersiz
    public void AddTurkiyeGeolocation_Throws_ForInvalidUserAgent(string userAgent)
    {
        var services = new ServiceCollection();

        Assert.Throws<ArgumentException>(
            () => services.AddTurkiyeGeolocation(o => o.UseNominatim(userAgent)));
    }

    [Fact]
    public void AddTurkiyeGeolocation_Throws_ForInvalidVerificationValidFor()
    {
        var services = new ServiceCollection();

        Assert.Throws<ArgumentException>(
            () => services.AddTurkiyeGeolocation(o => o.VerificationValidFor = TimeSpan.Zero));
    }

    [Fact]
    public void AddTurkiyeGeolocation_Throws_WhenFallbackEnabledWithoutNominatim()
    {
        var services = new ServiceCollection();

        Assert.Throws<ArgumentException>(
            () => services.AddTurkiyeGeolocation(o => o.EnableNominatimFallback = true));
    }
}
