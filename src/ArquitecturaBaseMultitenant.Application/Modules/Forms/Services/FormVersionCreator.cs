using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

/// <summary>Versión sellada junto con su publicación inicial y su trabajo de descubrimiento (E14, §6.4).</summary>
internal sealed record CreatedFormPublication(FormVersion Version, FormPublication Publication, FormPublicationWork Work);

/// <summary>
/// Sella una nueva <see cref="FormVersion"/> con su publicación inicial y su trabajo de descubrimiento, después de tomar los catálogos
/// del borrador (E14, §6.4 y B5). Qué se puede publicar lo decide <see cref="FormPublicationPolicy"/>.
/// </summary>
internal sealed class FormVersionCreator(
    IFormCatalogRepository catalogRepository,
    IExecutionActorFactory actors)
{
    public Task LockDraftCatalogsAsync(FormDraft draft, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(draft);
        Guid[] ids = [.. draft.Questions.Select(question => question.CatalogId).OfType<Guid>().Distinct()];
        return ids.Length == 0 ? Task.CompletedTask : catalogRepository.LockAsync(ids, ct);
    }

    public async Task<Result<CreatedFormPublication>> CreateAsync(FormDefinition definition, FormDefinitionState state,
        int nextVersionNumber, DateTime nowUtc, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(definition);
        ArgumentNullException.ThrowIfNull(state);

        var actor = await actors.CaptureAsync(ct);
        if (actor.IsFailure) return actor.Error;
        if (actor.Value.TenantId is not { } tenantId || tenantId == Guid.Empty) return AccessErrors.Wrong;

        var sealedVersion = FormVersion.Seal(definition, nextVersionNumber, actor.Value.OwnerUserId, nowUtc);
        if (sealedVersion.IsFailure) return sealedVersion.Error;

        var publication = FormPublication.Create(definition.Id, sealedVersion.Value.Id, actor.Value.OwnerUserId, nowUtc);
        var work = FormPublicationWork.Create(publication.Id, tenantId, actor.Value.OwnerUserId, actor.Value.Culture, actor.Value.TimeZoneId);
        state.LockPrefix(nowUtc);

        return new CreatedFormPublication(sealedVersion.Value, publication, work);
    }
}
