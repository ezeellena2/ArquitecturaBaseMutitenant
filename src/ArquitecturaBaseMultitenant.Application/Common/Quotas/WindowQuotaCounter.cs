using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Quotas;

namespace ArquitecturaBaseMultitenant.Application.Common.Quotas;

/// <inheritdoc />
internal sealed class WindowQuotaCounter(IWindowQuotaCounterRepository repository, TimeProvider timeProvider) : IWindowQuotaCounter
{
    public async Task<WindowQuotaTally> TryReserveAsync(IReadOnlyList<WindowQuotaBucket> buckets, int amount, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(buckets);
        var keys = buckets.Select(bucket => bucket.Key).ToArray();
        ValidateBatch(keys, amount);
        foreach (var bucket in buckets)
            bucket.Validate();

        var nowUtc = timeProvider.GetUtcNow().UtcDateTime;
        var counts = await repository.LockAsync(buckets, nowUtc, ct);
        var full = buckets.Where((bucket, index) => counts[index] > bucket.Limit - amount).ToArray();
        if (full.Length > 0)
        {
            var remaining = (full.Max(bucket => bucket.ExpiresAtUtc) - nowUtc).TotalSeconds;
            return new WindowQuotaTally([.. full.Select(bucket => bucket.Key)], (int)Math.Clamp(Math.Ceiling(remaining), 1, int.MaxValue));
        }

        await repository.IncrementAsync(keys, amount, ct);
        return new WindowQuotaTally([], null);
    }

    public Task ReleaseAsync(IReadOnlyList<WindowQuotaKey> keys, int amount, CancellationToken ct)
    {
        ValidateBatch(keys, amount);
        return repository.ReleaseAsync(keys, amount, timeProvider.GetUtcNow().UtcDateTime, ct);
    }

    private static void ValidateBatch(IReadOnlyList<WindowQuotaKey> keys, int amount)
    {
        ArgumentNullException.ThrowIfNull(keys);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(amount);
        if (keys.Count == 0 || keys.Distinct().Count() != keys.Count)
            throw new ArgumentException("A batch must contain distinct quota keys.", nameof(keys));
        foreach (var key in keys)
            key.Validate();
    }
}
