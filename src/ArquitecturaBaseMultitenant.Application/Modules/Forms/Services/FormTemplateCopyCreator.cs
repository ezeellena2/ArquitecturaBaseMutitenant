using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

internal sealed class FormTemplateCopyCreator(IFormTemplateRepository templates, IFormTemplateUsageRepository usage,
    IFormDefinitionRepository definitions, IFormCatalogRepository catalogs, FormTemplateDraftBuilder drafts,
    FormPrefixResolver prefixes, IFormPdfDesignRepository pdf, IFormAuthoringOutcomeRepository authoring, TimeProvider clock)
{
    internal async Task<Result<ProposalResult>> GetProposalAsync(Guid templateId, CancellationToken ct)
    {
        var version = await LoadPublishedVersionAsync(await templates.FindAsync(templateId, ct), ct);
        if (version is null) return FormTemplateErrors.NotFound;
        var draft = FormTemplateDraft.Read(version.Snapshot);
        var proposed = draft.SuggestedPrefix ?? FormDefinition.SuggestPrefix(version.Name);
        var proposal = new FormTemplateUseProposalResponse(version.Name, await prefixes.ProposeTemplateAsync(proposed, ct));
        return new ProposalResult(proposal, draft.SystemFolderKey);
    }

    internal async Task<Result<CopyResult>> CopyAsync(UseFormTemplateRequest request, Guid actorId, bool canCopyCatalogs,
        CancellationToken ct, int? expectedVersion = null)
    {
        await usage.LockAsync(request.TemplateId, ct);
        var version = await LoadPublishedVersionAsync(await templates.GetPublishedForShareAsync(request.TemplateId, ct), ct);
        if (version is null || expectedVersion is { } expected && version.Number != expected) return FormTemplateErrors.NotFound;
        var source = FormTemplateDraft.Read(version.Snapshot);
        if (source.Catalogs.Count > 0 && !canCopyCatalogs) return FormTemplateErrors.CatalogPermissionRequired;

        await definitions.LockPrefixAsync(ct);
        if (expectedVersion is not null && request.Name is { } proposedName &&
            await authoring.NameExistsAsync(FormAuthoringKind.Form, proposedName, ct)) return FormProposalErrors.NameInUse;
        // Sin prefijo pedido, el mismo que propone la pantalla de uso: el sugerido por la plantilla, o el primero libre desde él.
        var requested = request.Prefix ?? (source.SuggestedPrefix is { Length: > 0 } suggested && FormDefinition.IsValidPrefix(suggested)
            ? await prefixes.ProposeTemplateAsync(suggested, ct) : null);
        var prefix = await prefixes.ResolveForCreateAsync(request.Name, requested, ct);
        if (prefix.IsFailure) return prefix.Error;
        var builtCatalogs = FormTemplateCatalogPolicy.BuildCopies(source);
        if (builtCatalogs.IsFailure) return builtCatalogs.Error;
        var draft = await drafts.BuildCopyAsync(source, builtCatalogs.Value, ct);
        if (draft.IsFailure) return draft.Error;
        var form = FormDefinition.CreateFromTemplate(request.Name, prefix.Value, draft.Value, request.TemplateId, version.Number);
        if (form.IsFailure) return form.Error;

        foreach (var copy in builtCatalogs.Value.Values)
        {
            catalogs.Add(copy.Catalog);
            foreach (var item in copy.Items) catalogs.Add(item);
        }

        if (!await usage.HasOrganizationUseAsync(request.TemplateId, ct)) await usage.IncrementAsync(request.TemplateId, ct);
        var state = FormDefinitionState.Create(form.Value.Id);
        if (source.PdfDesign is { } design)
        {
            var content = new FormPdfDesign(design.Name, design.Style, null, design.IncludeOrganizationHeader,
                design.Sections, design.IncludePhotos, design.IncludeApprover, design.Signatures, design.Footer);
            var revision = FormPdfDesignRevision.Seal(form.Value.Id, 1, FormPdfDesignPolicy.Write(content), actorId,
                clock.GetUtcNow().UtcDateTime);
            pdf.Add(revision);
            state.ActivatePdfDesign(revision.Id);
        }

        definitions.Add(form.Value);
        definitions.AddState(state);
        return new CopyResult(form.Value, builtCatalogs.Value.Values.ToDictionary(copy => copy.Catalog.Id, copy => copy.Catalog),
            source.SystemFolderKey);
    }

    private Task<FormTemplateVersion?> LoadPublishedVersionAsync(FormTemplate? template, CancellationToken ct) =>
        template is { State: FormTemplateState.Published, PublishedVersionId: { } versionId }
            ? templates.FindVersionAsync(versionId, ct) : Task.FromResult<FormTemplateVersion?>(null);

    /// <summary>Lo que ve la persona y, aparte, la clave de la carpeta del sistema: el servicio la busca y le pone nombre.</summary>
    internal sealed record ProposalResult(FormTemplateUseProposalResponse Proposal, string? SystemFolderKey);

    internal sealed record CopyResult(FormDefinition Definition, IReadOnlyDictionary<Guid, FormCatalog> Catalogs,
        string? SystemFolderKey = null);
}
