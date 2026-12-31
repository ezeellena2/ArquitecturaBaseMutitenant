namespace ArquitecturaBaseMultitenant.ArchitectureTests;

/// <summary>Terminar el período corta todas las autorizaciones de esa persona en la organización.</summary>
public sealed partial class MembershipPeriodContractTests
{
    static partial void AddWhatsAppConsumers(Dictionary<string, string> consumers) =>
        consumers.Add("tenant.WhatsAppMemberAssistantAccesses",
            "ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services.WhatsAppMembershipEndParticipant");
}
