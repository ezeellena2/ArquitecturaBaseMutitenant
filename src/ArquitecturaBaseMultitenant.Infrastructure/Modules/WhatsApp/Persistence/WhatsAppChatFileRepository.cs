using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Models.Messaging;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Extensions;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp.Persistence;

internal sealed class WhatsAppChatFileRepository(ApplicationDbContext context, ITenantContext tenant) : IWhatsAppChatFileRepository
{
    public void Add(WhatsAppChatFileBase file)
    {
        context.RequireTransaction();
        switch (file)
        {
            case PlatformWhatsAppChatFile platform when tenant.TenantId is null:
                context.Set<PlatformWhatsAppChatFile>().Add(platform);
                break;
            case WhatsAppChatFile organization when tenant.TenantId is not null && tenant.TenantKind != TenantKind.Personal:
                context.Set<WhatsAppChatFile>().Add(organization);
                break;
            default:
                throw new InvalidOperationException("The active scope does not own this chat file.");
        }
    }

    public Task<WhatsAppChatMediaSource?> FindMediaAsync(Guid linkId, CancellationToken ct)
    {
        if (tenant.TenantKind == TenantKind.Personal) return Task.FromResult<WhatsAppChatMediaSource?>(null);
        return tenant.TenantId is { } tenantId
            ? (from file in context.Set<WhatsAppChatFile>().AsNoTracking()
               join chat in context.Set<WhatsAppChat>().AsNoTracking()
                   on new { file.TenantId, Id = file.ChatId } equals new { chat.TenantId, chat.Id }
               where file.TenantId == tenantId && file.Id == linkId && file.MetaMediaId != null && file.MediaType != null
               select new WhatsAppChatMediaSource(chat.ChannelId, file.MetaMediaId!, file.MediaType!, file.Sha256, file.DeclaredFileName))
                .SingleOrDefaultAsync(ct)
            : (from file in context.Set<PlatformWhatsAppChatFile>().AsNoTracking()
               join chat in context.Set<PlatformWhatsAppChat>().AsNoTracking() on file.ChatId equals chat.Id
               where file.Id == linkId && file.MetaMediaId != null && file.MediaType != null
               select new WhatsAppChatMediaSource(chat.ChannelId, file.MetaMediaId!, file.MediaType!, file.Sha256, file.DeclaredFileName))
                .SingleOrDefaultAsync(ct);
    }

    public async Task<WhatsAppChatFileBase?> FindForUpdateAsync(Guid linkId, CancellationToken ct)
    {
        context.RequireTransaction();
        if (tenant.TenantKind == TenantKind.Personal) return null;
        ForgetLoaded(entry => entry.Id == linkId);
        if (tenant.TenantId is { } tenantId)
            return (await context.Set<WhatsAppChatFile>().FromSqlInterpolated($"""
                SELECT * FROM tenant."WhatsAppChatFiles" WHERE "TenantId" = {tenantId} AND "Id" = {linkId} FOR UPDATE
                """).ToArrayAsync(ct)).SingleOrDefault();
        return (await context.Set<PlatformWhatsAppChatFile>().FromSqlInterpolated($"""
            SELECT * FROM platform."PlatformWhatsAppChatFiles" WHERE "Id" = {linkId} FOR UPDATE
            """).ToArrayAsync(ct)).SingleOrDefault();
    }

    public async Task<OrganizationTurnItem?> ClaimNextDueAsync(DateTime nowUtc, DateTime claimedUntilUtc, CancellationToken ct)
    {
        context.RequireTransaction();
        if (tenant.TenantKind == TenantKind.Personal) return null;
        ForgetLoaded(_ => true);
        // Todo pendiente nuevo tiene próxima vez: la escribe esta versión y, para los que escribe la anterior, la base la pone
        // por defecto al llegar (migración WhatsAppChatFileTurns, 0060). Solo los que ya estaban antes de la migración la
        // tienen nula: vencen ya y van primero, porque son los más viejos. Van en una consulta aparte para que las dos usen el
        // orden del índice parcial DueDownloads (un NULLS FIRST no lo usaría).
        WhatsAppChatFileBase? link = tenant.TenantId is { } tenantId
            ? (await context.Set<WhatsAppChatFile>().FromSqlInterpolated($"""
                SELECT * FROM tenant."WhatsAppChatFiles"
                WHERE "TenantId" = {tenantId} AND "State" IN ('Pending', 'Retrying') AND "NextAttemptAtUtc" IS NULL
                ORDER BY "Id" LIMIT 1 FOR UPDATE SKIP LOCKED
                """).ToArrayAsync(ct)).SingleOrDefault()
              ?? (await context.Set<WhatsAppChatFile>().FromSqlInterpolated($"""
                SELECT * FROM tenant."WhatsAppChatFiles"
                WHERE "TenantId" = {tenantId} AND "State" IN ('Pending', 'Retrying') AND "NextAttemptAtUtc" <= {nowUtc}
                ORDER BY "NextAttemptAtUtc", "Id" LIMIT 1 FOR UPDATE SKIP LOCKED
                """).ToArrayAsync(ct)).SingleOrDefault()
            : (await context.Set<PlatformWhatsAppChatFile>().FromSqlInterpolated($"""
                SELECT * FROM platform."PlatformWhatsAppChatFiles"
                WHERE "State" IN ('Pending', 'Retrying') AND "NextAttemptAtUtc" IS NULL
                ORDER BY "Id" LIMIT 1 FOR UPDATE SKIP LOCKED
                """).ToArrayAsync(ct)).SingleOrDefault()
              ?? (await context.Set<PlatformWhatsAppChatFile>().FromSqlInterpolated($"""
                SELECT * FROM platform."PlatformWhatsAppChatFiles"
                WHERE "State" IN ('Pending', 'Retrying') AND "NextAttemptAtUtc" <= {nowUtc}
                ORDER BY "NextAttemptAtUtc", "Id" LIMIT 1 FOR UPDATE SKIP LOCKED
                """).ToArrayAsync(ct)).SingleOrDefault();
        if (link is null) return null;
        link.Claim(claimedUntilUtc);
        return new OrganizationTurnItem(link.Id, link.Attempts);
    }

