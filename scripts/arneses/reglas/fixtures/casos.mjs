export const persistencia = 'src/ArquitecturaBaseMultitenant.Infrastructure/Persistence/';
export const repo = persistencia + 'Repositories/ClienteRepository.cs';
export const whatsapp = 'src/ArquitecturaBaseMultitenant.Infrastructure/Modules/WhatsApp/Persistence/WhatsAppConversationLinkRepository.cs';
export const borrar = `private async Task AuditAsync()
{
    var entry = AuditEntry.Create(id, kind, actor, AuditAction.Deleted, nameof(WhatsAppConversationLink), link.Id, changes, now);
    await context.Database.ExecuteSqlAsync($"""
        INSERT INTO tenant."AuditEntries" ("Id") VALUES ({entry.Id})
        """, ct);
}`;
