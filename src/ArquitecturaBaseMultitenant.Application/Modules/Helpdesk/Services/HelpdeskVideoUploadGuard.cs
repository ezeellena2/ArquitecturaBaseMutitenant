using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Files;
using ArquitecturaBaseMultitenant.Application.Models.Files;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Services;

/// <summary>Autoriza el almacenamiento provisional, sin confirmar ni vincular archivos. La transacción del dueño decide el vínculo.</summary>
internal sealed class HelpdeskVideoUploadGuard(HelpdeskAccessGuard access, IHelpdeskVideoRepository videos,
    IFileUploadGrants grants, IVideoAssembler assembler, TimeProvider clock)
{
    internal static FileUploadOwner Owner(HelpdeskMemberAccess member) =>
        new(member.TenantId, member.UserId, member.PeriodId, HelpdeskVideoUseContributor.Use);

    public async Task<FileUploadBlock?> StageAsync(Guid grantId, int index, Stream content, CancellationToken ct)
    {
        if (await ReadAsync(grantId, ct) is not { } initial) return null;
        return await grants.StageAsync(initial.Grant, index, content, token => RecheckAsync(initial, token), ct);
    }

    public async Task<HelpdeskPreparedVideo?> PrepareAsync(Guid grantId, CancellationToken ct)
    {
        if (await ReadAsync(grantId, ct) is not { } initial) return null;
        var blocks = (await videos.BlocksAsync(grantId, ct)).ToArray();
        var parts = new VideoUploadParts(initial.Grant, blocks, initial.Limits.MaxBytes, initial.Limits.MaxDuration);
        var file = await assembler.PrepareAsync(parts, token => RecheckAsync(initial, token), ct);
        return file is null ? null : new(parts, initial.Limits, file);
    }

    private async Task<FileUploadGrant?> RecheckAsync((FileUploadGrant Grant, HelpdeskVideoLimits Limits) initial, CancellationToken ct)
    {
        var current = await ReadAsync(initial.Grant.GrantId, ct);
        return current == initial ? initial.Grant : null;
    }

    private async Task<(FileUploadGrant Grant, HelpdeskVideoLimits Limits)?> ReadAsync(Guid grantId, CancellationToken ct)
    {
        var member = await access.CheckRequesterAsync(ct);
        if (member.IsFailure || grantId == Guid.Empty) return null;
        var grant = await videos.FindAsync(grantId, latest: false, ct);
        if (grant is null || grant.GrantId != grantId || grant.CompletedFileId.HasValue
            || grant.Owner != Owner(member.Value)) return null;

        var limits = await videos.LimitsAsync(ct);
        if (limits is null || !limits.Allows(grant.ByteLength, grant.MediaType)
            || grant.ExpiresAtUtc <= clock.GetUtcNow().UtcDateTime) return null;
        return (grant, limits);
    }
}
