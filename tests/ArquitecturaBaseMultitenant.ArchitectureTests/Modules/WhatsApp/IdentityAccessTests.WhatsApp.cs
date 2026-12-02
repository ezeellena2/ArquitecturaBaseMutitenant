namespace ArquitecturaBaseMultitenant.ArchitectureTests;

public sealed partial class IdentityAccessTests
{
    static partial void ContributeWhatsAppGlobalAccessReaders(List<string> readers)
    {
        // E11: el vínculo de una conversación con una cuenta necesita el espacio personal de esa cuenta (D2).
        readers.Add("ArquitecturaBaseMultitenant.Application/Modules/WhatsApp/Services/WhatsAppConversationLinkWriter.cs");
        // KAN-82: después de suspender una cuenta, las organizaciones donde es miembro activo, para soltar sus chats tomados.
        readers.Add("ArquitecturaBaseMultitenant.Infrastructure/Modules/WhatsApp/WhatsAppAccountSuspensionObserver.cs");
    }
}
