using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Services.Files;
using ArquitecturaBaseMultitenant.Domain.Auditing;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Services;

/// <summary>Comparte el bloqueo de la bandeja con la proyección y la limpieza. La visibilidad se decide antes de mirar la versión.</summary>
internal sealed class HelpdeskDeletionService(HelpdeskAccessGuard access, IHelpdeskRetentionRepository requests,
    IHelpdeskRequestReader reader, StoredFileWriter files, HelpdeskLiveNoticeIssuer notices,
    IAuditLog audit, IUnitOfWork unitOfWork, TimeProvider clock, ILogger<HelpdeskDeletionService> logger) : IHelpdeskDeletionService
{
    public Task<Result> DeleteAsync(Guid requestId, uint version, CancellationToken ct) =>
        OperationLog.RunAsync(logger, clock, "HelpdeskDelete", async () =>
        {
            var initial = await access.CheckMemberAsync(ct);
            if (initial.IsFailure) return initial.Error;
            return await unitOfWork.ExecuteInTransactionAsync<Result>(async token =>
            {
                var rows = await requests.LockAsync([requestId], lockRequests: true, token);
                var current = await access.CheckMemberAsync(token);
                if (current.IsFailure) return current.Error;
                if (!initial.Value.SamePeriod(current.Value) || rows.Length != 1) return HelpdeskRequestErrors.NotFound;
                var row = rows[0];
                var scope = row.GetScope();
                if (!current.Value.Policy.CanRead(scope)) return HelpdeskRequestErrors.NotFound;
                if (!current.Value.Policy.IsOwn(scope) && !current.Value.CanDelete) return HelpdeskAccessGuard.Forbidden;
                if (row.Version != version || await reader.ConversationAsync(requestId, current.Value, token) is not { } state
                    || !state.CanDelete(current.Value)) return RequestErrors.ConcurrencyConflict;

                await requests.WithdrawAsync([requestId], token);
                var linked = await requests.DeleteAsync(rows, token);
                if (linked.Length > 0) await files.ReleaseAsync(linked, token);
                // Solo quién, cuándo y cuál: ni el contenido ni la privacidad quedan en el historial.
                if (!current.Value.Policy.IsOwn(scope))
                    audit.Record(AuditAction.Deleted, nameof(HelpdeskRequest), requestId, new Dictionary<string, object?>());
                await notices.ChangedAsync(row, token);
                return Result.Success();
            }, CommitPolicy.OnSuccess, ct);
        });
}
