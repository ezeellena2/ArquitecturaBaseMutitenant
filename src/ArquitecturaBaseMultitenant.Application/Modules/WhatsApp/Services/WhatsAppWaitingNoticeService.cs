using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

/// <summary>
/// Un correo por equipo cuando la conversación que hace más espera a una persona pasa el tiempo elegido; no se repite hasta que la
/// bandeja del equipo se vacía y vuelve a llenarse (D6). «No avisar» deja el equipo afuera. La marca y los correos se confirman
/// juntos bajo el lock de la vuelta: repetirla no manda otro.
/// </summary>
internal sealed class WhatsAppWaitingNoticeService(IWhatsAppTeamNoticeRepository notices, IWhatsAppTeamReader teams,
    IWhatsAppConversationReader conversations, WhatsAppWaitingNotifier notifier, WhatsAppWaitingNoticePolicy policy,
    WhatsAppWaitingNoticeTriggerIssuer triggers, IOutboxValidityPolicy validity, IUnitOfWork unitOfWork, TimeProvider clock,
    ILogger<WhatsAppWaitingNoticeService> logger) : IWhatsAppWaitingNoticeService
{
    public Task<Result> RequestReviewAsync(bool rearm, CancellationToken cancellationToken) =>
        OperationLog.RunAsync(logger, clock, "RequestWhatsAppWaitingNoticeReview", () =>
            unitOfWork.ExecuteInTransactionAsync(async ct =>
            {
                await triggers.ReviewOrganizationAsync(rearm, ct);
                return Result.Success();
            }, CommitPolicy.OnSuccess, cancellationToken));

    public Task<Result> NotifyOrganizationAsync(CheckWhatsAppWaitingNotices? signal, CancellationToken cancellationToken) =>
        OperationLog.RunAsync(logger, clock, "WhatsAppWaitingNoticeOrganization", () => NotifyAsync(platform: false, signal, cancellationToken));

    public Task<Result> NotifyPlatformAsync(CheckWhatsAppWaitingNotices? signal, CancellationToken cancellationToken) =>
        OperationLog.RunAsync(logger, clock, "WhatsAppWaitingNoticePlatform", () => NotifyAsync(platform: true, signal, cancellationToken));

    private Task<Result> NotifyAsync(bool platform, CheckWhatsAppWaitingNotices? signal, CancellationToken cancellationToken) =>
        unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            await notices.LockAsync(platform, ct);
            if (!platform && !await policy.CanNotifyOrganizationAsync(ct)) return Result.Success();
            var assistant = !platform && await ReviewAssistantAsync(signal, ct);
            var nowUtc = clock.GetUtcNow().UtcDateTime;
            var waiting = (await conversations.ListWaitingAsync(platform, assistant, ct))
                .ToDictionary(row => row.TeamId);
            var notifying = await teams.ListNotifyingAsync(platform, ct);
            var sent = (await notices.ListAsync(platform, ct)).ToDictionary(notice => notice.TeamId);
            // Una bandeja que se vació, o un equipo que ya no avisa, vuelve a poder avisar.
            foreach (var notice in sent.Values.Where(notice => !waiting.ContainsKey(notice.TeamId)
                || !notifying.Any(team => team.Id == notice.TeamId))) notices.Remove(notice);
            DateTime? discardAfterUtc = null;
            foreach (var team in notifying)
            {
                if (!waiting.TryGetValue(team.Id, out var row) || sent.ContainsKey(team.Id)) continue;
                var minutes = team.NotifyAfterMinutes!.Value;
                if (row.OldestWaitingSinceUtc.AddMinutes(minutes) > nowUtc)
                {
                    if (signal is not null) await triggers.DeferAsync(signal, row, minutes, ct);
                    continue;
                }
                discardAfterUtc ??= await validity.ResolveDeadlineUtcAsync(OutboxValidityCategory.AccountNoticesAndAlerts, nowUtc, ct);
                // Sin nadie a quien escribirle no hay aviso que recordar: sale en cuanto el equipo tenga a alguien que lo reciba.
                if (await notifier.EnqueueAsync(team, row.Count, nowUtc - row.OldestWaitingSinceUtc, platform, discardAfterUtc.Value, ct) == 0)
                    continue;
                notices.Add(platform ? PlatformWhatsAppTeamNotice.Create(team.Id, nowUtc) : WhatsAppTeamNotice.Create(team.Id, nowUtc));
            }
            return Result.Success();
        }, CommitPolicy.OnSuccess, cancellationToken);

    private async Task<bool> ReviewAssistantAsync(CheckWhatsAppWaitingNotices? signal, CancellationToken ct)
    {
        var (attends, expiry) = await policy.AssistantAsync(ct);
        if (signal is { Rearm: true } && expiry is { } dueUtc
            && (signal.AssistantExpiryUtc is null || signal.AssistantExpiryUtc == dueUtc))
            await triggers.ScheduleExpiryAsync(dueUtc, ct);
        return attends;
    }
}
