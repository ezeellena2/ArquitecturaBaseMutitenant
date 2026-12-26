using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Models.Messaging;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Infrastructure.BackgroundJobs;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Forms;

/// <summary>
/// El rescate de los turnos de acciones de Formularios (ADR 0080 §4, KAN-700). Un turno se pierde si llega a la cola de muertos,
/// si su copia se cae, si la transacción que lo encolaba no se confirmó (su marca vence sola) o si la versión anterior consumió
/// el sobre nuevo (ADR 0060). Descubre en dos consultas <c>SECURITY DEFINER</c> las organizaciones con una acción lista por su
/// estado desde hace más de <see cref="MinimumReadyAge"/> (también las que no esperan turno: las de antes de la migración y las
/// que la versión anterior despertó solo con su sobre) y las que tienen una acción vencida hace más de ese plazo (una consulta
/// en duda incluida), entra con <see cref="TenantJobRunner"/> solo a esas y les despierta lo dormido y encola un turno, solo si
/// no tienen uno vigente: con la cola atrasada, la organización que ya tiene su turno en espera no suma otro. Una falla no frena a las
/// demás, y al final se propaga: si fue la base, hay que repetir la vuelta.
/// </summary>
internal sealed partial class FormActionSafetyNetParticipant(
    IServiceScopeFactory scopes,
    IEnumerable<IFormActionEffect> effects,
    TenantJobRunner tenants,
    TimeProvider clock,
    ILogger<FormActionSafetyNetParticipant> logger) : IBackgroundSafetyNetParticipant
{
    private const int BatchSize = 100;
    internal static readonly TimeSpan MinimumReadyAge = TimeSpan.FromMinutes(1);

    public async Task RunAsync(DateTime? startedAtUtc, CancellationToken cancellationToken)
    {
        var kinds = effects.Select(effect => effect.Kind).ToArray();
        if (kinds.Length == 0) return;
        var nowUtc = clock.GetUtcNow().UtcDateTime;
        var cutoffUtc = startedAtUtc ?? nowUtc - MinimumReadyAge;
        var organizationIds = new List<Guid>();
        await StartupRecovery.RunAsync(scopes, BatchSize, ReadAsync, (_, page, _) =>
        {
            organizationIds.AddRange(page);
            return Task.FromResult(Result.Success());
        }, cancellationToken);
        // Cada carril ya deja su falla en el registro, con su organización.
        if (!await CleanupDrain.RunAllAsync(clock, [.. organizationIds.Select(id => tenants.Lane(id, ResumeAsync, rethrow: true))], _ => { },
                cancellationToken))
            CleanupDrain.LogUnfinished(logger, nameof(FormActionSafetyNetParticipant));

        async Task<IReadOnlyList<RecoveryPosition>> ReadAsync(IServiceProvider services, RecoveryPosition? position, CancellationToken ct)
        {
            var executions = services.GetRequiredService<IFormActionRepository>();
            var after = position?.Id ?? Guid.Empty;
            var ready = await executions.ListOrganizationsWithReadyActionsAsync(cutoffUtc, nowUtc, kinds, after, BatchSize, ct);
            var due = await executions.ListOrganizationsWithDueActionsAsync(cutoffUtc, nowUtc, after, BatchSize, ct);
            // El corte es fijo para ambas consultas. Solo avanza el ID de organización.
            return ready.Union(due).Order().Take(BatchSize)
                .Select(id => new RecoveryPosition(id, cutoffUtc, WaitingForCapacity: false)).ToArray();
        }

        async Task<bool> ResumeAsync(IServiceProvider services, CancellationToken ct)
        {
            var tenantId = services.GetRequiredService<ITenantContext>().RequiredTenantId;
            // La misma continuación de la reactivación, pero sin volver a encolar las publicaciones.
            var page = new ResumeFormActivation(tenantId, cutoffUtc, null, Guid.Empty, Guid.Empty);
            var result = await services.GetRequiredService<IQueuedMessageConsumer<ResumeFormActivation>>().ConsumeAsync(page, ct);
            if (result.IsFailure) LogRescueFailed(logger, result.Error.Code);
            return false;
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Form action safety net could not resume a turn: {ErrorCode}.")]
    private static partial void LogRescueFailed(ILogger logger, string errorCode);
}