    public async Task<DateTime?> FindNextDueAtUtcAsync(CancellationToken ct)
    {
        if (tenant.TenantKind == TenantKind.Personal) return null;
        return tenant.TenantId is { } tenantId
            ? await context.Database.SqlQuery<DateTime?>($"""
                SELECT LEAST(
                    (SELECT MIN("NextAttemptAtUtc") FROM tenant."WhatsAppChatFiles"
                     WHERE "TenantId" = {tenantId} AND "State" IN ('Pending', 'Retrying')),
                    (SELECT MIN("CreatedAtUtc") FROM tenant."WhatsAppChatFiles"
                     WHERE "TenantId" = {tenantId} AND "State" IN ('Pending', 'Retrying') AND "NextAttemptAtUtc" IS NULL)) AS "Value"
                """).SingleAsync(ct)
            : await context.Database.SqlQuery<DateTime?>($"""
                SELECT LEAST(
                    (SELECT MIN("NextAttemptAtUtc") FROM platform."PlatformWhatsAppChatFiles" WHERE "State" IN ('Pending', 'Retrying')),
                    (SELECT MIN("CreatedAtUtc") FROM platform."PlatformWhatsAppChatFiles"
                     WHERE "State" IN ('Pending', 'Retrying') AND "NextAttemptAtUtc" IS NULL)) AS "Value"
                """).SingleAsync(ct);
    }

    public void PersistClearedFileName(WhatsAppChatFileBase file)
    {
        context.RequireTransaction();
        // Un cifrado que el anillo ya no abre se materializa como null, pero también debe vaciarse en la base.
        context.Entry(file).Property(value => value.DeclaredFileName).IsModified = true;
    }

    public async Task<(int Count, IReadOnlyList<Guid> FileIds)> RemoveExpiredAsync(DateTime beforeUtc, int limit,
        CancellationToken ct)
    {
        context.RequireTransaction();
        if (tenant.TenantKind == TenantKind.Personal) return (0, []);
        ForgetLoaded(link => link.CreatedAtUtc <= beforeUtc);
        if (tenant.TenantId is { } tenantId)
        {
            var rows = await context.Set<WhatsAppChatFile>().FromSqlInterpolated($"""
                SELECT * FROM tenant."WhatsAppChatFiles" WHERE "TenantId" = {tenantId} AND "CreatedAtUtc" <= {beforeUtc}
                    AND "State" NOT IN ('Pending', 'Retrying') AND "NextAttemptAtUtc" IS NULL
                ORDER BY "CreatedAtUtc", "MessageId" LIMIT {limit} FOR UPDATE SKIP LOCKED
                """).ToArrayAsync(ct);
            context.RemoveRange(rows);
            return (rows.Length, FileIds(rows));
        }

        var platformRows = await context.Set<PlatformWhatsAppChatFile>().FromSqlInterpolated($"""
            SELECT * FROM platform."PlatformWhatsAppChatFiles" WHERE "CreatedAtUtc" <= {beforeUtc}
                AND "State" NOT IN ('Pending', 'Retrying') AND "NextAttemptAtUtc" IS NULL
            ORDER BY "CreatedAtUtc", "MessageId" LIMIT {limit} FOR UPDATE SKIP LOCKED
            """).ToArrayAsync(ct);
        context.RemoveRange(platformRows);
        return (platformRows.Length, FileIds(platformRows));
    }

    /// <summary>
    /// El turno reclama y confirma en unidades de trabajo seguidas del mismo alcance, y la fila reclamada queda cargada (sin
    /// cambios desde su commit). Se suelta antes de bloquearla de nuevo: si no, EF devolvería la copia de entonces en vez de lo
    /// que la base tiene bajo el bloqueo.
    /// </summary>
    private void ForgetLoaded(Func<WhatsAppChatFileBase, bool> which)
    {
        foreach (var loaded in context.ChangeTracker.Entries<WhatsAppChatFileBase>()
            .Where(entry => entry.State == EntityState.Unchanged && which(entry.Entity)).ToArray())
            loaded.State = EntityState.Detached;
    }

    private static Guid[] FileIds(IEnumerable<WhatsAppChatFileBase> files) => [.. files.Select(file => file.FileId).OfType<Guid>()];
}
