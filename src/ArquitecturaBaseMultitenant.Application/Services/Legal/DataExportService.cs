using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Common.Validation;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Files;
using ArquitecturaBaseMultitenant.Application.Models.Legal;
using ArquitecturaBaseMultitenant.Application.Services.Identity;
using ArquitecturaBaseMultitenant.Domain.Legal;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Users;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Services.Legal;

/// <summary>El mismo pedido sirve desde ambos accesos. La cuenta y el correo se comprueban bajo el bloqueo de identidad.</summary>
internal sealed class DataExportService(ICurrentUser user, ILoginMethodRepository methods, IUserRepository users,
    IDataExportRepository exports, DataExportNotifier notifier, IMessageQueue queue, IStoredFileService files,
    DataExportFileUseContributor access, IRequestValidator validator,
    IUnitOfWork unitOfWork, TimeProvider clock, ILogger<DataExportService> logger) : IDataExportService
{
    private Guid? Owner => user.Access is Access.Business or Access.Consumer && user.IntegrationCredentialId is null
        ? user.UserId : null;

    public Task<Result<DataExportResponse>> RequestAsync(RequestDataExportRequest request, CancellationToken ct) =>
        OperationLog.RunAsync<DataExportResponse>(logger, clock, "RequestDataExport", async () =>
        {
            if (await validator.ValidateAsync(request, ct) is { } invalid) return invalid;
            var confirmed = EmailInput.Parse(request.ConfirmedEmail, "confirmedEmail");
            if (confirmed.IsFailure) return confirmed.Error;
            if (Owner is not { } userId) return DataExportErrors.AccountUnavailable;
            return await unitOfWork.ExecuteInTransactionAsync<Result<DataExportResponse>>(async innerCt =>
            {
                await methods.LockUserAsync(userId, innerCt);
                if (await users.GetByIdAsync(userId, innerCt) is not { Status: UserStatus.Active, IsPlatformOperator: false })
                    return DataExportErrors.AccountUnavailable;
                var recipient = await notifier.FindRecipientAsync(userId, innerCt);
                if (recipient is null) return DataExportErrors.EmailRequired;
                if (LoginMethodNotifier.Contact(recipient) != confirmed.Value.Value) return DataExportErrors.EmailChanged;
                var key = notifier.RecipientKey(recipient);
                var export = await exports.PendingAsync(userId, innerCt);
                if (export is null)
                {
                    export = DataExport.Request(userId, key, clock.GetUtcNow().UtcDateTime);
                    exports.Add(export);
                    await queue.SendAsync(new PrepareDataExport(export.Id), innerCt);
                }
                else if (export.RecipientKey != key)
                {
                    // Un cambio de prioridad nunca redirige un pedido en curso. Solo se reemplaza un destino revocado.
                    var previous = await notifier.FindConfirmedAsync(export, innerCt);
                    if (previous is null)
                    {
                        var pending = await exports.GetForUpdateAsync(export.Id, innerCt);
                        if (pending is null || !pending.TryReconfirm(key)) return DataExportErrors.EmailChanged;
                    }
                    else if (LoginMethodNotifier.Contact(previous) != confirmed.Value.Value)
                        return DataExportErrors.EmailChanged;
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
