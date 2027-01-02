using ArquitecturaBaseMultitenant.Application.Common.Formatting;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Security;
using ArquitecturaBaseMultitenant.Application.Models.Messaging;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Application.Services.Branding;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

/// <summary>Ejecuta la acción de correo de una regla: resuelve a quién, arma el mensaje y lo deja en la cola con la transacción.</summary>
internal sealed class FormEmailActionNotifier(FormEmailRecipientBuilder targets, IFormActionRecipientRepository recipients,
    FormRuleMessageBuilder messages, OrganizationLetterheadBuilder branding, FormEmailNoticeIssuer issuer,
    DisplayFormatter formatting, IPayloadProtector protector, FormPdfPrivacyGuard privacy)
    : IFormActionEffect, IFormActionRecipientRetryChannel
{
    public FormRuleActionKind Kind => FormRuleActionKind.SendEmail;
    public FormActionRecipientChannel Channel => FormActionRecipientChannel.Email;

    public async Task<IFormPreparedAction> PrepareAsync(FormActionContext context, CancellationToken ct)
    {
        var (destinations, failure) = await targets.BuildAsync(context, ct);
        if (failure is not null) return new Prepared(this, context, [], failure, false);
        var organization = await branding.BuildEmailHeaderAsync(ct);
        var planned = new List<PreparedEmail>(destinations.Count);
        var needsFence = false;
        foreach (var group in destinations.GroupBy(target => (target.Culture, target.TimeZoneId)))
        {
            var culture = await formatting.CreateAsync(group.Key.Culture, group.Key.TimeZoneId, ct);
            if (await messages.BuildAsync(context, culture, ct) is not { } message)
                return new Prepared(this, context, [], null, false);
            needsFence |= message.UsesLocation(context.Action.Text);
            foreach (var destination in group)
            {
                var (email, issue) = await issuer.PrepareAsync(context, message, destination, organization, culture, ct);
                planned.Add(new PreparedEmail(destination, email, issue));
            }
        }
        return new Prepared(this, context, planned, null, needsFence);
    }

    public Task<IFormPreparedAction> ReconcileAsync(FormActionContext context, CancellationToken ct) =>
        Task.FromResult<IFormPreparedAction>(new Reconciled(recipients));

    public Task<FormActionRecipientDeliveryRow> ReadDeliveryAsync(FormActionRecipient recipient, CancellationToken ct) =>
        recipients.ReadEmailDeliveryAsync(recipient, ct);

    public Task<bool> LockRetryAsync(FormRecord record, CancellationToken ct) =>
        privacy.LockAllowsAsync(record.LocationAccountId, ct);

    public async Task<Result<Guid>> EnqueueRetryAsync(FormActionContext context, FormActionRecipient recipient, CancellationToken ct)
    {
        var (destinations, _) = await targets.BuildAsync(context, ct);
        var target = destinations.SingleOrDefault(destination => destination.Kind == recipient.Kind
            && destination.UserId == recipient.UserId && destination.ContactId == recipient.ContactId);
        if (target is null || target.Address is null) return FormActionExecutionErrors.NotRetryable;

        var culture = await formatting.CreateAsync(target.Culture, target.TimeZoneId, ct);
        if (await messages.BuildAsync(context, culture, ct) is not { } message)
            return FormActionExecutionErrors.NotRetryable;
        var (prepared, _) = await issuer.PrepareAsync(context, message, target, await branding.BuildEmailHeaderAsync(ct), culture, ct);
        if (prepared is null) return FormActionExecutionErrors.NotRetryable;
        recipient.ReplaceAddress(protector.Protect(prepared.To));
        recipient.SetLocationAccount(prepared.NoticeLocation?.LocationAccountId);
        return await issuer.EnqueueAsync(prepared, target.UserId, ct);
    }

    private async Task<FormActionOutcome> QueueAsync(FormActionContext context, IReadOnlyList<PreparedEmail> planned, CancellationToken ct)
    {
        var roleId = context.Action.EmailRecipient?.RoleId;
        var memberIds = planned.Select(item => item.Target.UserId).OfType<Guid>().ToArray();
        var available = await targets.RefreshMembersAsync(memberIds, roleId, ct);
        var unresolved = false;
        var anyApplicable = false;
        foreach (var item in planned)
        {
            var target = item.Target;
            var member = target.UserId is { } id ? available.GetValueOrDefault(id) : null;
            var canSend = target.UserId is null || member is not null;
            var address = target.UserId is null ? target.Address : member?.Address;
            var protectedAddress = address is null ? null : protector.Protect(address);
            var recipient = FormActionRecipient.Create(context.Execution.Id, target.Kind, FormActionRecipientChannel.Email,
                target.UserId, target.ContactId, protectedAddress);
            if (!canSend)
                recipient.UpdateDelivery(FormActionRecipientState.NotApplicable, FormActionRoleGuard.RecipientFailure(roleId));
            else if (item.Email is { } message && address is not null)
            {
                recipient.SetOutboxMessage(await issuer.EnqueueAsync(message with { To = address }, target.UserId, ct));
                recipient.SetLocationAccount(message.NoticeLocation?.LocationAccountId);
            }
            else
            {
                recipient.UpdateDelivery(FormActionRecipientState.Failed, item.Failure ?? "NoEmail");
                unresolved = true;
            }
            recipients.Add(recipient);
            anyApplicable |= canSend;
        }
        if (unresolved) await issuer.EnqueueStallAsync(context.Execution.Id, ct);
        return anyApplicable ? FormActionOutcome.Done : FormActionOutcome.NotApplicable;
    }

    private sealed class Prepared(FormEmailActionNotifier owner, FormActionContext context, IReadOnlyList<PreparedEmail> emails,
        string? failure, bool needsFence) : IFormPreparedAction
    {
        private bool _allows = true;

        public async Task LockAsync(CancellationToken ct)
        {
            if (needsFence) _allows = await owner.CanUseLocationAsync(context.Record.LocationAccountId, ct);
        }

        public Task<FormActionOutcome> ApplyAsync(FormRecord record, FormActionExecution execution, CancellationToken ct) =>
            !_allows ? Task.FromResult(FormActionOutcome.NotApplicable)
                : failure is not null ? Task.FromResult(new FormActionOutcome(FormActionExecutionState.Failed, failure))
                : owner.QueueAsync(new FormActionContext(execution, record, context.Action), emails, ct);
    }

    private Task<bool> CanUseLocationAsync(Guid? userId, CancellationToken ct) => privacy.LockAllowsAsync(userId, ct);

    private sealed class Reconciled(IFormActionRecipientRepository recipients) : IFormPreparedAction
    {
        public async Task<FormActionOutcome> ApplyAsync(FormRecord record, FormActionExecution execution, CancellationToken ct) =>
            await recipients.HasRecipientsAsync(execution.Id, ct) ? FormActionOutcome.Done : FormActionOutcome.NotApplicable;
    }

    private sealed record PreparedEmail(FormEmailTarget Target, EmailMessage? Email, string? Failure)
    {
        public override string ToString() => nameof(PreparedEmail);
    }
}
