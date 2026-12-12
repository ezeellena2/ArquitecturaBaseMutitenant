using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Idempotency;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Idempotency;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

internal sealed class FormTemplateUseIdempotencyContributor(ICurrentUser actor, IFeatureService features,
    IPermissionService permissions, IFormReader forms, IFormTemplateSuggestionReader versions, FormDetailBuilder details)
    : IDurableIdempotencyContributor
{
    internal const string ReferenceKind = "forms:template-use";
    public string Kind => ReferenceKind;

    public async Task<Result<IdempotentReplayResponse>> ReplayAsync(Guid targetId, CancellationToken ct)
    {
        if (!await features.IsEnabledAsync("forms", ct)) return FormTemplateErrors.NotFound;
        if (actor.Access != Access.Business || actor.UserId is not { } actorId
            || !await permissions.HasPermissionAsync(actorId, Permissions.Forms.Manage, ct)) return AccessErrors.Wrong;
        if (await forms.FindAsync(targetId, ct) is not { SourceTemplateId: { } templateId, SourceTemplateVersion: { } version } form)
            return FormDefinitionErrors.NotFound;

        if (!await permissions.HasPermissionAsync(actorId, Permissions.Forms.CatalogsManage, ct))
        {
            if (await versions.FindSnapshotAsync(templateId, version, ct) is not { } snapshot) return FormDefinitionErrors.NotFound;
            if (FormTemplateDraft.Read(snapshot).Catalogs.Count > 0) return FormTemplateErrors.CatalogPermissionRequired;
        }

        return Response(await details.BuildAsync(form, ct));
    }

    internal static IdempotentReplayResponse<FormDetailResponse> Response(FormDetailResponse form) =>
        IdempotentReplayResponse.Json(ReferenceKind, form.Id, 201, form, $"/api/organization/forms/{form.Id:D}");
}
