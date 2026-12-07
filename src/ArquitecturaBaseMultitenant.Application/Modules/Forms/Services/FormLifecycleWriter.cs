using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Auditing;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

/// <summary>
/// El ciclo de vida de un formulario dentro de la UoW de <see cref="FormDefinitionService"/> (E17): darlo de baja escribe solo la fila
/// de estado, bajo su bloqueo, como publicar y capturar, así quien edita el borrador no recibe un 409 falso (T7).
/// </summary>
internal sealed class FormLifecycleWriter(
    IFormPublicationRepository publications,
    IFormReader reader,
    IAuditLog auditLog,
    ICurrentUser currentUser,
    TimeProvider clock)
{
    /// <summary>
    /// La clave única de los datos de la entrada de auditoría: <c>OrganizationAuditEntryBuilder</c> la toma como variante del resumen
    /// (<c>AuditSummary.FormDefinition.Deactivated</c>). La baja no pasa por el interceptor, porque la fila de estado no se audita.
    /// </summary>
    internal const string DeactivatedAuditKey = "Deactivated";

    /// <summary>
    /// La de la reactivación (<c>AuditSummary.FormDefinition.Reactivated</c>): la registra <see cref="FormVersionCreator"/> en la UoW
    /// que activa la versión nueva de un formulario dado de baja.
    /// </summary>
    internal const string ReactivatedAuditKey = "Reactivated";

    /// <summary>
    /// Da de baja el formulario: bloquea la fila de estado y, bajo ese bloqueo, rechaza una publicación abierta
    /// (<see cref="FormPublicationErrors.InProgress"/>), uno sin versión activa y uno ya dado de baja; dos a la vez, la segunda da
    /// <see cref="FormDefinitionErrors.AlreadyDeactivated"/>. Uno borrado responde <see cref="FormDefinitionErrors.NotFound"/>.
    /// </summary>
    public async Task<Result<FormDeactivationResponse>> DeactivateAsync(Guid formId, CancellationToken ct)
    {
        if (currentUser.UserId is not { } userId || userId == Guid.Empty) return AccessErrors.Wrong;

        var state = await publications.LockStateAsync(formId, ct);
        // La fila de estado no se borra con el formulario: lo borrado se relee bajo el mismo bloqueo que toma borrar.
        if (state is null || !await reader.ExistsAsync(formId, ct)) return FormDefinitionErrors.NotFound;
        if (await publications.FindOpenIdAsync(formId, ct) is { } openId) return FormPublicationErrors.InProgress(openId);

        // En microsegundos, como lo guarda timestamptz: la respuesta dice lo mismo que después lee el detalle.
        var nowUtc = clock.GetUtcNow().UtcDateTime;
        nowUtc = nowUtc.AddTicks(-(nowUtc.Ticks % TimeSpan.TicksPerMicrosecond));
        var deactivated = state.Deactivate(userId, nowUtc);
        if (deactivated.IsFailure) return deactivated.Error;

        auditLog.Record(AuditAction.Updated, nameof(FormDefinition), formId,
            new Dictionary<string, object?>(StringComparer.Ordinal) { [DeactivatedAuditKey] = true });
        return new FormDeactivationResponse(nowUtc);
    }
}
