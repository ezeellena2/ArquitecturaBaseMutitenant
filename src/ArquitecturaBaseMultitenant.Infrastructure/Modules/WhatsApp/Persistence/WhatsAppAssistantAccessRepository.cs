using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Extensions;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp.Persistence;

/// <summary>Revoca en los dos lugares posibles, sin borrar la conversación ni las copias personales.</summary>
internal sealed class WhatsAppAssistantAccessRepository(ApplicationDbContext db, ITenantContext tenant) : IWhatsAppAssistantAccessRepository
{
    public async Task RevokeAsync(Guid userId, Guid periodId, CancellationToken ct)
    {
        db.RequireTransaction();
        var organization = tenant.RequiredTenantId;
        var grants = db.Set<WhatsAppMemberAssistantAccess>();
        var previous = await grants.FromSqlInterpolated($"""
            SELECT * FROM tenant."WhatsAppMemberAssistantAccesses"
            WHERE "TenantId" = {organization} AND "UserId" = {userId} AND "PeriodId" = {periodId}
            ORDER BY "Id" FOR UPDATE
            """).ToArrayAsync(ct);
        grants.RemoveRange(previous);

        var permissions = await db.Set<WhatsAppConversationLink>().FromSqlInterpolated($"""
            SELECT * FROM engagement."WhatsAppConversationLinks"
            WHERE "BusinessTenantId" = {organization} AND "AccountId" = {userId} AND "AssistantAllowedAtUtc" IS NOT NULL
            ORDER BY "Id" FOR UPDATE
            """).ToArrayAsync(ct);
        foreach (var link in permissions) link.RevokeAssistant();
    }
}
