namespace ArquitecturaBaseMultitenant.ArchitectureTests;

/// <summary>Los pedidos conservan la autoría histórica y la participación se retira al salir de la organización.</summary>
public sealed partial class MembershipPeriodContractTests
{
    static partial void AddHelpdeskConsumers(Dictionary<string, string> consumers)
    {
        const string participant = "ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Services.HelpdeskMembershipEndParticipant";
        consumers.Add("tenant.HelpdeskRequests", participant);
        consumers.Add("tenant.HelpdeskMessages", participant);
        consumers.Add("tenant.HelpdeskParticipants", participant);
        consumers.Add("tenant.HelpdeskVideoGrants", participant);
        consumers.Add("tenant.HelpdeskNoticeDeliveries", participant);
        consumers.Add("tenant.HelpdeskNoticePreferences", participant);
    }
}
