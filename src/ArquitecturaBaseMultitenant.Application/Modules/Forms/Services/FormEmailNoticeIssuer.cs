using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Common.Formatting;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Models.Messaging;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Configuration;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Messaging;
using Microsoft.Extensions.Options;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

internal sealed class FormEmailNoticeIssuer(IEmailTemplateRenderer renderer, IOutbox outbox, IOutboxValidityPolicy validity,
    IFormRecordDocumentRepository documents, IOptions<FormsOptions> options, TimeProvider clock, FormActionPlanBuilder plan)
{
    internal async Task<(EmailMessage? Email, string? Failure)> PrepareAsync(FormActionContext action, FormRuleMessage message,
        FormEmailTarget target, EmailNoticeHeader header, DisplayFormatContext culture, CancellationToken ct)
    {
        if (target.Address is not { } address) return (null, target.FailureCode ?? "NoEmail");
        var hasLocation = message.UsesLocation(action.Action.Text);
        if (hasLocation && !options.Value.EnableDocumentNotices) return (null, "NoAnswer");
        var locationAccount = hasLocation ? action.Record.LocationAccountId : null;
        EmailAttachment? attachment = null;
        if (action.Action.AttachPdf == true)
        {
            if (!options.Value.EnableDocumentNotices
                || await documents.FindAttachmentAsync(action.Execution, culture.Profile.TranslationOrder, ct) is not { } pdf)
                return (null, FormActionRetryGuard.NoPdfCode);
            attachment = new EmailAttachment(pdf.FileId, FormPdfFieldsPolicy.FileName(message.DisplayNumber), FileMediaTypes.Pdf);
            locationAccount ??= pdf.LocationAccountId;
        }

        var subject = message.FormName + " · " + message.DisplayNumber;
        var text = message.Render(action.Action.Text ?? string.Empty);
        var notice = new EmailNotice(subject, subject, text.Split('\n', StringSplitOptions.TrimEntries)) { Header = header };
        var rendered = await renderer.RenderNoticeAsync(address, notice, culture.Profile, ct);
        return (rendered with
        {
            Attachments = attachment is null ? null : [attachment],
            NoticeLocation = hasLocation || locationAccount.HasValue ? new EmailNoticeLocation(action.Record.Id, locationAccount) : null,
            NoticeRecordId = action.Record.Id,
            NoticeRole = action.Action.EmailRecipient?.RoleId is { } roleId && target.UserId is { } userId
                ? new EmailNoticeRole(roleId, userId) : null,
        }, null);
    }

    internal async Task<Guid> EnqueueAsync(EmailMessage message, Guid? userId, CancellationToken ct)
    {
        var expires = await validity.ResolveDeadlineUtcAsync(OutboxValidityCategory.AccountNoticesAndAlerts, clock.GetUtcNow().UtcDateTime, ct);
        return outbox.Enqueue(OutboxChannel.Email, JsonSerializer.Serialize(message), userId,
            new OutboxEnqueueOptions(message.To, OutboxPriority.Notice, expires));
    }

    internal Task EnqueueStallAsync(Guid executionId, CancellationToken ct) =>
        plan.EnqueueAsync(new FormActionReadyRow(executionId, FormActionExecutionState.Failed), ct);
}
