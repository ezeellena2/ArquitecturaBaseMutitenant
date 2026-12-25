using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Legal;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Models.Legal;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Services.Files;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

/// <summary>
/// Participante de baja de cuenta en Formularios (E14, §6.9, B11 y decisión 23): dentro del alcance y la UoW del llamador, limpia
/// <c>RespondentUserId</c> y retira las coordenadas atribuidas a la cuenta, también si respondió como cliente. Conserva las
/// respuestas, retira barreras vigentes y borra sus ajustes del tablero (E15, B9). Los ítems conservan la opción sellada de un catálogo de miembros
/// y limpian la etiqueta del miembro cuya cuenta se da de baja. Retira también PDF y entregas que copiaron la ubicación.
/// </summary>
internal sealed class FormsAccountDeletionParticipant(
    IFormsAccountDeletionCleanupRepository cleanup,
    IFormRecordDocumentRepository documents,
    IFormMissingTopicRepository topics,
    StoredFileWriter files,
    IOutbox outbox,
    ITenantContext tenant) : IAccountDeletionParticipant
{
    public Task<IReadOnlyList<Error>> CheckAsync(AccountDeletionContext context, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<Error>>([]);

    public Task OnRequestedAsync(AccountDeletionContext context, CancellationToken ct) => Task.CompletedTask;

    public Task OnCancelledAsync(AccountDeletionContext context, CancellationToken ct) => Task.CompletedTask;

    public async Task ExecuteAsync(AccountDeletionContext context, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(context);
        cleanup.RequireTransaction();

        if (context.TenantId is { } tenantId)
        {
            if (tenant.RequiredTenantId != tenantId)
            {
                throw new InvalidOperationException("Forms deletion requires the caller's tenant scope.");
            }

            if (context.TenantKind == TenantKind.Business)
            {
                foreach (var record in await cleanup.ListRecordsInvolvingUserForUpdateAsync(context.UserId, ct))
                {
                    if (record.RespondentUserId == context.UserId) record.ForgetRespondent();
                    if (record.LocationAccountId == context.UserId) record.SetLocationAccount(null);
                }

                await cleanup.RemoveUserLocationsAsync(context.UserId, ct);
                await PurgeWorkflowAsync(context.UserId, ct);
                await cleanup.ClearRowMemberLabelsAsync(context.UserId, ct);
                await cleanup.ClearAuthoringRequesterAsync(context.UserId, ct);
                await topics.ClearReviewerAsync(context.UserId, ct);

                var leases = await cleanup.ListWorkLeasesAsync(context.UserId, ct);
                if (leases.Count > 0)
                {
                    cleanup.RemoveWorkLeases(leases);
                }

                var dashboardSettings = await cleanup.ListDashboardSettingsAsync(context.UserId, ct);
                if (dashboardSettings.Count > 0)
                {
                    cleanup.RemoveDashboardSettings(dashboardSettings);
                }
            }
        }
        else if (tenant.TenantId is not null)
        {
            throw new InvalidOperationException("Global forms deletion requires the caller's global scope.");
        }
    }

    // Quien respondió como cliente dejó su ubicación en la respuesta, y los avisos y los PDF la copian de ahí. Todo lo demás que se
    // limpia acá (respuestas propias, avisos recibidos, temas, barreras, tableros, propuestas) lo deja un miembro.
    public Task<IReadOnlyList<Guid>> ListOrganizationsAsync(Guid userId, CancellationToken ct) =>
        cleanup.ListOrganizationIdsWithLocationsAsync(userId, ct);

    private async Task PurgeWorkflowAsync(Guid userId, CancellationToken ct)
    {
        var recipients = await cleanup.ListWorkflowRecipientsForDeletionAsync(userId, ct);
        var messages = recipients.Where(row => row.UserId == userId || row.LocationAccountId == userId)
            .Select(row => row.OutboxMessageId).OfType<Guid>().Distinct().ToArray();
        foreach (var row in recipients)
        {
            if (row.UserId == userId) row.ForgetAccount();
            if (row.LocationAccountId == userId) row.ForgetLocation();
        }
        if (messages.Length > 0) await outbox.WithdrawAsync(messages, ct);

        var linked = await documents.ListByLocationAccountAsync(userId, ct);
        foreach (var document in linked) documents.Remove(document);
        if (linked.Count > 0) await files.ReleaseAsync([.. linked.Select(document => document.FileId)], ct);
    }
}
