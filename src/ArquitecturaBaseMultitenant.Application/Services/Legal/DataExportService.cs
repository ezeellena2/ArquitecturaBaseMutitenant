using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Files;
using ArquitecturaBaseMultitenant.Application.Models.Legal;
using ArquitecturaBaseMultitenant.Domain.Legal;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Users;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Services.Legal;

/// <summary>El mismo pedido sirve desde ambos accesos. La cuenta y el correo se comprueban bajo el bloqueo de identidad.</summary>
internal sealed class DataExportService(ICurrentUser user, ILoginMethodRepository methods, IUserRepository users,
    IDataExportRepository exports, DataExportNotifier notifier, IMessageQueue queue, IStoredFileService files,
    DataExportFileUseContributor access,
    IUnitOfWork unitOfWork, TimeProvider clock, ILogger<DataExportService> logger) : IDataExportService
{
    private Guid? Owner => user.Access is Access.Business or Access.Consumer && user.IntegrationCredentialId is null
        ? user.UserId : null;

    public Task<Result<DataExportResponse>> RequestAsync(CancellationToken ct) =>
        OperationLog.RunAsync<DataExportResponse>(logger, clock, "RequestDataExport", async () =>
        {
            if (Owner is not { } userId) return DataExportErrors.AccountUnavailable;
            return await unitOfWork.ExecuteInTransactionAsync<Result<DataExportResponse>>(async innerCt =>
            {
                await methods.LockUserAsync(userId, innerCt);
                if (await users.GetByIdAsync(userId, innerCt) is not { Status: UserStatus.Active, IsPlatformOperator: false })
                    return DataExportErrors.AccountUnavailable;
                if (await notifier.FindRecipientAsync(userId, innerCt) is null) return DataExportErrors.EmailRequired;
                var export = await exports.PendingAsync(userId, innerCt);
                if (export is null)
                {
                    export = DataExport.Request(userId, clock.GetUtcNow().UtcDateTime);
                    exports.Add(export);
                    await queue.SendAsync(new PrepareDataExport(export.Id), innerCt);
                }
                return new DataExportResponse(export.Id, export.State.ToString(), export.RequestedAtUtc);
            }, CommitPolicy.OnSuccess, ct);
        });

    public Task<Result<StoredFileResponse>> DownloadAsync(Guid id, CancellationToken ct) =>
        OperationLog.RunAsync<StoredFileResponse>(logger, clock, "DownloadDataExport", async () =>
        {
            if (Owner is not { } userId || await exports.GetAsync(id, ct) is not { } export || export.UserId != userId)
                return DataExportErrors.NotFound;
            if (export.DownloadError(clock.GetUtcNow().UtcDateTime) is { } error) return error;

            var target = new StoredFileReadTarget(export.FileId!.Value, id);
            try
            {
                var result = await files.OpenAsync(DataExportFileUseContributor.Use, target, StoredFileVariant.Content, ct);
                if (result.IsSuccess)
                    return result.Value with
                    {
                        Content = new DataExportStream(result.Value.Content, token => access.CanReadAsync(target, token)),
                    };
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or HttpRequestException or TimeoutException)
            {
                ct.ThrowIfCancellationRequested();
            }

            // La baja o el vencimiento pueden haber ganado mientras el almacenamiento abría el archivo.
            var current = await exports.GetAsync(id, ct);
            if (current is null || current.UserId != userId) return DataExportErrors.NotFound;
            if (current.DownloadError(clock.GetUtcNow().UtcDateTime) is { } reason) return reason;
            return await access.CanReadAsync(target, ct) ? DataExportErrors.StorageUnavailable : DataExportErrors.NotFound;
        });
}
