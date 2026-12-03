using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using TurkiyeCitiesPackage.Geolocation.Abstractions;
using TurkiyeCitiesPackage.Geolocation.AspNetCore;
using TurkiyeCitiesPackage.Geolocation.Verification;

namespace TurkiyeCitiesPackage.Geolocation.Tests.Verification;

public class RequireVerifiedLocationTests
{
    private static readonly AssignedLocation Bakirkoy = new(34, 7);
    private static readonly AssignedLocation Kadikoy = new(34, 15);

    private sealed class FakeTimeProvider(DateTimeOffset now) : TimeProvider
    {
        public DateTimeOffset Current { get; set; } = now;
        public override DateTimeOffset GetUtcNow() => Current;
    }

    private sealed class FixedAssignedProvider(AssignedLocation? assigned) : IUserAssignedLocationProvider
    {
        public Task<AssignedLocation?> GetAssignedLocationAsync(ClaimsPrincipal user, CancellationToken ct = default) =>
            Task.FromResult(assigned);
    }

    private static DefaultHttpContext CreateContext(string? userId)
    {
        var ctx = new DefaultHttpContext();
        if (userId is not null)
        {
            var identity = new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, userId)], "TestAuth");
            ctx.User = new ClaimsPrincipal(identity);
        }
        return ctx;
    }

    [Fact]
    public async Task Guard_UnauthenticatedUser_Returns401()
    {
        var store = new MemoryLocationVerificationStore();
        var options = new GeolocationOptions();
        var time = new FakeTimeProvider(DateTimeOffset.UtcNow);

        var res = await VerifiedLocationGuard.CheckAsync(
            CreateContext(userId: null), store, options, null, time, null, CancellationToken.None);

        Assert.False(res.IsAllowed);
        Assert.Equal(StatusCodes.Status401Unauthorized, res.StatusCode);
    }

    [Fact]
    public async Task Guard_NoVerificationRecord_Returns403Required()
    {
        var store = new MemoryLocationVerificationStore();
        var options = new GeolocationOptions();
        var time = new FakeTimeProvider(DateTimeOffset.UtcNow);

        var res = await VerifiedLocationGuard.CheckAsync(
            CreateContext("officer-1"), store, options, null, time, null, CancellationToken.None);

        Assert.False(res.IsAllowed);
        Assert.Equal(StatusCodes.Status403Forbidden, res.StatusCode);
        Assert.Equal("location_verification_required", res.Problem!.Extensions["code"]);
    }

    [Fact]
    public async Task Guard_ExpiredVerification_Returns403Expired()
    {
        var now = new DateTimeOffset(2026, 6, 1, 10, 0, 0, TimeSpan.Zero);
        var time = new FakeTimeProvider(now);
        var store = new MemoryLocationVerificationStore();
        var options = new GeolocationOptions { VerificationValidFor = TimeSpan.FromMinutes(5) };

        await store.SaveAsync("officer-1", new LocationVerification(
            LocationVerificationStatus.Match,
            LocationVerificationReason.InsideDistrict,
            Bakirkoy, 34, 7, 100, now));

        // 6 dakika ileri sar
        time.Current = now.AddMinutes(6);

        var res = await VerifiedLocationGuard.CheckAsync(
            CreateContext("officer-1"), store, options, new FixedAssignedProvider(Bakirkoy), time, null, CancellationToken.None);

        Assert.False(res.IsAllowed);
        Assert.Equal("location_verification_expired", res.Problem!.Extensions["code"]);
    }

    [Fact]
    public async Task Guard_AssignmentChanged_Returns403()
    {
        var now = new DateTimeOffset(2026, 6, 1, 10, 0, 0, TimeSpan.Zero);
        var time = new FakeTimeProvider(now);
        var store = new MemoryLocationVerificationStore();
        var options = new GeolocationOptions();

        // Doğrulama Bakırköy içindi ama görevli Kadıköy'e atandı
        await store.SaveAsync("officer-1", new LocationVerification(
            LocationVerificationStatus.Match,
            LocationVerificationReason.InsideDistrict,
            Bakirkoy, 34, 7, 100, now));

        var res = await VerifiedLocationGuard.CheckAsync(
            CreateContext("officer-1"), store, options, new FixedAssignedProvider(Kadikoy), time, null, CancellationToken.None);

        Assert.False(res.IsAllowed);
        Assert.Equal("location_assignment_changed", res.Problem!.Extensions["code"]);
    }

    [Fact]
    public async Task Guard_Mismatch_Returns403Mismatch()
    {
        var now = new DateTimeOffset(2026, 6, 1, 10, 0, 0, TimeSpan.Zero);
        var time = new FakeTimeProvider(now);
        var store = new MemoryLocationVerificationStore();
        var options = new GeolocationOptions();

        await store.SaveAsync("officer-1", new LocationVerification(
            LocationVerificationStatus.Mismatch,
            LocationVerificationReason.DifferentDistrict,
            Bakirkoy, 34, 15, 5000, now));

        var res = await VerifiedLocationGuard.CheckAsync(
            CreateContext("officer-1"), store, options, new FixedAssignedProvider(Bakirkoy), time, null, CancellationToken.None);

        Assert.False(res.IsAllowed);
        Assert.Equal("location_mismatch", res.Problem!.Extensions["code"]);
    }

    [Fact]
    public async Task Guard_FreshMatch_AllowsAndExposesVerifiedLocation()
    {
        var now = new DateTimeOffset(2026, 6, 1, 10, 0, 0, TimeSpan.Zero);
        var time = new FakeTimeProvider(now);
        var store = new MemoryLocationVerificationStore();
        var options = new GeolocationOptions { VerificationValidFor = TimeSpan.FromMinutes(5) };

        var verification = new LocationVerification(
            LocationVerificationStatus.Match,
            LocationVerificationReason.InsideDistrict,
            Bakirkoy, 34, 7, 100, now);

        await store.SaveAsync("officer-1", verification);
        time.Current = now.AddMinutes(2);

        var ctx = CreateContext("officer-1");
        var res = await VerifiedLocationGuard.CheckAsync(
            ctx, store, options, new FixedAssignedProvider(Bakirkoy), time, null, CancellationToken.None);

        Assert.True(res.IsAllowed);
        ctx.SetVerifiedLocation(res.Verification!);
        Assert.Equal(Bakirkoy, ctx.GetVerifiedLocation()!.Expected);
    }

    [Fact]
    public async Task Guard_Inconclusive_RespectsOverrideFlag()
    {
        var now = new DateTimeOffset(2026, 6, 1, 10, 0, 0, TimeSpan.Zero);
        var time = new FakeTimeProvider(now);
        var store = new MemoryLocationVerificationStore();
        var options = new GeolocationOptions { AllowInconclusive = false };

        await store.SaveAsync("officer-1", new LocationVerification(
            LocationVerificationStatus.Inconclusive,
            LocationVerificationReason.OutsideNearBoundary,
            Bakirkoy, 34, 15, 120, now));

        var denied = await VerifiedLocationGuard.CheckAsync(
            CreateContext("officer-1"), store, options, new FixedAssignedProvider(Bakirkoy), time, allowInconclusiveOverride: null, CancellationToken.None);
        Assert.False(denied.IsAllowed);
        Assert.Equal("location_inconclusive", denied.Problem!.Extensions["code"]);

        var allowed = await VerifiedLocationGuard.CheckAsync(
            CreateContext("officer-1"), store, options, new FixedAssignedProvider(Bakirkoy), time, allowInconclusiveOverride: true, CancellationToken.None);
        Assert.True(allowed.IsAllowed);
    }
}
