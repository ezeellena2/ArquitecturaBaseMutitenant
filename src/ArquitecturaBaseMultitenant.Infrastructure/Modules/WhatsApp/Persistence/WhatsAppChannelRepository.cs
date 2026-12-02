using ArquitecturaBaseMultitenant.Application.Common.Exceptions;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Extensions;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp.Persistence;

internal sealed class WhatsAppChannelRepository(ApplicationDbContext context, ITenantContext tenant) : IWhatsAppChannelRepository
{
    private const string PlatformLock = "module:whatsapp:platform-channel";

    public Task LockNumberAsync(string phoneNumberId, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(phoneNumberId);
        return context.AcquireAdvisoryLocksAsync([ChannelLock(phoneNumberId)], ct);
    }

    public Task LockWabaAsync(string wabaId, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(wabaId);
        return context.AcquireAdvisoryLocksAsync([WabaLock(wabaId)], ct);
    }

    public Task LockConnectionAsync(string? phoneNumberId, string? wabaId, bool includePlatform = false, CancellationToken ct = default)
    {
        var keys = new List<string>(3);
        if (!string.IsNullOrWhiteSpace(phoneNumberId)) keys.Add(ChannelLock(phoneNumberId));
        if (!string.IsNullOrWhiteSpace(wabaId)) keys.Add(WabaLock(wabaId));
        if (includePlatform) keys.Add(PlatformLock);
        return context.AcquireAdvisoryLocksAsync(keys, ct);
    }

    public async Task LockWabasWithNumbersAsync(IReadOnlyCollection<string> wabaIds, CancellationToken ct)
    {
        context.RequireTransaction();
        var ids = wabaIds.Where(id => !string.IsNullOrWhiteSpace(id)).Distinct(StringComparer.Ordinal).ToArray();
        if (ids.Length == 0) return;
        var numbers = await ActiveNumbersAsync(ids, ct);
        await context.AcquireAdvisoryLocksAsync([.. numbers.Select(ChannelLock), .. ids.Select(WabaLock)], ct);
        // Un número que se conectó entre la lectura y el lock de su cuenta ya terminó (el alta toma ese lock): se toma ahora.
        var late = (await ActiveNumbersAsync(ids, ct)).Except(numbers, StringComparer.Ordinal).ToArray();
        if (late.Length > 0) await context.AcquireAdvisoryLocksAsync(late.Select(ChannelLock), ct);
    }

    private async Task<string[]> ActiveNumbersAsync(string[] wabaIds, CancellationToken ct) =>
        await context.Set<WhatsAppChannel>().AsNoTracking()
            .Where(value => wabaIds.Contains(value.WabaId) && value.Status != WhatsAppNumberStatus.Disconnected)
            .Select(value => value.PhoneNumberId).ToArrayAsync(ct);

    private static string ChannelLock(string phoneNumberId) => "module:whatsapp:channel:" + phoneNumberId.Trim();
    private static string WabaLock(string wabaId) => "module:whatsapp:waba:" + wabaId.Trim();

    public async Task<WhatsAppChannel?> GetOrganizationAsync(Guid id, uint? expectedVersion, CancellationToken ct)
    {
        context.RequireTransaction();
        var organizationId = tenant.RequiredTenantId;
        var row = await context.Set<WhatsAppChannel>().SingleOrDefaultAsync(value => value.Id == id
            && value.OrganizationId == organizationId && value.Status != WhatsAppNumberStatus.Disconnected, ct);
        return Expect(row, expectedVersion);
    }

    public async Task<WhatsAppChannel?> GetPlatformAsync(uint? expectedVersion, CancellationToken ct)
    {
        context.RequireTransaction();
        await context.AcquireAdvisoryLocksAsync([PlatformLock], ct);
        var row = await context.Set<WhatsAppChannel>().SingleOrDefaultAsync(value => value.OrganizationId == null
            && value.Status != WhatsAppNumberStatus.Disconnected, ct);
        return Expect(row, expectedVersion);
    }

    public Task<WhatsAppChannel?> GetActiveAsync(string phoneNumberId, CancellationToken ct)
    {
        context.RequireTransaction();
        return context.Set<WhatsAppChannel>().SingleOrDefaultAsync(value => value.PhoneNumberId == phoneNumberId
            && value.Status != WhatsAppNumberStatus.Disconnected, ct);
    }

    public async Task<IReadOnlyList<WhatsAppChannel>> ListActiveByWabaAsync(string wabaId, CancellationToken ct)
    {
        context.RequireTransaction();
        return await context.Set<WhatsAppChannel>().Where(value => value.WabaId == wabaId && value.Status != WhatsAppNumberStatus.Disconnected)
            .OrderBy(value => value.Id).ToArrayAsync(ct);
    }

    public Task<WhatsAppChannel?> GetAsync(Guid id, CancellationToken ct)
    {
        context.RequireTransaction();
        return context.Set<WhatsAppChannel>().SingleOrDefaultAsync(value => value.Id == id, ct);
    }

    public async Task<IReadOnlyList<WhatsAppChannelOwnerRow>> ListOrganizationChannelsAsync(IReadOnlyCollection<string> phoneNumberIds,
        IReadOnlyCollection<Guid> channelIds, CancellationToken ct)
    {
        if (phoneNumberIds.Count == 0 && channelIds.Count == 0) return [];
        var phones = phoneNumberIds.ToArray();
        var ids = channelIds.ToArray();
        return await context.Set<WhatsAppChannel>().AsNoTracking()
            .Where(channel => channel.OrganizationId != null && (phones.Contains(channel.PhoneNumberId) || ids.Contains(channel.Id)))
            .OrderBy(channel => channel.Id)
            .Select(channel => new WhatsAppChannelOwnerRow(channel.Id, channel.PhoneNumberId, channel.OrganizationId!.Value))
            .ToArrayAsync(ct);
    }

    public async Task<WhatsAppChannelUsage?> GetUsageAsync(Guid channelId, DateOnly month, CancellationToken ct)
    {
        context.RequireTransaction();
        // Un lote puede sumar varias entregas del mismo mes antes de guardar.
        return context.Set<WhatsAppChannelUsage>().Local.SingleOrDefault(value => value.ChannelId == channelId && value.Month == month)
            ?? await context.Set<WhatsAppChannelUsage>().SingleOrDefaultAsync(value => value.ChannelId == channelId && value.Month == month, ct);
    }

    public void Add(WhatsAppChannel channel) { context.RequireTransaction(); context.Set<WhatsAppChannel>().Add(channel); }
    public void Add(WhatsAppChannelUsage usage) { context.RequireTransaction(); context.Set<WhatsAppChannelUsage>().Add(usage); }
    public void MarkUpdated(WhatsAppChannel channel) { context.RequireTransaction(); context.Entry(channel).State = EntityState.Modified; }

    private WhatsAppChannel? Expect(WhatsAppChannel? row, uint? expectedVersion)
    {
        if (row is null || expectedVersion is not { } version) return row;
        if (row.Version != version) throw new ConcurrencyConflictException();
        context.Entry(row).Property(value => value.Version).OriginalValue = version;
        return row;
    }
}
