using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp.Persistence;

/// <summary>El descubrimiento del rescate de los turnos de WhatsApp, por las funciones de la migración WhatsAppTurns.</summary>
internal sealed class WhatsAppTurnReader(ApplicationDbContext context) : IWhatsAppTurnReader
{
    public async Task<IReadOnlyList<Guid>> ListOrganizationsWithDueItemsAsync(WhatsAppTurnItemKind kind, DateTime dueBeforeUtc,
        CancellationToken ct) => kind switch
        {
            WhatsAppTurnItemKind.AssistantBurst => await context.Database.SqlQuery<Guid>($"""
                SELECT id AS "Value" FROM tenant.list_whatsapp_organizations_with_due_assistant_bursts({dueBeforeUtc}) AS id
                """).ToArrayAsync(ct),
            WhatsAppTurnItemKind.Transcription => await context.Database.SqlQuery<Guid>($"""
                SELECT id AS "Value" FROM tenant.list_whatsapp_organizations_with_due_transcriptions({dueBeforeUtc}) AS id
                """).ToArrayAsync(ct),
            _ => await context.Database.SqlQuery<Guid>($"""
                SELECT id AS "Value" FROM tenant.list_whatsapp_organizations_with_due_notice_copies({dueBeforeUtc}) AS id
                """).ToArrayAsync(ct),
        };
}
