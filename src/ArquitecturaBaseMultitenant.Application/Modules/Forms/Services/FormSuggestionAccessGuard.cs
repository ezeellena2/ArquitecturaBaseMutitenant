using ArquitecturaBaseMultitenant.Application.Common.Validation;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

internal sealed class FormSuggestionAccessGuard(ICurrentUser currentUser, IPermissionService permissions, IFeatureService features,
    IRequestValidator validator)
{
    public async Task<Result<Guid>> CheckAsync(CancellationToken ct)
    {
        if (!await features.IsEnabledAsync("forms", ct)) return FormDefinitionErrors.NotFound;
        if (currentUser.Access != Access.Business || currentUser.UserId is not { } userId
            || !await permissions.HasPermissionAsync(userId, Permissions.Forms.SuggestionsManage, ct)) return FormRecordErrors.NotAllowed;
        return userId;
    }

    public Task<bool> AssistantEnabledAsync(CancellationToken ct) => features.IsEnabledAsync("assistant", ct);
    public Task<ValidationError?> ValidatePageAsync(FormSuggestionPageRequest page, CancellationToken ct) => validator.ValidateAsync(page, ct);
}
