using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Identity;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

internal sealed class FormPdfDownloadGuard(FormEntryAccessGuard entry, ICurrentUser currentUser, IFeatureService features,
    IPermissionService permissions, IUserStatusReader users)
{
    public async Task<Result<Guid>> CheckAsync(bool own, CancellationToken ct)
    {
        if (own) return await entry.CheckMemberAsync(ct);
        if (!await features.IsEnabledAsync("forms", ct)) return FormRecordErrors.NotFound;
        if (currentUser.Access != Access.Business || currentUser.UserId is not { } userId
            || await users.GetStatusAsync(userId, ct) != UserStatus.Active
            || !await permissions.HasPermissionAsync(userId, Permissions.Forms.RecordsRead, ct))
            return FormRecordErrors.NotAllowed;
        return userId;
    }
}
