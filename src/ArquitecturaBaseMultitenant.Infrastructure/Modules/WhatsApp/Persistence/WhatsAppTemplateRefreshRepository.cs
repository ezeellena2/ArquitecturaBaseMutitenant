using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Extensions;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp.Persistence;

internal sealed class WhatsAppTemplateRefreshRepository(ApplicationDbContext context) : IWhatsAppTemplateRefreshRepository
{
    public async Task<IReadOnlyList<string>> TryClaimAsync(IReadOnlyCollection<string> wabaIds, DateTime nowUtc, DateTime staleBeforeUtc,
        CancellationToken ct)
    {
        context.RequireTransaction();
        if (wabaIds.Count == 0) return [];
        var ids = wabaIds.Order(StringComparer.Ordinal).ToArray();
        return await context.Database.SqlQuery<string>($"""
            INSERT INTO identity."WhatsAppTemplateRefreshes" AS refresh ("Id", "WabaId", "RequestedAtUtc")
            SELECT gen_random_uuid(), waba, {nowUtc} FROM unnest({ids}) AS waba
            ON CONFLICT ("WabaId") DO UPDATE SET "RequestedAtUtc" = excluded."RequestedAtUtc"
            WHERE refresh."RequestedAtUtc" <= {staleBeforeUtc}
            RETURNING refresh."WabaId" AS "Value"
            """).ToArrayAsync(ct);
    }
}
