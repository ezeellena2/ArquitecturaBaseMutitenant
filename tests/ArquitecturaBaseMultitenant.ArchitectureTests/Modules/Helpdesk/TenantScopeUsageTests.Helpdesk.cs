namespace ArquitecturaBaseMultitenant.ArchitectureTests;

/// <summary>Entradas a organizaciones por sincronización, retención y avisos de Soporte.</summary>
public sealed partial class TenantScopeUsageTests
{
    // B6. Solo después de verificar la firma y localizar el vínculo en la bandeja central.
    static partial void ContributeHelpdeskScopeCallers(HashSet<string> declared)
    {
        declared.Add("ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Services.HelpdeskWebhookService");
        // B7. Solo organizaciones descubiertas por la función de vencimientos, también si están suspendidas.
        declared.Add("ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Services.HelpdeskRetentionService");
    }

    // B18/B19. La reserva del envío o el aviso enviado al titular determinan la organización de tipo Business.
    // La entrega y el enlace comprueban participación y teléfono en un contexto aislado.
    // HelpdeskNoticeSettingsHttpTests.A_resolved_episode_reaches_each_eligible_participant_once_and_only_the_recipient_can_follow_the_link.
    private const string HelpdeskNoticeSender = "ArquitecturaBaseMultitenant.Infrastructure.Modules.Helpdesk.HelpdeskNoticeSender";

    static partial void ContributeHelpdeskClassifiedTenantScopeCallers(HashSet<string> declared)
    {
        declared.Add(HelpdeskNoticeSender);
        // B23. Borrador confirmado y sellado, método vigente y organización de Empresa releída antes del ingreso.
        // HelpdeskRequestServiceTests.Chat_order_rejects_a_mismatched_author_or_photo_without_creating.
        declared.Add("ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Services.HelpdeskChatSource");
    }

    static partial void ContributeHelpdeskTenantJobRunnerCallers(HashSet<string> declared)
    {
        declared.Add("ArquitecturaBaseMultitenant.Infrastructure.Modules.Helpdesk.HelpdeskSafetyNetParticipant");
        declared.Add(HelpdeskNoticeSender);
    }
}
