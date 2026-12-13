using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Notifications;
using ArquitecturaBaseMultitenant.Application.Models.Notifications;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Auditing;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

/// <summary>Versión sellada junto con su publicación inicial y su trabajo de descubrimiento (E14, §6.4).</summary>
internal sealed record CreatedFormPublication(FormVersion Version, FormPublication Publication, FormPublicationWork? Work);

/// <summary>
/// Sella una nueva <see cref="FormVersion"/> con su publicación inicial y su trabajo de descubrimiento, después de tomar los catálogos
/// del borrador (E14, §6.4 y B5), y activa la versión confirmada: sobre un formulario dado de baja es reactivarlo (E17). Qué se puede
/// publicar lo decide <see cref="FormPublicationPolicy"/>.
/// </summary>
internal sealed class FormVersionCreator(
    IFormCatalogRepository catalogRepository,
    IExecutionActorFactory actors,
    IAuditLog auditLog,
    IMessageQueue messageQueue,
    ITenantContext tenant,
    ILiveNoticeOutbox liveNotices,
    FormSettingsResolver fileSettings,
    IFormPublishedDocumentRereadReader rereads)
{
    public Task LockDraftCatalogsAsync(FormDraft draft, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(draft);
        Guid[] ids = [.. draft.Questions.Select(question => question.CatalogId).OfType<Guid>().Distinct()];
        return ids.Length == 0 ? Task.CompletedTask : catalogRepository.LockAsync(ids, ct);
    }

    public async Task<Result<CreatedFormPublication>> CreateAsync(FormDefinition definition, FormDefinitionState state,
        int nextVersionNumber, DateTime nowUtc, CancellationToken ct, bool publishWithoutNumber = false)
    {
        ArgumentNullException.ThrowIfNull(definition);
        ArgumentNullException.ThrowIfNull(state);

        var actor = await actors.CaptureAsync(ct);
        if (actor.IsFailure) return actor.Error;
        if (actor.Value.TenantId is not { } tenantId || tenantId == Guid.Empty) return AccessErrors.Wrong;

        var maxFileMiB = await fileSettings.EffectiveMaxFileMiBAsync(ct);
        var sealedVersion = FormVersion.Seal(definition, nextVersionNumber, actor.Value.OwnerUserId, nowUtc,
            maxFileMiB * FormFileLimits.BytesPerMiB, publishWithoutNumber);
        if (sealedVersion.IsFailure) return sealedVersion.Error;

        var publication = FormPublication.Create(definition.Id, sealedVersion.Value.Id, actor.Value.OwnerUserId, nowUtc);
        state.LockPrefix(nowUtc);
        if (sealedVersion.Value.AppOnly)
        {
            var activated = await ActivateAsync(state, () => publication.PublishInApp(state, nowUtc), ct);
            return activated.IsFailure ? activated.Error : new CreatedFormPublication(sealedVersion.Value, publication, null);
        }

        var work = FormPublicationWork.Create(publication.Id, tenantId, actor.Value.OwnerUserId, actor.Value.Culture, actor.Value.TimeZoneId, nowUtc);
        return new CreatedFormPublication(sealedVersion.Value, publication, work);
    }

    public void StageNotice(Guid publicationId) =>
        liveNotices.Add(LiveNoticeAddress.Tenant(tenant.RequiredTenantId), new LiveNotice(LiveNoticeKind.Forms, publicationId));

    public void StageBellNotice(Guid resourceId) =>
        liveNotices.Add(LiveNoticeAddress.Tenant(tenant.RequiredTenantId),
            new LiveNotice(LiveNoticeKind.FormPublicationNotification, resourceId));

    public Task EnqueuePublicationAsync(Guid publicationId, CancellationToken ct) =>
        messageQueue.SendAsync(new ExecuteFormPublication(publicationId), ct);

    public Task ScheduleLeaseGuardAsync(Guid publicationId, TimeSpan delay, CancellationToken ct) =>
        delay > TimeSpan.Zero
            ? messageQueue.SendAsync(new ExecuteFormPublication(publicationId), delay, ct)
            : messageQueue.SendAsync(new ExecuteFormPublication(publicationId), ct);

    public async Task ScheduleNextCheckAsync(FormPublicationWork? work, DateTime nowUtc, DateTime? explicitNextCheckAtUtc, CancellationToken ct)
    {
        if (work is null)
        {
            return;
        }

        work.ScheduleNextCheck(nowUtc, explicitNextCheckAtUtc);
        if (work.NextCheckAtUtc is { } nextCheckAtUtc && nextCheckAtUtc > nowUtc)
        {
            await messageQueue.SendAsync(new ExecuteFormPublication(work.Id), nextCheckAtUtc - nowUtc, ct);
        }
        else
        {
            await messageQueue.SendAsync(new ExecuteFormPublication(work.Id), ct);
        }
    }

    /// <summary>
    /// Activa la versión con <paramref name="activate"/> (la confirmación del canal o «Salió»), dentro de la UoW que tiene bloqueada la
    /// fila de estado. Si el formulario estaba dado de baja, activarla lo reactiva: <see cref="FormDefinitionState.Activate"/> limpia
    /// la baja y acá se registra la reactivación (E17). Lo que no activa («No salió») no registra nada y lo deja dado de baja.
    /// </summary>
    public async Task<Result> ActivateAsync(FormDefinitionState state, Func<Result> activate, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(activate);

        var wasDeactivated = state.IsDeactivated;
        var previousVersionId = state.ActiveVersionId;
        var activated = activate();
        if (activated.IsSuccess && wasDeactivated && !state.IsDeactivated)
        {
            auditLog.Record(AuditAction.Updated, nameof(FormDefinition), state.DefinitionId,
                new Dictionary<string, object?>(StringComparer.Ordinal) { [FormLifecycleWriter.ReactivatedAuditKey] = true });
        }

        if (activated.IsSuccess && state.ActiveVersionId is { } versionId && previousVersionId != versionId
            && await rereads.HasDocumentsAsync(state.DefinitionId, ct))
            await messageQueue.SendAsync(new PreparePublishedFormDocumentRereads(tenant.RequiredTenantId, state.DefinitionId, versionId), ct);

        return activated;
    }
}
