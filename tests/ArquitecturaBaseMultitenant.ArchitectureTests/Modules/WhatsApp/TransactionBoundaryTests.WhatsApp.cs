namespace ArquitecturaBaseMultitenant.ArchitectureTests;

public sealed partial class TransactionBoundaryTests
{
    // E20: la baja vacía únicamente el contenido geográfico del chat del miembro, sin sacar el mensaje ni su actividad.
    static partial void ContributeWhatsAppBulkWrites(HashSet<(string Owner, string Method)> operations)
    {
        operations.Add(("ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp.Persistence.WhatsAppChatRepository", "ExecuteUpdateAsync"));
        // E21: solo se borran copias derivadas del vínculo bloqueado y del espacio personal activo.
        operations.Add(("ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp.Persistence.WhatsAppConversationLinkRepository", "ExecuteDeleteAsync"));
    }
}
