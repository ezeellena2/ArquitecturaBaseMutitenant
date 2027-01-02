using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Common.Validation;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Notifications;
using ArquitecturaBaseMultitenant.Domain.Notifications;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.Users;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Services.Notifications;

/// <summary>Consulta, guarda y limpia las novedades. La persona sale de la sesión y cada lectura revisa lo que puede ver ahora.</summary>
internal sealed class NoticeHistoryService(NoticeHistoryBuilder history, NotificationReadWriter writer, INoticeEntryCleanupRepository cleanup,
    ICurrentUser currentUser, IRequestValidator validator, IUnitOfWork unitOfWork, TimeProvider clock, ILogger<NoticeHistoryService> logger)
    : INoticeHistoryService
{
    internal const int CleanupBatchSize = 1000;

    public Task<Result<NoticeEntryListResponse>> ListAsync(ListNoticeEntriesRequest request, CancellationToken cancellationToken) =>
        OperationLog.RunAsync<NoticeEntryListResponse>(logger, clock, "ListNoticeEntries", async () =>
        {
            ArgumentNullException.ThrowIfNull(request);
            if (UserId is not { } userId) return AccessErrors.Wrong;
            if (await validator.ValidateAsync(request, cancellationToken) is { } invalid) return invalid;
            return await history.ListAsync(userId, request, logger, cancellationToken);
        });

    public Task<Result<NoticeEntryResponse>> GetAsync(string id, CancellationToken cancellationToken) =>
        OperationLog.RunAsync<NoticeEntryResponse>(logger, clock, "GetNoticeEntry", async () =>
        {
            if (UserId is not { } userId) return AccessErrors.Wrong;
            return await history.FindAsync(userId, id, cancellationToken) is { } found ? found.Entry : NoticeEntryErrors.NotFound;
        });

    public Task<Result> SetSavedAsync(string id, bool saved, CancellationToken cancellationToken) =>
        OperationLog.RunAsync(logger, clock, "SaveNoticeEntry", async () =>
        {
            if (UserId is not { } userId) return AccessErrors.Wrong;
            if (await history.FindAsync(userId, id, cancellationToken) is not { } found) return NoticeEntryErrors.NotFound;
            return await unitOfWork.ExecuteInTransactionAsync(async ct =>
                await writer.ChangeEntryAsync(userId, found.PeriodId, found.EntryId, (entry, nowUtc) => entry.SetSaved(saved, nowUtc), ct)
                    ? Result.Success() : NoticeEntryErrors.NotFound, CommitPolicy.OnSuccess, cancellationToken);
        });

    public Task<Result<IReadOnlyList<Guid>>> ListOrganizationsWithExpiredAsync(CancellationToken cancellationToken) =>
        OperationLog.RunAsync(logger, clock, "ListOrganizationsWithExpiredNotices", async () =>
            Result.Success(await cleanup.ListOrganizationIdsWithExpiredAsync(clock.GetUtcNow().UtcDateTime, cancellationToken)));

    public Task<Result<int>> CleanupExpiredAsync(CancellationToken cancellationToken) =>
        OperationLog.RunAsync(logger, clock, "CleanupNoticeEntries", () =>
            unitOfWork.ExecuteInTransactionAsync(async ct => Result.Success(
                await cleanup.DeleteExpiredAsync(clock.GetUtcNow().UtcDateTime, CleanupBatchSize, ct)),
                CommitPolicy.OnSuccess, cancellationToken));

    private Guid? UserId => currentUser is { Access: Access.Business, UserId: { } id } && id != Guid.Empty ? id : null;
}
