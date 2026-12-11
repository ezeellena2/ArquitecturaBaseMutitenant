using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Legal;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Models.Legal;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

/// <summary>
/// Participante de baja de cuenta en Formularios (E14, §6.9, B11 y decisión 23): dentro del alcance y la UoW del llamador, limpia
/// <c>RespondentUserId</c> de las respuestas conservando <c>FormRecords</c> y <c>FormRecordValues</c>, retira barreras vigentes de la cuenta
/// y borra sus ajustes del tablero (E15, B9). Los ítems conservan la opción sellada de un catálogo de miembros
/// y limpian la etiqueta del miembro cuya cuenta se da de baja.
/// </summary>
internal sealed class FormsAccountDeletionParticipant(
    IFormsAccountDeletionCleanupRepository cleanup,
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
                foreach (var record in await cleanup.ListRespondentRecordsForUpdateAsync(context.UserId, ct))
                {
                    record.ForgetRespondent();
                }

                await cleanup.RemoveRespondentLocationsAsync(context.UserId, ct);
                await cleanup.ClearRowMemberLabelsAsync(context.UserId, ct);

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
}
