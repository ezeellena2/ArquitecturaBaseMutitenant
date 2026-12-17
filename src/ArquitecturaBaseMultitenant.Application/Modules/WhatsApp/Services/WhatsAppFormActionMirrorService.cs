using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Messaging;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Application.Services.Messaging;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

/// <summary>
/// El trabajo del turno de cada organización para copiar los avisos de las acciones a la conversación vinculada (ADR 0080):
/// reclama de a un aviso vencido y lo copia en una sola transacción, que también lo da por atendido. La copia es idempotente
/// (<c>HasLinkedCopyAsync</c>), así que un aviso que vuelve a vencer no se duplica.
/// </summary>
internal sealed class WhatsAppFormActionMirrorService(ITenantContext current, ITenantReader tenants, ITenantScope scope,
    IUnitOfWork unitOfWork, IWhatsAppFormActionReader records, IWhatsAppChatRepository chats, WhatsAppConversationLinkWriter links,
    OrganizationTurnIssuer issuer, TimeProvider clock, ILogger<WhatsAppFormActionMirrorService> logger) : IWhatsAppFormActionMirrorService
{
    public Task<Result> ConsumeAsync(CopyWhatsAppFormActionNotice message, CancellationToken ct) =>
        OperationLog.RunAsync(logger, clock, "CopyWhatsAppFormActionNotice", () => CopyAsync(message.TenantId, message.MessageId, ct));

    public Task<OrganizationTurnItem?> ClaimNextDueAsync(DateTime nowUtc, DateTime claimedUntilUtc, CancellationToken ct) =>
        OperationLog.RunQuietValueAsync(logger, clock, "ClaimWhatsAppFormActionNoticeCopy", async () =>
        {
            if (!OwnsScope()) return null;
            var claimed = await unitOfWork.ExecuteInTransactionAsync(async c => Result.Success(
                await chats.ClaimNextDueAsync(WhatsAppTurnItemKind.NoticeCopy, nowUtc, claimedUntilUtc, c)), CommitPolicy.OnSuccess, ct);
            return claimed.Value;
        });

    public Task<OrganizationTurnItemOutcome> ProcessAsync(CopyWhatsAppFormActionNotices turn, OrganizationTurnItem item,
        CancellationToken ct) =>
        OperationLog.RunQuietValueAsync(logger, clock, "CopyWhatsAppFormActionNotices", async () =>
        {
            if (Owns(turn)) await CopyAsync(turn.TenantId, item.Id, ct);
            return OrganizationTurnItemOutcome.Done;
        });

    public Task RecordRetryAsync(CopyWhatsAppFormActionNotices turn, OrganizationTurnItem item, DateTime? nextAttemptAtUtc,
        CancellationToken ct) =>
        OperationLog.RunQuietAsync(logger, clock, "RetryWhatsAppFormActionNoticeCopy", () => unitOfWork.ExecuteInTransactionAsync(async c =>
        {
            if (!Owns(turn) || await chats.GetMessageForUpdateAsync(item.Id, c) is not { } notice) return Result.Success();
            // Sin más esperas, la copia se abandona: el aviso sigue en la conversación de la organización.
            if (nextAttemptAtUtc is { } nextAtUtc) notice.ScheduleTurnRetry(nextAtUtc);
            else notice.CompleteTurnItem();
            return Result.Success();
        }, CommitPolicy.OnSuccess, ct));

    public Task<TimeSpan?> RequeueIfPendingAsync(CopyWhatsAppFormActionNotices turn, Guid turnId, Func<DateTime, TimeSpan> delayUntil, CancellationToken ct) =>
        OperationLog.RunValueAsync(logger, clock, "RequeueWhatsAppFormActionNoticeCopies", async () =>
        {
            await using var send = issuer.Begin<CopyWhatsAppFormActionNotices>();
            send.Settle(await unitOfWork.ExecuteInTransactionAsync(c => send.RequeueAsync(turn, turnId, delayUntil,
                async t => Owns(turn) ? await chats.FindNextDueAtUtcAsync(WhatsAppTurnItemKind.NoticeCopy, t) : null,
                (id, _) => turn with { TurnId = id }, c),
                CommitPolicy.OnSuccess, ct));
            return send.Delay;
        });

    public Task<Result> ResumeTurnAsync(CancellationToken ct) =>
        OperationLog.RunAsync(logger, clock, "ResumeWhatsAppFormActionNoticeCopies", async () =>
        {
            await using var send = issuer.Begin<CopyWhatsAppFormActionNotices>();
            return send.Settle(await unitOfWork.ExecuteInTransactionAsync(c => send.ResumeAsync(
                OwnsScope() ? (id, _) => new CopyWhatsAppFormActionNotices(current.TenantId, id) : null, c),
                CommitPolicy.OnSuccess, ct));
        });

    private async Task<Result> CopyAsync(Guid? organizationId, Guid messageId, CancellationToken ct)
    {
        if (organizationId is not { } organization || current.TenantId != organization) return Result.Success();

        // Una organización suspendida o una persona no copian, pero el aviso igual deja de esperar.
        var copies = await tenants.FindByIdAsync(organization, ct) is { Kind: TenantKind.Business, Status: TenantStatus.Active };
        using var shared = copies ? scope.Enter(organization, TenantKind.Business) : null;
        return await unitOfWork.ExecuteInTransactionAsync(async token =>
        {
            if (await chats.GetMessageForUpdateAsync(messageId, token) is { } pending) pending.CompleteTurnItem();
            if (!copies) return Result.Success();
            var message = await records.FindNoticeForCopyAsync(messageId, token);
            if (message is not null) await links.CopyNoticeAsync(message, records, token);
            return Result.Success();
        }, CommitPolicy.OnSuccess, ct);
    }

    private bool OwnsScope() => current.TenantId is not null && current.TenantKind != TenantKind.Personal;

    private bool Owns(CopyWhatsAppFormActionNotices turn) => turn.TenantId is not null && current.TenantId == turn.TenantId && OwnsScope();
}
