using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Identity;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

internal sealed class FormEntryAccessGuard(IFormReader forms, IFeatureService features, ICurrentUser currentUser,
    IMemberReader members, IUserStatusReader users, IPermissionService permissions)
{
    public async Task<Result<Guid>> CheckMemberAsync(CancellationToken ct)
    {
        if (!await features.IsEnabledAsync("forms", ct)) return FormDefinitionErrors.NotFound;
        if (currentUser.Access != Access.Business || currentUser.UserId is not { } userId || userId == Guid.Empty
            || await users.GetStatusAsync(userId, ct) != UserStatus.Active
            || (await members.FindByUserIdAsync(userId, ct))?.Status != MemberStatus.Active
            || !await permissions.HasPermissionAsync(userId, Permissions.Forms.RecordsCreate, ct))
            return FormRecordErrors.NotAllowed;

        return userId;
    }

    public async Task<Result<(FormStoredPublishedVersionRow Version, StructuredRecipient Respondent)>> ResolveAsync(Guid formId,
        CancellationToken ct, Guid? requestedVersion = null)
    {
        var member = await CheckMemberAsync(ct);
        if (member.IsFailure) return member.Error;
        if (await forms.FindAsync(formId, ct) is not { } form) return FormDefinitionErrors.NotFound;
        if (!FormAvailabilityPolicy.IsAvailable(form.ActiveVersion?.Id, form.DeactivatedAtUtc))
            return form.DeactivatedAtUtc is null ? FormDefinitionErrors.NotPublished : FormEntryErrors.Deactivated;
        var activeVersion = form.ActiveVersion!.Id;
        if (requestedVersion is { } supplied && supplied != activeVersion) return FormEntryErrors.VersionChanged;
        if (await forms.FindPublishedVersionAsync(formId, activeVersion, ct) is not { } published)
            return FormDefinitionErrors.NotPublished;

        return published.Audience == FormAudience.Customers
            ? FormEntryErrors.NotForEmployees
            : (published, StructuredRecipient.Member(member.Value));
    }
}
