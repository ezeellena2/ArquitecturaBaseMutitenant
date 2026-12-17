using ArquitecturaBaseMultitenant.Application.Common;
using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Security;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

internal sealed class WhatsAppFormDocumentService(ITenantContext tenant, WhatsAppFormDocumentSource source, IStructuredDocumentSink documents,
    IWhatsAppDocumentCaseService cases, IWhatsAppConversationAuthoringService authoring, TimeProvider clock,
    IExclusiveSlots slots, ILogger<WhatsAppFormDocumentService> logger) : IWhatsAppFormDocumentService
{
    public Task<Result> ConsumeAsync(PrepareWhatsAppFormDocument message, CancellationToken ct) =>
        OperationLog.RunAsync(logger, clock, "ReceiveWhatsAppFormDocument", async () =>
        {
            if (tenant.TenantKind != TenantKind.Business || message.TenantId is not { } organizationId || tenant.TenantId != organizationId
                || await source.FindAsync(message.ChatId, message.MessageId, ct) is not { } incoming) return Result.Success();

            await using var slot = await slots.TakeForDeliveryAsync("whatsapp-form-document", message.MessageId, ct);
            using var lease = CancellationTokenSource.CreateLinkedTokenSource(ct, slot.LeaseLost);
            var workCt = lease.Token;
            if (await documents.HasReceiptAsync(incoming.MessageId, workCt)) return Result.Success();
            if (await authoring.TryApplyDocumentAsync(incoming, workCt)) return Result.Success();
            var applied = await cases.TryApplyAsync(incoming, workCt);
            if (applied.IsFailure) return Result.Failure(applied.Error);
            if (applied.Value) return Result.Success();
            var result = await documents.ReceiveAsync(incoming, workCt);
            return result.IsSuccess ? Result.Success() : Result.Failure(result.Error);
        });

}
