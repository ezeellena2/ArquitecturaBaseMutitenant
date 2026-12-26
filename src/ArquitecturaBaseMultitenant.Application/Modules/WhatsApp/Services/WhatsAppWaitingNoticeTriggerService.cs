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
    /// <summary>Las organizaciones que reparte una señal. Si la página sale llena, sigue otra desde la última.</summary>
    internal const int PageSize = 100;

    /// <summary>
    /// Lo que puede seguir atendiendo la versión anterior durante un despliegue. Lo que ella deje sin señal se mira una vez más, cuando ya no
    /// queda ninguna de sus copias (ADR 0060).
    /// </summary>
    private static readonly TimeSpan PreviousVersionMargin = TimeSpan.FromHours(1);

    public Task<Result> ConsumeAsync(CheckWhatsAppWaitingNotices message, CancellationToken cancellationToken) =>
        OperationLog.RunAsync(logger, clock, "CheckWhatsAppWaitingNotices", () =>
        {
            ArgumentNullException.ThrowIfNull(message);
            return message.TenantId is not null
                ? waitingNotices.NotifyOrganizationAsync(message, cancellationToken)
                : waitingNotices.NotifyPlatformAsync(message, cancellationToken);
        });

    public Task<Result> RequestRecoveryAsync(CancellationToken cancellationToken) =>
        OperationLog.RunAsync(logger, clock, "RecoverWhatsAppWaitingNotices", async () =>
        {
            // Antes de leer: si la primera consulta falla, igual quedan la revisión de una hora después y la de Plataforma.
            var saved = await unitOfWork.ExecuteInTransactionAsync(async ct =>
            {
                await queue.SendAsync(new RecheckWhatsAppWaitingNotices(), PreviousVersionMargin, ct);
                await queue.SendAsync(new CheckWhatsAppWaitingNotices(Rearm: true), ct);
                return Result.Success();
            }, CommitPolicy.OnSuccess, cancellationToken);
            if (saved.IsFailure) return saved;

            // Lo de ahora lo reparte esta copia: la señal de otra página le podría tocar a una de la versión anterior, que no la sabe leer.
            for (Guid? after = null; ;)
            {
                var page = await channels.ListOrganizationsWithOpenWaitsAsync(clock.GetUtcNow().UtcDateTime, after, PageSize, cancellationToken);
                var woken = await WakeAsync(page, rearm: true, cancellationToken);
                if (woken.IsFailure || page.Count < PageSize) return woken;
                after = page[^1];
            }
        });

    public Task<Result> ConsumeAsync(RecheckWhatsAppWaitingNotices message, CancellationToken cancellationToken) =>
        OperationLog.RunAsync(logger, clock, "RecheckWhatsAppWaitingNotices", () =>
        {
            ArgumentNullException.ThrowIfNull(message);
            // Mientras la organización estuvo suspendida, sus señales llegaron sin avisar ni volver a agendarse, también las de un cambio del
            // Asistente. Por eso al volver se agenda de nuevo lo que todavía no vence.
            return message.OrganizationId is { } organizationId
                ? WakeAsync([organizationId], rearm: true, cancellationToken)
                : ShareAsync(message, cancellationToken);
        });

    private async Task<Result> ShareAsync(RecheckWhatsAppWaitingNotices message, CancellationToken ct)
    {
        // Un cambio en una cuenta solo destraba lo que ya venció. Lo demás conserva su señal: agendarlo otra vez dejaría una igual por cuenta.
        var rearm = message.AccountId is null;
        var page = message.AccountId is { } userId
            ? await access.ListActiveBusinessIdsAsync(userId, message.After, PageSize, ct)
            : await channels.ListOrganizationsWithOpenWaitsAsync(clock.GetUtcNow().UtcDateTime, message.After, PageSize, ct);

        // Plataforma confirma sus señales antes de entrar en otra organización. Cada una guarda la suya por separado.
        if (message.After is null || page.Count == PageSize)
        {
            var shared = await unitOfWork.ExecuteInTransactionAsync(async token =>
            {
                if (message.After is null) await queue.SendAsync(new CheckWhatsAppWaitingNotices(Rearm: rearm), token);
                if (page.Count == PageSize) await queue.SendAsync(message with { After = page[^1] }, token);
                return Result.Success();
            }, CommitPolicy.OnSuccess, ct);
            if (shared.IsFailure) return shared;
        }

        return await WakeAsync(page, rearm, ct);
    }

    private async Task<Result> WakeAsync(IReadOnlyList<Guid> organizationIds, bool rearm, CancellationToken ct)
    {
        foreach (var organizationId in organizationIds)
        {
            using var organization = organizations.Enter(organizationId);
            var requested = await waitingNotices.RequestReviewAsync(rearm, ct);
            if (requested.IsFailure) return requested;
        }
        return Result.Success();
    }
}
