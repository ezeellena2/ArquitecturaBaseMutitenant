using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Common.Validation;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

/// <summary>Lee la versión publicada de un formulario que el miembro de la sesión puede completar en la app.</summary>
internal sealed class FormEntryService(IFormReader forms, FormEntryOptionsResolver options, IFeatureService features,
    ICurrentUser currentUser, IMemberReader members, IPermissionService permissions, IRequestValidator validator,
    TimeProvider clock, ILogger<FormEntryService> logger) : IFormEntryService
{
    public Task<Result<FormEntryResponse>> GetEntryAsync(Guid formId, CancellationToken ct) =>
        OperationLog.RunAsync<FormEntryResponse>(logger, clock, "ReadFormEntry", async () =>
        {
            var context = await ResolveAsync(formId, ct);
            if (context.IsFailure) return context.Error;
            return await options.DescribeAsync(context.Value.Version, context.Value.Respondent, ct);
        });

    public Task<Result<PagedResult<FormEntryOptionResponse>>> ListOptionsAsync(Guid formId, Guid fieldId,
        FormEntryOptionsRequest request, CancellationToken ct) =>
        OperationLog.RunAsync<PagedResult<FormEntryOptionResponse>>(logger, clock, "ListFormEntryOptions", async () =>
        {
            if (await validator.ValidateAsync(request, ct) is { } invalid) return invalid;
            var context = await ResolveAsync(formId, ct);
            if (context.IsFailure) return context.Error;
            return await options.ListAsync(context.Value.Version, fieldId, context.Value.Respondent, request, ct);
        });

    private async Task<Result<(FormStoredPublishedVersionRow Version, StructuredRecipient Respondent)>> ResolveAsync(Guid formId,
        CancellationToken ct)
    {
        if (!await features.IsEnabledAsync("forms", ct)) return FormDefinitionErrors.NotFound;
        if (currentUser.UserId is not { } userId || userId == Guid.Empty
            || (await members.FindByUserIdAsync(userId, ct))?.Status != MemberStatus.Active
            || !await permissions.HasPermissionAsync(userId, Permissions.Forms.RecordsCreate, ct))
            return FormRecordErrors.NotAllowed;

        if (await forms.FindAsync(formId, ct) is not { } form) return FormDefinitionErrors.NotFound;
        if (!FormAvailabilityPolicy.IsAvailable(form.ActiveVersion?.Id, form.DeactivatedAtUtc))
            return form.DeactivatedAtUtc is null ? FormDefinitionErrors.NotPublished : FormEntryErrors.Deactivated;
        if (await forms.FindPublishedVersionAsync(formId, form.ActiveVersion!.Id, ct) is not { } published)
            return FormDefinitionErrors.NotPublished;

        return published.Audience == FormAudience.Customers
            ? FormEntryErrors.NotForEmployees
            : (published, StructuredRecipient.Member(userId));
    }
}
