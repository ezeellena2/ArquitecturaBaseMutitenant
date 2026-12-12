using System.Security.Cryptography;
using System.Text;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

internal sealed class FormWhatsAppActionNotifier(FormWhatsAppRecipientBuilder targets, FormActionRoleGuard roles,
    IFormActionRecipientRepository recipients, IStructuredRecordActionChannel channel, FormWhatsAppNoticeBuilder content, FormPdfPrivacyGuard privacy,
    FormActionPlanBuilder signals)
    : IFormActionRecipientRetryChannel
{
    public FormActionRecipientChannel Channel => FormActionRecipientChannel.WhatsApp;

    public Task<bool> LockRetryAsync(FormRecord candidate, CancellationToken ct) => privacy.LockAllowsAsync(candidate.LocationAccountId, ct);

    internal async Task<IFormPreparedAction> PrepareAsync(FormActionContext context, CancellationToken ct)
    {
        var (current, failure) = await targets.BuildAsync(context, ct);
        var items = new List<PreparedNotice>(current.Count);
        foreach (var group in current.GroupBy(target => (target.Culture, target.TimeZoneId)))
        {
            var message = await content.BuildAsync(context, group.Key.Culture, group.Key.TimeZoneId, ct);
            if (message is null) return new Prepared(this, context, [], null);
            foreach (var target in group)
            {
                var key = NoticeKey(context.Execution.Id, target.Recipient);
                items.Add(new PreparedNotice(target, message.Address(key, target.Recipient), message.Failure));
            }
        }
        return new Prepared(this, context, items, failure);
    }

    internal IFormPreparedAction Reconcile() => new Reconciled(recipients);

    public async Task<FormActionRecipientDeliveryRow> ReadDeliveryAsync(FormActionRecipient recipient, CancellationToken ct)
    {
        if (recipient.OutboxMessageId is { } id && (await channel.ReadStatesAsync([id], ct)).SingleOrDefault() is { } current)
            return Delivery(current);
        return new(recipient.State, recipient.FailureCode, null);
    }

    public async Task<Result<Guid>> EnqueueRetryAsync(FormActionContext context, FormActionRecipient recipient, CancellationToken ct)
    {
        if (recipient.UserId is { } user && await roles.RecipientFailureAsync(user, context.Action.RoleId, ct) is not null)
            return FormActionExecutionErrors.NotRetryable;
        var (current, _) = await targets.BuildAsync(context, ct);
        var target = current.SingleOrDefault(candidate => candidate.Recipient.UserId == recipient.UserId
            && candidate.Recipient.ContactId == recipient.ContactId);
        if (target is null || await content.BuildAsync(context, target.Culture, target.TimeZoneId, ct) is not { Failure: null } message)
            return FormActionExecutionErrors.NotRetryable;
        var sent = await channel.SendAsync(message.Address(Guid.CreateVersion7(), target.Recipient), ct);
        if (sent.IsFailure || sent.Value.OutboxMessageId is not { } outbox) return FormActionExecutionErrors.NotRetryable;
        recipient.SetLocationAccount(sent.Value.LocationAccountId);
        return outbox;
    }

    private async Task<FormActionOutcome> ApplyAsync(FormActionContext context, IReadOnlyList<PreparedNotice> plan, CancellationToken ct)
    {
        var needsNotice = false;
        var anyApplicable = false;
        foreach (var item in plan)
        {
            var target = item.Target.Recipient;
            var row = FormActionRecipient.Create(context.Execution.Id, target.UserId is null ? FormActionRecipientKind.Contact : FormActionRecipientKind.Member,
                Channel, target.UserId, target.ContactId);
            if (target.UserId is { } user && await roles.RecipientFailureAsync(user, context.Action.RoleId, ct) is { } membership)
                row.UpdateDelivery(FormActionRecipientState.NotApplicable, membership);
            else if (item.Failure is { } failure)
                row.UpdateDelivery(FormActionRecipientState.Failed, failure);
            else
                await SendAsync(context, item.Message, row, ct);
            recipients.Add(row);
            needsNotice |= row.State == FormActionRecipientState.Failed;
            anyApplicable |= row.State != FormActionRecipientState.NotApplicable;
        }
        if (needsNotice)
            await signals.EnqueueAsync(new FormActionReadyRow(context.Execution.Id, FormActionExecutionState.Failed), ct);
        return anyApplicable ? FormActionOutcome.Done : FormActionOutcome.NotApplicable;
    }

    private async Task SendAsync(FormActionContext context, StructuredActionMessage message, FormActionRecipient row, CancellationToken ct)
    {
        var result = await channel.SendAsync(message, ct);
        if (result.IsSuccess && result.Value.OutboxMessageId is { } outbox)
        {
            row.SetOutboxMessage(outbox);
            row.SetLocationAccount(result.Value.LocationAccountId);
            return;
        }
        var code = result.IsSuccess ? "SendFailed" : FailureCode(result.Error.Code);
        var state = context.Action.Kind == FormRuleActionKind.NotifySubmitter && code == "NoConversation"
            ? FormActionRecipientState.NotApplicable : FormActionRecipientState.Failed;
        row.UpdateDelivery(state, code);
    }

    internal static FormActionRecipientDeliveryRow Delivery(StructuredActionState state) => new(state.State switch
    {
        StructuredActionDeliveryState.Sent => FormActionRecipientState.Sent,
        StructuredActionDeliveryState.Delivered => FormActionRecipientState.Delivered,
        StructuredActionDeliveryState.Read => FormActionRecipientState.Read,
        StructuredActionDeliveryState.Failed => FormActionRecipientState.Failed,
        StructuredActionDeliveryState.Unconfirmed => FormActionRecipientState.Unconfirmed,
        _ => FormActionRecipientState.Pending,
    }, state.FailureCode is { } code ? FailureCode(code) : null, state.ReviewedAtUtc);

    private static string FailureCode(string code) => code switch
    {
        StructuredActionErrors.NoConversationCode => "NoConversation",
        StructuredActionErrors.WindowClosedCode or "WhatsApp.Send.WindowClosed" => "WindowClosed",
        StructuredActionErrors.TemplateUnavailableCode => "TemplateUnavailable",
        _ => "SendFailed",
    };

    private static Guid NoticeKey(Guid execution, StructuredRecipient target) => new(SHA256.HashData(Encoding.UTF8.GetBytes(
        $"form-whatsapp:{execution:N}:{target.Kind}:{target.UserId ?? target.ContactId:N}")).AsSpan(0, 16));

    private sealed class Prepared(FormWhatsAppActionNotifier owner, FormActionContext captured, IReadOnlyList<PreparedNotice> plan,
        string? error) : IFormPreparedAction
    {
        private bool _allows = true;

        public async Task LockAsync(CancellationToken ct)
        {
            if (plan.Any(item => item.Message.Location is not null))
                _allows = await owner.LockLocationAsync(captured.Record.LocationAccountId, ct);
        }

        public Task<FormActionOutcome> ApplyAsync(FormRecord record, FormActionExecution execution, CancellationToken ct) => !_allows
            ? Task.FromResult(FormActionOutcome.NotApplicable)
            : error is not null ? Task.FromResult(new FormActionOutcome(FormActionExecutionState.Failed, error))
            : owner.ApplyAsync(new FormActionContext(execution, record, captured.Action), plan, ct);
    }

    private Task<bool> LockLocationAsync(Guid? accountId, CancellationToken ct) => privacy.LockAllowsAsync(accountId, ct);

    private sealed class Reconciled(IFormActionRecipientRepository recipients) : IFormPreparedAction
    {
        public async Task<FormActionOutcome> ApplyAsync(FormRecord record, FormActionExecution execution, CancellationToken ct) =>
            await recipients.HasRecipientsAsync(execution.Id, ct) ? FormActionOutcome.Done : FormActionOutcome.NotApplicable;
    }

    private sealed record PreparedNotice(FormWhatsAppTarget Target, StructuredActionMessage Message, string? Failure);
}

internal sealed class FormWhatsAppActionIssuer(FormWhatsAppActionNotifier notifier, FormRuleActionKind kind) : IFormActionEffect
{
    public FormRuleActionKind Kind => kind;

    public Task<IFormPreparedAction> PrepareAsync(FormActionContext context, CancellationToken ct) => notifier.PrepareAsync(context, ct);

    public Task<IFormPreparedAction> ReconcileAsync(FormActionContext context, CancellationToken ct) => Task.FromResult(notifier.Reconcile());
}
