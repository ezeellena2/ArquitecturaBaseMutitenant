using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Files;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Application.Services.Files;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Services;

/// <summary>Prepara fuera de la transacción y fija la versión de las partes y del archivo bajo el bloqueo de la cuenta.</summary>
internal sealed class HelpdeskVideoUploadService(HelpdeskAccessGuard access, HelpdeskSubmissionGuard submission,
    IHelpdeskVideoRepository videos, IHelpdeskVideoManifestRepository manifest, HelpdeskVideoUploadGuard upload,
    StoredFileWriter files, HelpdeskCaptureWriter journal, IUnitOfWork unitOfWork, TimeProvider clock,
    ILogger<HelpdeskVideoUploadService> logger) : IHelpdeskVideoUploadService
{
    public Task<Result> UploadAsync(Guid grantId, int index, Stream content, CancellationToken ct) =>
        OperationLog.RunAsync(logger, clock, "HelpdeskVideoUpload", async () =>
        {
            var actor = await access.CheckRequesterAsync(ct);
            if (actor.IsFailure) return actor.Error;
            var member = actor.Value;
            var block = await upload.StageAsync(grantId, index, content, ct);
            if (block is null || block.Index != index) return HelpdeskRequestErrors.NotFound;

            // Los bloques no son archivos publicados. Cualquier parte descartada sigue en el diario provisional.
            var saved = await unitOfWork.ExecuteInTransactionAsync<Result>(async token =>
            {
                if (await submission.LockAccountAsync(member.UserId, token) is { } inactive) return inactive;
                var grant = await OwnedAsync(member, grantId, token);
                if (grant is null || grant.CompletedFileId.HasValue || !block.BelongsTo(grant))
                    return HelpdeskRequestErrors.NotFound;
                var limits = await videos.LimitsAsync(token);
                if (limits is null || !limits.Allows(grant.ByteLength, grant.MediaType))
                    return HelpdeskRequestErrors.FilesUnavailable;
                if (!await CurrentAsync(member, token) || grant.ExpiresAtUtc <= clock.GetUtcNow().UtcDateTime)
                    return HelpdeskRequestErrors.NotFound;
                await manifest.ReplaceAsync(block, token);
                // La lectura de la posición anterior puede haber esperado. La parte todavía es provisional.
                if (!await CurrentAsync(member, token) || grant.ExpiresAtUtc <= clock.GetUtcNow().UtcDateTime)
                    return HelpdeskRequestErrors.NotFound;
                return Result.Success();
            }, CommitPolicy.OnSuccess, ct);
            if (saved.IsSuccess && !await CurrentAsync(member, ct)) return HelpdeskAccessGuard.Forbidden;
            return saved;
        });

    public Task<Result<HelpdeskVideoGrantResponse>> CompleteAsync(Guid grantId, CancellationToken ct) =>
        OperationLog.RunAsync<HelpdeskVideoGrantResponse>(logger, clock, "HelpdeskVideoComplete", async () =>
        {
            var actor = await access.CheckRequesterAsync(ct);
            if (actor.IsFailure) return actor.Error;
            var member = actor.Value;
            var initial = await OwnedAsync(member, grantId, ct);
            if (initial is null) return HelpdeskRequestErrors.NotFound;
            if (initial.CompletedFileId.HasValue) return await ReceiptAsync(member, initial, ct);

            var prepared = await upload.PrepareAsync(grantId, ct);
            if (prepared is null)
            {
                // Otra copia pudo finalizar mientras se leían las partes.
                var winner = await OwnedAsync(member, grantId, ct);
                if (winner?.CompletedFileId is not null) return await ReceiptAsync(member, winner, ct);
                return HelpdeskRequestErrors.FilesUnavailable;
            }

            bool? committed = false;
            Result<HelpdeskVideoGrantResponse> saved;
            try
            {
                saved = await unitOfWork.ExecuteInTransactionAsync<Result<HelpdeskVideoGrantResponse>>(async token =>
                {
                    if (await submission.LockAccountAsync(member.UserId, token) is { } inactive) return inactive;
                    var grant = await OwnedAsync(member, grantId, token);
                    if (grant is null) return HelpdeskRequestErrors.NotFound;
                    if (grant.CompletedFileId.HasValue) return await ReceiptAsync(member, grant, token);

                    var limits = await videos.LimitsAsync(token);
                    var blocks = await videos.BlocksAsync(grantId, token);
                    if (!await CurrentAsync(member, token)) return HelpdeskAccessGuard.Forbidden;
                    if (limits is null || !prepared.Matches(grant, limits, blocks, clock.GetUtcNow().UtcDateTime))
                        return HelpdeskRequestErrors.FilesUnavailable;
                    var stored = files.Add(prepared.File);
                    manifest.Complete(grantId, stored.Id);
                    committed = null;
                    return HelpdeskVideoGrantResponse.From(grant with { CompletedFileId = stored.Id });
                }, CommitPolicy.OnSuccess, ct);
                if (committed is null) committed = saved.IsSuccess;
            }
            finally
            {
                // Si el commit es incierto, la conciliación del núcleo comprueba el registro antes de borrar.
                if (committed.HasValue) await journal.FinishAsync([prepared.File], committed.Value);
            }
            if (saved.IsSuccess && !await CurrentAsync(member, ct)) return HelpdeskAccessGuard.Forbidden;
            return saved;
        });

    private async Task<FileUploadGrant?> OwnedAsync(HelpdeskMemberAccess member, Guid grantId, CancellationToken ct)
    {
        if (grantId == Guid.Empty) return null;
        var grant = await videos.FindAsync(grantId, latest: false, ct);
        return grant?.GrantId == grantId && grant.Owner == HelpdeskVideoUploadGuard.Owner(member) ? grant : null;
    }

    private async Task<Result<HelpdeskVideoGrantResponse>> ReceiptAsync(HelpdeskMemberAccess member, FileUploadGrant grant,
        CancellationToken ct) =>
        await CurrentAsync(member, ct) ? HelpdeskVideoGrantResponse.From(grant) : HelpdeskAccessGuard.Forbidden;

    private async Task<bool> CurrentAsync(HelpdeskMemberAccess member, CancellationToken ct)
    {
        var current = await access.CheckRequesterAsync(ct);
        return current.IsSuccess && member.SamePeriod(current.Value);
    }
}
