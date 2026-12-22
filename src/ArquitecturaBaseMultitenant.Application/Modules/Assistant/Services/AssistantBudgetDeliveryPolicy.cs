using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Models.Messaging;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Domain.Messaging;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;

internal sealed class AssistantBudgetDeliveryPolicy(IAssistantBudgetAlertRepository alerts, AssistantBudgetAlertNoticeBuilder notices,
    TimeProvider clock) : IEmailDispatchPolicy, IOutboxDeliveryObserver, IOutboxRetentionParticipant
{
    internal const string PolicyKey = "assistant.budget";
    string IEmailDispatchPolicy.Key => PolicyKey;
    string IOutboxDeliveryObserver.Key => OutboxChannel.Email;
    public bool ObservesSettlements => true;

    public async Task<bool> AllowsAsync(Guid messageId, Guid? organizationId, string destination, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(destination) || await alerts.DispatchAsync(messageId, destination, ct) is not { } row
            || row.Month.Scope == AssistantBudgetScope.Personal && organizationId is not null
            || row.Month.Scope == AssistantBudgetScope.Business && organizationId != row.Month.OrganizationId
            || (row.Alert.Funding == AssistantKeyFunding.OwnKey) != row.UserId.HasValue) return false;
        return await notices.IsActiveAsync(row.Alert, row.Month, clock.GetUtcNow().UtcDateTime, ct)
            && await notices.StillEligibleAsync(row.Alert.OrganizationId, row.UserId, destination, ct);
    }

    public Task RecordAcceptedAsync(Guid messageId, OutboxDeliveryReceipt receipt, DateTime acceptedAtUtc, CancellationToken ct) =>
        Task.CompletedTask;

    public Task RecordExpiredAsync(Guid messageId, DateTime expiredAtUtc, CancellationToken ct) =>
        RecordSettlementAsync(messageId, ct);

    public Task RecordSettlementAsync(Guid messageId, CancellationToken ct) => alerts.SettleAsync([messageId], ct);

    public Task<IReadOnlyList<OutboxRetentionOrganization>> ResolveOrganizationsAsync(IReadOnlyList<OutboxRetentionItem> batch,
        CancellationToken ct) => Task.FromResult<IReadOnlyList<OutboxRetentionOrganization>>([]);

    public Task ConsolidateGlobalAsync(IReadOnlyList<OutboxRetentionItem> batch, CancellationToken ct) =>
        alerts.SettleAsync([.. batch.Where(item => item.Channel == OutboxChannel.Email).Select(item => item.Id)], ct);

    public Task ConsolidateOrganizationAsync(Guid organizationId, IReadOnlyList<OutboxRetentionItem> batch, CancellationToken ct) =>
        Task.CompletedTask;
}
