using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Application.Services.Files;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Services;

/// <summary>Retira primero de Plataforma. Solo libera archivos si al volver a bloquear sigue vencido y sin proyección.</summary>
internal sealed class HelpdeskRetentionBatchService(IHelpdeskSettingsReader settings, IHelpdeskRetentionRepository requests,
    IHelpdeskVideoCleanupRepository videos, IHelpdeskChatRepository drafts, StoredFileWriter files, IUnitOfWork unitOfWork,
    TimeProvider clock, ILogger<HelpdeskRetentionBatchService> logger)
    : IHelpdeskRetentionBatchService
{
    public Task<Result<Guid[]>> VideoOwnersAsync(DateTime cutoffUtc, Guid after, int take, CancellationToken ct) =>
        OperationLog.RunAsync<Guid[]>(logger, clock, "HelpdeskVideoOwners", async () =>
            await videos.ExpiredOrganizationsAsync(cutoffUtc, after, take, ct));

    public Task<Result<int>> DeleteChatStepsAsync(DateTime nowUtc, int take, CancellationToken ct) =>
        OperationLog.RunAsync<int>(logger, clock, "HelpdeskChatExpire", () =>
            unitOfWork.ExecuteInTransactionAsync<Result<int>>(async token =>
                await drafts.RemoveExpiredAsync(nowUtc, take, token), CommitPolicy.OnSuccess, ct));

    public Task<Result<int>> DeleteVideosAsync(DateTime cutoffUtc, int take, CancellationToken ct) =>
        OperationLog.RunAsync<int>(logger, clock, "HelpdeskVideoDelete", () =>
            unitOfWork.ExecuteInTransactionAsync<Result<int>>(async token =>
            {
                var removed = await videos.RemoveExpiredAsync(cutoffUtc, take, token);
                if (removed.FileIds.Length != 0) await files.ReleaseAsync(removed.FileIds, token);
                return removed.Removed;
            }, CommitPolicy.OnSuccess, ct));

    public Task<Result<Guid[]>> WithdrawAsync(Guid[] ids, bool reconciled, CancellationToken ct) =>
        OperationLog.RunAsync<Guid[]>(logger, clock, "HelpdeskRetentionWithdraw", () =>
            unitOfWork.ExecuteInTransactionAsync<Result<Guid[]>>(async token =>
            {
                var rows = await requests.LockAsync(ids, lockRequests: false, token);
                var current = await WindowAsync(reconciled, token);
                var unsettled = await requests.UnsettledAsync(ids, token);
                var due = rows.Where(row => current.Expired(row)
                    && (row.LastChangedAtUtc <= current.InactiveBeforeUtc || !unsettled.Contains(row.Id)))
                    .Select(row => row.Id).ToArray();
                await requests.WithdrawAsync(due, token);
                return due;
            }, CommitPolicy.OnSuccess, ct));

    public Task<Result<Guid[]>> DeleteAsync(Guid[] ids, bool reconciled, CancellationToken ct) =>
        OperationLog.RunAsync<Guid[]>(logger, clock, "HelpdeskRetentionDelete", () =>
            unitOfWork.ExecuteInTransactionAsync<Result<Guid[]>>(async token =>
            {
                var rows = await requests.LockAsync(ids, lockRequests: true, token);
                var current = await WindowAsync(reconciled, token);
                var published = await requests.PublishedAsync(ids, token);
                var unsettled = await requests.UnsettledAsync(ids, token);
                var due = rows.Where(row => current.Expired(row) && !published.Contains(row.Id)
                    && (row.LastChangedAtUtc <= current.InactiveBeforeUtc || !unsettled.Contains(row.Id))).ToArray();
                var linked = await requests.DeleteAsync(due, token);
                if (linked.Length != 0) await files.ReleaseAsync(linked, token);
                return due.Select(row => row.Id).ToArray();
            }, CommitPolicy.OnSuccess, ct));

    private async Task<HelpdeskRetentionWindow> WindowAsync(bool reconciled, CancellationToken ct) =>
        HelpdeskRetentionWindow.From(await settings.FindAsync(ct), clock.GetUtcNow().UtcDateTime, reconciled);
}
