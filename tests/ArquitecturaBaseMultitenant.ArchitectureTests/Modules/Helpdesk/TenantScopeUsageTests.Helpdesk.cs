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
        // B23. El teléfono verificado limita los destinos. El ámbito aislado comprueba el período actual.
        // HelpdeskChatDeliveryTests.Two_replicas_recover_one_private_order_without_exposing_the_description_or_the_photo.
        declared.Add("ArquitecturaBaseMultitenant.Infrastructure.Modules.Helpdesk.HelpdeskChatScope");
        declared.Add(HelpdeskNoticeSender);
        // B21. Una captura por ámbito del servidor. El consumidor relee la vigencia antes de confirmar.
        // HelpdeskFailurePumpTests.A_repeat_reopens_only_its_own_resolution_once_through_fresh_scopes.
        declared.Add("ArquitecturaBaseMultitenant.Infrastructure.Modules.Helpdesk.HelpdeskFailurePump");
        // B21. Solo claves centrales ya guardadas, en un contexto nuevo por destino. Sin alta global por una organización.
        // HelpdeskIncidentAutomationTests.Post_commit_uses_the_correct_scope_and_never_creates_a_platform_ticket_for_an_organization.
        declared.Add("ArquitecturaBaseMultitenant.Infrastructure.Modules.Helpdesk.HelpdeskIncidentAutomationRunner");
        // B26. Cada reserva guarda su organización de origen. Solo se acredita el costo en la cuenta de Plataforma.
        // HelpdeskInstalledClassificationTests.The_installed_app_classifies_only_after_platform_connects_and_funds_it.
        declared.Add("ArquitecturaBaseMultitenant.Infrastructure.Modules.Helpdesk.HelpdeskClassificationSettlementRunner");
    }
}
