namespace ArquitecturaBaseMultitenant.ArchitectureTests;

/// <summary>Solo el vínculo y la copia personal acreditan a quién pertenece el chat.</summary>
public sealed partial class StorageLocationTests
{
    static partial void AddMessagingExportTables(Dictionary<string, string> sources, Dictionary<string, string> excluded)
    {
        sources.Add("engagement.WhatsAppConversationLinks", "WhatsAppDataExportSource");
        sources.Add("engagement.WhatsAppLinkedMessages", "WhatsAppDataExportSource");
        excluded.Add("identity.WhatsAppContacts", "Índice del canal. Los teléfonos de ingreso salen de LoginMethods.");
    }
}
