using ArquitecturaBaseMultitenant.Application.Common.Exceptions;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Auditing;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

/// <summary>
/// El ciclo de vida de un formulario dentro de la UoW de <see cref="FormDefinitionService"/> (E17): darlo de baja escribe solo la fila
/// de estado, bajo su bloqueo, como publicar y capturar, así quien edita el borrador no recibe un 409 falso (T7). Borrarlo lee antes,
/// fuera de la UoW, los envíos abiertos del canal, y comprueba lo de Forms bajo el mismo bloqueo.
/// </summary>
internal sealed class FormLifecycleWriter(
    IFormPublicationRepository publications,
    IFormDefinitionRepository definitions,
    IFormFolderRepository folders,
    IFormReader reader,
    IStructuredFormChannel channel,
    IAuditLog auditLog,
    ICurrentUser currentUser,
    FormVersionCreator versionCreator,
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

    internal void StageBellNotice(Guid formId) => versionCreator.StageBellNotice(formId);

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
        var nowUtc = StoredInstant.Truncate(clock.GetUtcNow().UtcDateTime);
        var deactivated = state.Deactivate(userId, nowUtc);
        if (deactivated.IsFailure) return deactivated.Error;

        auditLog.Record(AuditAction.Updated, nameof(FormDefinition), formId,
            new Dictionary<string, object?>(StringComparer.Ordinal) { [DeactivatedAuditKey] = true });
        versionCreator.StageNotice(formId);
        await channel.ScheduleRetirementCheckAsync(formId, ct);
        return new FormDeactivationResponse(nowUtc);
    }

    /// <summary>
    /// Antes de la UoW de borrar y fuera de toda transacción (ningún módulo llama al otro adentro de la suya): los envíos abiertos y
    /// las respuestas en proceso de cualquiera de sus versiones dan <see cref="FormDefinitionErrors.HasOpenSends"/>. Un borrador, sin
    /// versiones, no le pregunta al canal. Un envío que se cruza con el borrado llega después a un formulario que ya no existe, y su
    /// respuesta queda rechazada con <see cref="FormDefinitionErrors.NotFound"/>, a la vista en el chat.
    /// </summary>
    public async Task<Result> CheckNoOpenSendsAsync(Guid formId, CancellationToken ct)
    {
        var versionIds = await reader.ListVersionIdsAsync(formId, ct);
        if (versionIds.Count == 0) return Result.Success();
        var retirement = await channel.GetRetirementAsync(versionIds, ct);
        return retirement.Any(version => version.OpenSends > 0) ? FormDefinitionErrors.HasOpenSends : Result.Success();
    }

    /// <summary>
    /// Borra el formulario bajo el bloqueo de la fila de estado, el mismo que toman guardar el borrador, publicar y capturar: otra
    /// <paramref name="version"/> da <c>General.ConcurrencyConflict</c>; con respuestas, <see cref="FormDefinitionErrors.HasRecords"/>,
    /// y con una publicación abierta, <see cref="FormPublicationErrors.InProgress"/>. El <c>Remove</c> lo vuelve lógico el interceptor;
    /// la fila de estado, las versiones y el prefijo se conservan, y lo borrado sale de toda lectura por el filtro <c>SoftDelete</c>.
    /// </summary>
    public async Task<Result> DeleteAsync(Guid formId, uint version, CancellationToken ct)
    {
        // El bloqueo sin seguimiento: con la fila de estado en el contexto, el Remove la borraría en cascada, porque el interceptor
        // vuelve lógico solo lo ISoftDeletable.
        var state = await definitions.LockStateAsync(formId, ct);
        if (state is null) return FormDefinitionErrors.NotFound;
        var definition = await definitions.GetByIdAsync(formId, version, ct);
        if (definition is null) return FormDefinitionErrors.NotFound;
        if (definition.Version != version) throw new ConcurrencyConflictException("The form draft changed since it was read.");
        if (state.LastRecordNumber > 0) return FormDefinitionErrors.HasRecords;
        if (await publications.FindOpenIdAsync(formId, ct) is { } openId) return FormPublicationErrors.InProgress(openId);

        // Las carpetas van después de la fila de estado. Antes de bloquearlas se leen solo sus identificadores: si a la vez se borra una,
        // la base ya se llevó el vínculo, y con él en el contexto este borrado daría un 409 falso.
        var folderIds = await folders.ListFolderIdsForFormAsync(formId, ct);
        if (folderIds.Count > 0)
        {
            var affected = await folders.LockFoldersAsync(folderIds, ct);
            folders.RemoveFormLinks(await folders.ListFormLinksForFormAsync(formId, ct));
            foreach (var folder in affected.Values) folders.MarkUpdated(folder);
        }

        definitions.Remove(definition);
        versionCreator.StageNotice(formId);
        StageBellNotice(formId);
        if ((await reader.ListVersionIdsAsync(formId, ct)).Count > 0)
        {
            await channel.ScheduleRetirementCheckAsync(formId, ct);
        }

        return Result.Success();
    }
}
