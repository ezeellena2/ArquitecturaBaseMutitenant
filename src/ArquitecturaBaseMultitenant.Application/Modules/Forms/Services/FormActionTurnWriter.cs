using ArquitecturaBaseMultitenant.Application.Common.Exceptions;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Forms;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

/// <summary>
/// Deja trabajo para el turno de la organización dentro de la UoW del llamador (ADR 0080, KAN-700): despierta la ejecución bajo
/// su lock y encola el turno solo si la organización no tiene uno vigente. El llamador que abre su propia transacción suelta la
/// marca del turno que encoló si no se confirma (<see cref="ReleaseAsync"/>).
/// </summary>
internal sealed class FormActionTurnWriter(IFormActionRepository executions, IOrganizationTurnQueue turns, ITenantContext tenant,
    TimeProvider clock)
{
    /// <summary>
    /// Despierta la ejecución <paramref name="executionId"/> (otra etapa o la siguiente de su regla) bajo su lock, en la UoW del
    /// llamador, y encola el turno de la organización si no tiene uno vigente.
    /// </summary>
    internal async Task WakeAsync(Guid executionId, CancellationToken ct)
    {
        if (await executions.LockAsync(executionId, ct) is { } action) await WakeAsync(action, ct);
    }

    /// <summary>
    /// Despierta las ejecuciones <paramref name="executionIds"/> que no esperan turno, en la UoW del llamador, y encola un solo
    /// turno si despertó alguna. Lo usan el rescate y la habilitación del módulo.
    /// </summary>
    internal async Task<ExecuteFormAction?> WakeDormantAsync(IEnumerable<Guid> executionIds, CancellationToken ct)
    {
        var nowUtc = clock.GetUtcNow().UtcDateTime;
        var woke = false;
        foreach (var id in executionIds)
        {
            if (await executions.LockAsync(id, ct) is not { NextAttemptAtUtc: null } action) continue;
            action.Wake(nowUtc);
            woke = true;
        }

        return woke ? await SendTurnAsync(ct) : null;
    }

    /// <summary>Despierta <paramref name="action"/>, que el llamador ya tiene bloqueada, y encola el turno si no hay uno vigente.</summary>
    internal Task<ExecuteFormAction?> WakeAsync(FormActionExecution action, CancellationToken ct)
    {
        action.Wake(clock.GetUtcNow().UtcDateTime);
        return SendTurnAsync(ct);
    }

    /// <summary>
    /// Encola el turno de la organización activa con <paramref name="delay"/> si no tiene otro vigente; devuelve el turno
    /// encolado, o null si ya había uno (ADR 0080 §2).
    /// </summary>
    internal Task<ExecuteFormAction?> SendTurnAsync(CancellationToken ct, TimeSpan? delay = null)
    {
        var tenantId = tenant.TenantId ?? throw Invariant.Broken("A form action requires an organization.");
        return turns.TrySendAsync(id => new ExecuteFormAction(tenantId, id), delay ?? TimeSpan.Zero, ct);
    }

    internal Task<bool> TryReleaseForHandoffAsync(ExecuteFormAction turn, Guid turnId, CancellationToken ct) =>
        turns.TryReleaseForHandoffAsync(turn, turnId, ct);

    /// <summary>Suelta la marca del turno que encoló una transacción que no se confirmó.</summary>
    internal Task ReleaseAsync(ExecuteFormAction turn) => turns.ReleaseAsync(turn, CancellationToken.None);
}
