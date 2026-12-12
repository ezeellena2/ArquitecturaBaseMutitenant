using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Identity;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

internal sealed class FormPdfPrivacyGuard(IUserStatusReader users)
{
    public async Task<bool> AllowsAsync(Guid? locationAccountId, CancellationToken ct)
    {
        if (locationAccountId is not { } account) return true;
        var states = await users.ListDeletionStatesAsync([account], ct);
        return states.IsSuccess && states.Value.Any(state => state.UserId == account && !state.HasDeletionStarted);
    }

    public async Task<bool> LockAllowsAsync(Guid? locationAccountId, CancellationToken ct)
    {
        if (locationAccountId is not { } account) return true;
        var states = await users.LockDeletionStatesAsync([account], ct);
        return states.IsSuccess && states.Value.Any(state => state.UserId == account && !state.HasDeletionStarted);
    }
}
