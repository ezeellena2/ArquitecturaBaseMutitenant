using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Idempotency;
using ArquitecturaBaseMultitenant.Application.Models.Idempotency;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

internal sealed class FormDocumentDraftIdempotencyContributor(IFormDocumentRepository documents, FormDocumentAuthoringPolicy policy,
    IFormReader forms, IFormTemplateSuggestionReader versions, FormDetailBuilder details) : IDurableIdempotencyContributor
{
    internal const string ReferenceKind = "forms:document-draft";
    public string Kind => ReferenceKind;

    public async Task<Result<IdempotentReplayResponse>> ReplayAsync(Guid targetId, CancellationToken ct)
    {
        if (await documents.FindSnapshotAsync(targetId, ct) is not { BuiltDefinitionId: { } formId } document)
            return FormDocumentErrors.NotFound;
        var allowed = await policy.AuthorizeAsync(document, ct);
        if (allowed.IsFailure) return allowed.Error;
        if (FormAuthoringJson.Read<FormDocumentAuthoringProposal>(document.AuthoringProposal) is not { } sealedProposal
            || sealedProposal.Proposal.RequestedByUserId != allowed.Value) return FormDocumentErrors.NotFound;
        if (await forms.FindAsync(formId, ct) is not { } form) return FormDefinitionErrors.NotFound;
        if (form.SourceTemplateId is { } templateId && form.SourceTemplateVersion is { } version
            && !await policy.CanCopyCatalogsAsync(allowed.Value, ct))
        {
            if (await versions.FindSnapshotAsync(templateId, version, ct) is not { } snapshot) return FormDefinitionErrors.NotFound;
            if (FormTemplateDraft.Read(snapshot).Catalogs.Count > 0) return FormTemplateErrors.CatalogPermissionRequired;
        }
        return Response(targetId, await details.BuildAsync(form, ct));
    }

    internal static IdempotentReplayResponse<FormDetailResponse> Response(Guid documentId, FormDetailResponse form) =>
        IdempotentReplayResponse.Json(ReferenceKind, documentId, 201, form, $"/api/organization/forms/{form.Id}");
}
