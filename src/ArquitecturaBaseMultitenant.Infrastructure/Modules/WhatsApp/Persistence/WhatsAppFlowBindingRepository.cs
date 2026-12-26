using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Extensions;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp.Persistence;

internal sealed class WhatsAppFlowBindingRepository(
    ApplicationDbContext context,
    ITenantContext tenantContext) : IWhatsAppFlowBindingRepository
{
    public async Task<WhatsAppFlowBinding?> GetForUpdateAsync(Guid bindingId, CancellationToken ct)
    {
        var tenantId = RequireTenant();
        var row = await context.Set<WhatsAppFlowBinding>().FromSqlInterpolated($"""
            SELECT * FROM tenant."WhatsAppFlowBindings"
            WHERE "TenantId" = {tenantId} AND "Id" = {bindingId}
            FOR UPDATE
            """).SingleOrDefaultAsync(ct);
        if (row is not null && context.Entry(row).State == EntityState.Unchanged)
        {
            await context.Entry(row).ReloadAsync(ct);
        }

        return row;
    }

    public async Task<WhatsAppFlowBinding?> GetByVersionAndWabaForUpdateAsync(Guid versionId, string wabaId, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(wabaId);
        var tenantId = RequireTenant();
        var row = await context.Set<WhatsAppFlowBinding>().FromSqlInterpolated($"""
            SELECT * FROM tenant."WhatsAppFlowBindings"
            WHERE "TenantId" = {tenantId} AND "VersionId" = {versionId} AND "WabaId" = {wabaId}
            FOR UPDATE
            """).SingleOrDefaultAsync(ct);
        if (row is not null && context.Entry(row).State == EntityState.Unchanged)
        {
            await context.Entry(row).ReloadAsync(ct);
        }

        return row;
    }

    public async Task<IReadOnlyList<WhatsAppFlowBinding>> ListByPublicationForUpdateAsync(Guid publicationId, CancellationToken ct)
    {
        var tenantId = RequireTenant();
        var rows = await context.Set<WhatsAppFlowBinding>().FromSqlInterpolated($"""
            SELECT * FROM tenant."WhatsAppFlowBindings"
            WHERE "TenantId" = {tenantId} AND "PublicationId" = {publicationId}
            ORDER BY "Id"
            FOR UPDATE
            """).ToListAsync(ct);
        return await ReloadAsync(rows, ct);
    }

    public async Task<IReadOnlyList<WhatsAppFlowBinding>> ListForUpdateAsync(IReadOnlyCollection<Guid> bindingIds, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(bindingIds);
        var tenantId = RequireTenant();
        if (bindingIds.Count == 0) return [];
        var ids = bindingIds.Distinct().ToArray();
        var rows = await context.Set<WhatsAppFlowBinding>().FromSqlInterpolated($"""
            SELECT * FROM tenant."WhatsAppFlowBindings"
            WHERE "TenantId" = {tenantId} AND "Id" = ANY({ids})
            ORDER BY "Id"
            FOR UPDATE SKIP LOCKED
            """).ToListAsync(ct);
        return await ReloadAsync(rows, ct);
    }

    public async Task<IReadOnlyList<WhatsAppFlowBinding>> ListDeprecationDueForUpdateAsync(DateTime nowUtc, IReadOnlyCollection<Guid> skipped,
        int limit, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(skipped);
        var tenantId = RequireTenant();
        if (limit <= 0) return [];
        var seen = skipped.ToArray();
        // Repite las condiciones del índice parcial IX_WhatsAppFlowBindings_DeprecationDue para que lo use en lo publicado; el Flow de una
        // publicación que falló o se descartó después de pedir publicarlo (225) también se depreca, y va por el índice de la organización.
        // Son las mismas de HasDeprecationDueAsync: si no, un vencido que nadie toma se volvería a mirar sin fin.
        var rows = await context.Set<WhatsAppFlowBinding>().FromSqlInterpolated($"""
            SELECT * FROM tenant."WhatsAppFlowBindings"
            WHERE "TenantId" = {tenantId}
              AND (("State" = 'Published' AND "DeprecatedAtUtc" IS NULL)
                OR ("State" = 'Failed' AND "Step" IN ('Publish', 'Verify') AND "MetaFlowId" IS NOT NULL))
              AND "DeprecationState" IN ('Pending', 'Uncertain')
              AND "DeprecationNextCheckAtUtc" <= {nowUtc}
              AND NOT ("Id" = ANY({seen}))
            ORDER BY "DeprecationNextCheckAtUtc", "Id"
            LIMIT {limit}
            FOR UPDATE SKIP LOCKED
            """).ToListAsync(ct);
        return await ReloadAsync(rows, ct);
    }

    public Task<bool> HasDeprecationDueAsync(DateTime nowUtc, IReadOnlyCollection<Guid> skipped, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(skipped);
        var tenantId = RequireTenant();
        var seen = skipped.ToArray();
        return context.Set<WhatsAppFlowBinding>().AsNoTracking().AnyAsync(row => row.TenantId == tenantId
            && ((row.State == WhatsAppFlowBindingState.Published && row.DeprecatedAtUtc == null)
                || (row.State == WhatsAppFlowBindingState.Failed && row.MetaFlowId != null
                    && (row.Step == WhatsAppFlowPublicationStep.Publish || row.Step == WhatsAppFlowPublicationStep.Verify)))
            && (row.DeprecationState == WhatsAppFlowDeprecationState.Pending || row.DeprecationState == WhatsAppFlowDeprecationState.Uncertain)
            && row.DeprecationNextCheckAtUtc <= nowUtc
            && !seen.Contains(row.Id), ct);
    }

    public async Task<IReadOnlyDictionary<Guid, DateTime>> LockWaitingForReplyAsync(Guid channelId, string waId, DateTime occurredAtUtc, DateTime dueUtc, CancellationToken ct)
    {
        var tenantId = RequireTenant();
        // Sin mirar el estado del vínculo ni el del envío: el primero puede estar marcándose en otra transacción que todavía no confirmó, y
        // el segundo ya lo cambió esta. Con el bloqueo, PostgreSQL devuelve lo confirmado.
        var answered = await context.Set<WhatsAppFlowBinding>().FromSqlInterpolated($"""
            SELECT b.* FROM tenant."WhatsAppFlowBindings" b
            WHERE b."TenantId" = {tenantId} AND b."Id" IN (
                SELECT s."BindingId" FROM tenant."WhatsAppFlowSessions" s
                JOIN tenant."WhatsAppChats" c ON c."TenantId" = s."TenantId" AND c."Id" = s."ConversationId"
                WHERE s."TenantId" = {tenantId} AND c."ChannelId" = {channelId} AND c."WaId" = {waId} AND s."ExpiresAtUtc" >= {occurredAtUtc})
            ORDER BY b."Id"
            FOR SHARE OF b
            """).AsNoTracking().Select(binding => new { binding.Id, binding.DeprecationState, binding.DeprecationNextCheckAtUtc }).ToListAsync(ct);
        var waiting = answered.Where(binding => binding.DeprecationState is WhatsAppFlowDeprecationState.Pending or WhatsAppFlowDeprecationState.Uncertain
            && binding.DeprecationNextCheckAtUtc <= dueUtc).ToDictionary(binding => binding.Id, binding => binding.DeprecationNextCheckAtUtc!.Value);
        // Quienes cierran las últimas respuestas de una versión pasan de a uno: el que sigue ve lo que cerró el anterior.
        if (waiting.Count > 0)
            await context.AcquireAdvisoryLocksAsync([.. waiting.Keys.Select(id => AdvisoryLockKeys.For(tenantId, "whatsapp-flow-retirement", id))], ct);
        return waiting;
    }

    public void Add(WhatsAppFlowBinding binding)
    {
        ArgumentNullException.ThrowIfNull(binding);
        _ = RequireTenant();
        context.Set<WhatsAppFlowBinding>().Add(binding);
    }

    private async Task<IReadOnlyList<WhatsAppFlowBinding>> ReloadAsync(List<WhatsAppFlowBinding> rows, CancellationToken ct)
    {
        foreach (var row in rows)
        {
            if (context.Entry(row).State == EntityState.Unchanged)
            {
                await context.Entry(row).ReloadAsync(ct);
            }
        }

        return rows;
    }

    private Guid RequireTenant()
    {
        context.RequireTransaction();
        return tenantContext.RequiredTenantId;
    }
}
