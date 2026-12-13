using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Common;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

internal sealed class FormDocumentReclassificationService(IFormDocumentRepository documents, IStructuredInboxAccess inboxes,
    FormDocumentReadingPolicy reading, IMessageQueue queue, IUnitOfWork transactions, TimeProvider clock,
    ILogger<FormDocumentReclassificationService> logger) : IFormDocumentReclassificationService
{
    public Task<Result<VersionResponse>> ReclassifyAsync(Guid id, Guid formId, uint version, CancellationToken ct) =>
        OperationLog.RunAsync<VersionResponse>(logger, clock, "FormDocumentReclassify", async () =>
        {
            if (id == Guid.Empty || formId == Guid.Empty) return FormDocumentErrors.NotFound;
            var changed = await transactions.ExecuteInTransactionAsync<Result<FormDocument>>(async token =>
            {
                if (await documents.GetForUpdateAsync(id, token) is not { } document) return FormDocumentErrors.NotFound;
                var inbox = document.Inbox == FormDocumentInbox.Internal ? StructuredConversationInbox.Internal : StructuredConversationInbox.Customers;
                if (!await inboxes.CanAttendAsync(inbox, token)) return FormDocumentErrors.InboxForbidden;
                if (version != document.Version) return RequestErrors.ConcurrencyConflict;
                if (FormDocumentReadingWriter.ReadClassification(document.Read) is not { } read ||
                    string.IsNullOrWhiteSpace(read.ReadText)) return FormDocumentErrors.ReadingUnavailable;
                if (await reading.FindReclassificationOriginAsync(document, token) is not { } origin ||
                    await reading.FindCandidateAsync(formId, origin.Sender, token) is not { } target)
                    return FormDocumentErrors.NotFound;

                var limits = await reading.EffectiveLimitsAsync(token);
                var operationId = document.PlanReclassification(clock.GetUtcNow().UtcDateTime, limits);
                if (operationId.IsFailure) return operationId.Error;
                await queue.SendAsync(new ExtractFormDocument(document.TenantId, document.Id, origin.ChannelId, operationId.Value)
                {
                    TargetDefinitionId = target.Model.DefinitionId,
                    TargetVersionId = target.Model.VersionId,
                }, token);
                return document;
            }, CommitPolicy.OnSuccess, ct);
            return VersionResponse.Of(changed);
        });
}
