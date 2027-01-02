namespace ArquitecturaBaseMultitenant.ArchitectureTests;

public sealed partial class IdentityAccessTests
{
    static partial void ContributeWhatsAppGlobalAccessReaders(List<string> readers)
    {
        // E11: el vínculo de una conversación con una cuenta necesita el espacio personal de esa cuenta (D2).
        readers.Add("ArquitecturaBaseMultitenant.Application/Modules/WhatsApp/Services/WhatsAppConversationLinkWriter.cs");
        // E21: «Mi cuenta» usa únicamente las membresías de su cuenta para la lista de chats.
        readers.Add("ArquitecturaBaseMultitenant.Application/Modules/WhatsApp/Services/PersonalWhatsAppMembershipResolver.cs");
        // Trabajo 11. Una cuenta recuperada despierta solo sus organizaciones activas, por páginas y sin abrir sus datos.
        readers.Add("ArquitecturaBaseMultitenant.Application/Modules/WhatsApp/Services/WhatsAppWaitingNoticeTriggerService.cs");
        // E2: quien tiene espacio Personal permite el Asistente en su vínculo. Solo mira si la cuenta de la sesión tiene uno activo.
        readers.Add("ArquitecturaBaseMultitenant.Infrastructure/Modules/WhatsApp/Persistence/WhatsAppAssistantConsentReader.cs");
        readers.Add("ArquitecturaBaseMultitenant.Infrastructure/Modules/WhatsApp/Persistence/WhatsAppAssistantConsentRepository.cs");
        // KAN-82: después de suspender una cuenta, las organizaciones donde es miembro activo, para soltar sus chats tomados.
        readers.Add("ArquitecturaBaseMultitenant.Infrastructure/Modules/WhatsApp/WhatsAppAccountSuspensionObserver.cs");
    }
}
