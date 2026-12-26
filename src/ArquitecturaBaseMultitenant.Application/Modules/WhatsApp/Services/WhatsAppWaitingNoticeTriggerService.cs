using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

/// <summary>Una señal de Plataforma reparte la revisión. Cada bandeja prepara sus correos con su propia marca.</summary>
internal sealed class WhatsAppWaitingNoticeTriggerService(
    IWhatsAppWaitingNoticeService waitingNotices,
    ITenantScope organizations,
    IUserTenantAccessReader access,
    IWhatsAppChannelReader channels,
    IUnitOfWork unitOfWork,
    IMessageQueue queue,
    TimeProvider clock,
    ILogger<WhatsAppWaitingNoticeTriggerService> logger) : IWhatsAppWaitingNoticeTriggerService
{
    public Task<Result> ConsumeAsync(CheckWhatsAppWaitingNotices message, CancellationToken cancellationToken) =>
        OperationLog.RunAsync(logger, clock, "CheckWhatsAppWaitingNotices", () =>
        {
            ArgumentNullException.ThrowIfNull(message);
            return message.TenantId is not null
                ? waitingNotices.NotifyOrganizationAsync(message, cancellationToken)
                : waitingNotices.NotifyPlatformAsync(message, cancellationToken);
        });

    private const int PageSize = 100;

    public Task<Result> RequestRecoveryAsync(CancellationToken cancellationToken) =>
        OperationLog.RunAsync(logger, clock, "RecoverWhatsAppWaitingNotices", () =>
            ShareAsync(new RecheckWhatsAppWaitingNotices(), startup: true, cancellationToken));

    public Task<Result> ConsumeAsync(RecheckWhatsAppWaitingNotices message, CancellationToken cancellationToken) =>
        OperationLog.RunAsync(logger, clock, "RecheckWhatsAppWaitingNotices", () =>
        {
            ArgumentNullException.ThrowIfNull(message);
            return ShareAsync(message, startup: false, cancellationToken);
        });

    private async Task<Result> ShareAsync(RecheckWhatsAppWaitingNotices message, bool startup, CancellationToken ct)
    {
        if (message.OrganizationId is { } organizationId)
            return await WakeAsync(organizationId, ct);

        var page = message.AccountId is { } userId
            ? await access.ListActiveBusinessIdsAsync(userId, message.After, PageSize, ct)
            : await channels.ListOrganizationsWithOpenWaitsAsync(clock.GetUtcNow().UtcDateTime, message.After, PageSize, ct);

        // Plataforma confirma sus señales antes de entrar en otra organización. Cada una guarda la suya por separado.
        if (message.After is null || page.Count == PageSize)
        {
            var shared = await unitOfWork.ExecuteInTransactionAsync(async token =>
            {
                if (startup) await queue.SendAsync(message, TimeSpan.FromHours(1), token);
                if (message.After is null) await queue.SendAsync(new CheckWhatsAppWaitingNotices(Rearm: true), token);
                if (page.Count == PageSize) await queue.SendAsync(message with { After = page[^1] }, token);
                return Result.Success();
            }, CommitPolicy.OnSuccess, ct);
            if (shared.IsFailure) return shared;
        }

        foreach (var id in page)
        {
            var result = await WakeAsync(id, ct);
            if (result.IsFailure) return result;
        }
        return Result.Success();
    }

    private async Task<Result> WakeAsync(Guid id, CancellationToken ct)
    {
        using var organization = organizations.Enter(id);
        return await waitingNotices.RequestReviewAsync(ct);
    }
}
