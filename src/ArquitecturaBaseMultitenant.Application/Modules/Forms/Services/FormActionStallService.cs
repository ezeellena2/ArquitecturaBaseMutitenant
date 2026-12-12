using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

internal sealed class FormActionStallService(
    IFormActionRepository actions,
    IFormRecordRepository records,
    IStructuredRecordActionChannel channel,
    FormActionStallNotifier notifier,
    FormActionModuleGuard module,
    IUnitOfWork unitOfWork,
    ITenantContext tenant,
    TimeProvider clock,
    ILogger<FormActionStallService> logger) : IFormActionStallService
{
    public Task<Result> ConsumeAsync(NotifyStalledFormAction message, CancellationToken ct) =>
        OperationLog.RunAsync(logger, clock, nameof(NotifyStalledFormAction), () => SendAsync(message, ct));

    private async Task<Result> SendAsync(NotifyStalledFormAction message, CancellationToken ct)
    {
        if (message.TenantId is not { } tenantId || tenantId != tenant.TenantId
            || !await module.IsEnabledAsync(ct)
            || await actions.FindAsync(message.ExecutionId, ct) is not { StallNoticedAtUtc: null } action
            || !await IsUnresolvedAsync(action, ct)
            || await records.FindAsync(action.RecordId, ct) is not { SupersededAtUtc: null, VoidedAtUtc: null } record)
            return Result.Success();

        var notice = await PrepareAsync(action.Id, record, ct);
        return await unitOfWork.ExecuteInTransactionAsync(async token =>
        {
            var currentRecord = await records.LockAsync(record.Id, token);
            var current = await actions.LockAsync(action.Id, token);
            if (currentRecord is not { SupersededAtUtc: null, VoidedAtUtc: null }
                || current is not { StallNoticedAtUtc: null } || !await IsUnresolvedAsync(current, token)
                || !await module.IsEnabledAsync(token))
                return Result.Success();

            if (notice is not null && FormActionStallNotifier.Recipient(currentRecord) == notice.Recipient)
            {
                // SendAsync solo participa del outbox transaccional; fallar acá deja el aviso para la próxima entrega.
                var queued = await channel.SendAsync(notice, token);
                if (queued.IsFailure && queued.Error.Code is not (StructuredActionErrors.WindowClosedCode or StructuredActionErrors.NoConversationCode))
                    throw new InvalidOperationException("The form stall notice was not queued.");
            }
            current.MarkStallNoticed(clock.GetUtcNow().UtcDateTime);
            return Result.Success();
        }, CommitPolicy.OnSuccess, ct);
    }

    private async Task<bool> IsUnresolvedAsync(FormActionExecution action, CancellationToken ct) =>
        action.Unresolved || await actions.HasUnresolvedRecipientsAsync(action.Id, ct);

    private async Task<StructuredActionMessage?> PrepareAsync(Guid executionId, FormRecord record,
        CancellationToken ct)
    {
        if (FormActionStallNotifier.Recipient(record) is not { } recipient) return null;
        var reach = await channel.GetReachAsync(recipient, ct);
        return reach.HasChat && reach.WindowOpenUntilUtc > clock.GetUtcNow().UtcDateTime
            ? await notifier.BuildAsync(executionId, record, recipient, reach.AccountCulture, ct)
            : null;
    }
}
