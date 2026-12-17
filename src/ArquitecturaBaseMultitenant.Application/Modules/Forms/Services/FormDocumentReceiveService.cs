using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Application.Services.Files;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

internal sealed class FormDocumentReceiveService(IFormDocumentRepository documents, StoredFileWriter files, IUnitOfWork unitOfWork,
    FormDocumentReadingPolicy reading, ITenantContext tenant, IMessageQueue queue, FormDocumentNoticeIssuer liveNotices,
    TimeProvider clock, ILogger<FormDocumentReceiveService> logger)
    : IFormDocumentReceiveService
{
    public Task<bool> HasReceiptAsync(Guid sourceMessageId, CancellationToken ct) =>
        OperationLog.RunValueAsync(logger, clock, "FormDocumentHasReceipt", async () =>
            tenant.TenantKind == TenantKind.Business && await documents.FindReceiptAsync(sourceMessageId, ct) is not null);

    public Task<Result<StructuredDocumentReceipt>> ReceiveAsync(StructuredIncomingDocument incoming, CancellationToken ct) =>
        OperationLog.RunAsync<StructuredDocumentReceipt>(logger, clock, "FormDocumentReceive", async () =>
        {
            if (tenant.TenantKind != TenantKind.Business || !await reading.FormModuleEnabledAsync(ct))
                return FormDocumentErrors.NotFound;
            if (incoming.ChannelId is not null && await reading.FindCandidatesAsync(incoming.Sender, ct) is not { Count: > 0 })
                return new StructuredDocumentReceipt(Guid.Empty);
            return await unitOfWork.ExecuteInTransactionAsync<Result<StructuredDocumentReceipt>>(async token =>
            {
                await documents.LockSourceAsync(incoming.MessageId, token);
                if (await documents.FindReceiptAsync(incoming.MessageId, token) is { } existing)
                    return new StructuredDocumentReceipt(existing);
                var inbox = incoming.Inbox switch
                {
                    StructuredConversationInbox.Customers => FormDocumentInbox.Customers,
                    StructuredConversationInbox.Internal => FormDocumentInbox.Internal,
                    _ => throw new InvalidOperationException("Unknown document inbox."),
                };
                var document = FormDocument.Receive(incoming.FileId, incoming.MessageId, incoming.ConversationId, inbox,
                    incoming.Sender.UserId, incoming.Sender.ContactId, incoming.ReceivedAtUtc, companyId: incoming.CompanyId);
                if (!await files.TryRetainAsync(document.FileId, FormDocument.FileUse, document.Id, token))
                    return FormDocumentErrors.NotFound;
                documents.Add(document);
                liveNotices.Add();
                if (incoming.ChannelId is { } channelId)
                    await queue.SendAsync(new ReadFormDocument(tenant.RequiredTenantId, document.Id, channelId), token);
                return new StructuredDocumentReceipt(document.Id);
            }, CommitPolicy.OnSuccess, ct);
        });
}
