using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Extensions;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp.Persistence;

internal sealed class WhatsAppTeamNoticeRepository(ApplicationDbContext context, ITenantContext tenant) : IWhatsAppTeamNoticeRepository
{
    private const string PlatformLock = "module:whatsapp:platform-team-notices";

    public Task LockAsync(bool platform, CancellationToken ct) => context.AcquireAdvisoryLocksAsync([Key(platform)], ct);

    public Task LockChatAsync(bool platform, Guid chatId, CancellationToken ct)
    {
        context.RequireTransaction();
        if (platform)
            return context.Database.ExecuteSqlAsync(
                $"""SELECT 1 FROM platform."PlatformWhatsAppChats" WHERE "Id" = {chatId} FOR NO KEY UPDATE""", ct);
        var tenantId = tenant.RequiredTenantId;
        return context.Database.ExecuteSqlAsync(
            $"""SELECT 1 FROM tenant."WhatsAppChats" WHERE "TenantId" = {tenantId} AND "Id" = {chatId} FOR NO KEY UPDATE""", ct);
    }

    public Task LockSharedAsync(bool platform, CancellationToken ct) => context.AcquireSharedAdvisoryLockAsync(Key(platform), ct);

    public async Task<WhatsAppTeamNoticeBase?> GetForUpdateAsync(bool platform, Guid teamId, CancellationToken ct)
    {
        context.RequireTransaction();
        // Una sola fila: el índice único es por equipo.
        if (platform)
            return (await context.Set<PlatformWhatsAppTeamNotice>().FromSqlInterpolated($"""
                SELECT * FROM platform."PlatformWhatsAppTeamNotices" WHERE "TeamId" = {teamId} FOR UPDATE
                """).ToArrayAsync(ct)).SingleOrDefault();
        var tenantId = tenant.RequiredTenantId;
        return (await context.Set<WhatsAppTeamNotice>().FromSqlInterpolated($"""
            SELECT * FROM tenant."WhatsAppTeamNotices" WHERE "TenantId" = {tenantId} AND "TeamId" = {teamId} FOR UPDATE
            """).ToArrayAsync(ct)).SingleOrDefault();
    }

    public async Task<IReadOnlyList<WhatsAppTeamNoticeBase>> ListAsync(bool platform, CancellationToken ct)
    {
        context.RequireTransaction();
        if (platform) return await context.Set<PlatformWhatsAppTeamNotice>().OrderBy(value => value.Id).ToArrayAsync(ct);
        var tenantId = tenant.RequiredTenantId;
        return await context.Set<WhatsAppTeamNotice>().Where(value => value.TenantId == tenantId).OrderBy(value => value.Id).ToArrayAsync(ct);
    }

    public void Add(WhatsAppTeamNoticeBase notice) { context.RequireTransaction(); context.Add(notice); }
    public void Remove(WhatsAppTeamNoticeBase notice) { context.RequireTransaction(); context.Remove(notice); }

    private string Key(bool platform) =>
        platform ? PlatformLock : AdvisoryLockKeys.For(tenant.RequiredTenantId, "whatsapp-team-notices", "all");
}
