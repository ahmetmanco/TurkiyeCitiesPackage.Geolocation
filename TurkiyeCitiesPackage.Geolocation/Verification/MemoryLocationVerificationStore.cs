using System.Collections.Concurrent;
using TurkiyeCitiesPackage.Geolocation.Abstractions;

namespace TurkiyeCitiesPackage.Geolocation.Verification;

/// <summary>
/// <see cref="ILocationVerificationStore"/> için tek sunuculu bellek içi (in-memory) uygulama.
/// </summary>
/// <remarks>
/// Birden çok uygulama örneği (load balancer / Kubernetes) çalıştırıyorsanız
/// <see cref="ILocationVerificationStore"/> arayüzünü Redis veya veritabanı ile
/// uygulayıp DI'a kaydetmeniz önerilir.
/// </remarks>
public sealed class MemoryLocationVerificationStore : ILocationVerificationStore
{
    private readonly ConcurrentDictionary<string, LocationVerification> _entries = new(StringComparer.Ordinal);

    /// <inheritdoc />
    public Task SaveAsync(
        string userKey,
        LocationVerification verification,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(userKey);
        ArgumentNullException.ThrowIfNull(verification);

        _entries[userKey] = verification;
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task<LocationVerification?> GetLatestAsync(
        string userKey,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(userKey);

        _entries.TryGetValue(userKey, out var value);
        return Task.FromResult<LocationVerification?>(value);
    }

    /// <inheritdoc />
    public Task ClearAsync(string userKey, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(userKey);

        _entries.TryRemove(userKey, out _);
        return Task.CompletedTask;
    }
}
