using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Common.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Files;
using ArquitecturaBaseMultitenant.Application.Models.Legal;
using ArquitecturaBaseMultitenant.Application.Services.Files;
using ArquitecturaBaseMultitenant.Domain.Legal;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Users;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Services.Legal;

/// <summary>Inicio y publicación usan el mismo bloqueo de cuenta que la baja. El archivo se escribe entre ambas.</summary>
internal sealed class DataExportPreparationService(IDataExportRepository exports, ILoginMethodRepository methods,
    IUserRepository users, DataExportNotifier notifier, StoredFileWriter files, IMessageQueue queue, IUnitOfWork unitOfWork,
    TimeProvider clock, ILogger<DataExportPreparationService> logger) : IDataExportPreparationService
{
    public Task<Result<DataExportClaim?>> ClaimAsync(Guid id, CancellationToken ct) =>
        OperationLog.RunAsync<DataExportClaim?>(logger, clock, "ClaimDataExport", async () =>
        {
            var hint = await exports.GetAsync(id, ct);
            if (hint is null) return Result.Success<DataExportClaim?>(null);
            return await unitOfWork.ExecuteInTransactionAsync<Result<DataExportClaim?>>(async innerCt =>
            {
                await methods.LockUserAsync(hint.UserId, innerCt);
                var export = await exports.GetForUpdateAsync(id, innerCt);
                if (export is null || !export.TryStart()) return Result.Success<DataExportClaim?>(null);
                return new DataExportClaim(export.Id, export.UserId, export.RequestedAtUtc);
            }, CommitPolicy.OnSuccess, ct);
        });

    public Task<Result<bool>> PublishAsync(DataExportClaim claim, VerifiedFile file, CancellationToken ct) =>
        OperationLog.RunAsync<bool>(logger, clock, "PublishDataExport", () =>
            unitOfWork.ExecuteInTransactionAsync<Result<bool>>(async innerCt =>
            {
                await methods.LockUserAsync(claim.UserId, innerCt);
                var export = await exports.GetForUpdateAsync(claim.ExportId, innerCt);
                if (export is null || export.UserId != claim.UserId || export.State != DataExportState.Processing)
                    return false;

                var account = await users.GetByIdAsync(export.UserId, innerCt);
                var recipient = await notifier.FindRecipientAsync(export.UserId, innerCt);
                var nowUtc = clock.GetUtcNow().UtcDateTime;
                if (account is not { Status: UserStatus.Active, IsPlatformOperator: false } || recipient is null)
                {
                    export.Fail();
                    return false;
                }

                if (file.Use != DataExportFile.Use || !export.TryComplete(files.Add(file).Id, nowUtc))
                    return DataExportErrors.Failed;
                var expiresAtUtc = export.ExpiresAtUtc!.Value;
                await notifier.ReadyAsync(account, recipient, export.Id, expiresAtUtc, innerCt);
                await queue.SendAtAsync(new ExpireDataExport(export.Id), expiresAtUtc, nowUtc, innerCt);
                return true;
            }, CommitPolicy.OnSuccess, ct));
}
