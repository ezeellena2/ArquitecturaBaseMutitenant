using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

/// <summary>
/// Saca de la cola lo que no puede salir y manda las tandas que tocan, de una difusión (<see cref="TriggerWhatsAppBroadcast"/>) o de todas
/// las de la organización (<see cref="CheckWhatsAppBroadcasts"/>). Trabaja un tramo: si queda más, sigue otro aviso al final de la cola, así
/// una difusión larga no tapa a las demás organizaciones. Repetir un aviso no repite un envío: cada tanda pasa a sus destinatarios de
/// pendientes a encolados en la misma transacción que sus mensajes.
/// </summary>
internal sealed class WhatsAppBroadcastTriggerService(
    IWhatsAppBroadcastDispatchService dispatch,
    WhatsAppBroadcastTriggerIssuer triggers,
    IWhatsAppBroadcastReader broadcasts,
    IWhatsAppChannelReader channels,
    ITenantScope organizations,
    IMessageQueue queue,
    IUnitOfWork unitOfWork,
    TimeProvider clock,
    ILogger<WhatsAppBroadcastTriggerService> logger) : IWhatsAppBroadcastTriggerService
{
    private const int MaxBatchesPerRun = 20;

    /// <summary>Las organizaciones que reparte una señal. Si la página sale llena, sigue otra desde la última.</summary>
    internal const int PageSize = 100;

    /// <summary>Hasta cuándo empieza otra tanda: la última termina dentro del plazo del mensaje, que es el doble.</summary>
    private static readonly TimeSpan RunBudget = TimeSpan.FromMinutes(1);

    /// <summary>
    /// Lo que puede seguir atendiendo la versión anterior durante un despliegue. Lo que ella deje sin aviso se mira una vez más, cuando ya no
    /// queda ninguna de sus copias (ADR 0060).
    /// </summary>
    private static readonly TimeSpan PreviousVersionMargin = TimeSpan.FromHours(1);

    public Task<Result> ConsumeAsync(TriggerWhatsAppBroadcast message, CancellationToken cancellationToken) =>
        OperationLog.RunAsync(logger, clock, "TriggerWhatsAppBroadcast", () =>
        {
            ArgumentNullException.ThrowIfNull(message);
            return AdvanceAsync(message, limitFailures: 0, cancellationToken);
        });

    public Task<Result> ConsumeAsync(CheckWhatsAppBroadcasts message, CancellationToken cancellationToken) =>
        OperationLog.RunAsync(logger, clock, "CheckWhatsAppBroadcasts", async () =>
        {
            ArgumentNullException.ThrowIfNull(message);
            if (message.Rearm) return await RearmAsync(cancellationToken);
            var started = await dispatch.StartReviewAsync(message, cancellationToken);
            if (started.IsFailure) return started.Error;
            return started.Value ? await AdvanceAsync(null, message.LimitFailures, cancellationToken) : Result.Success();
        });

    public Task<Result> ConsumeAsync(RecheckWhatsAppBroadcasts message, CancellationToken cancellationToken) =>
        OperationLog.RunAsync(logger, clock, "RecheckWhatsAppBroadcasts", async () =>
        {
            ArgumentNullException.ThrowIfNull(message);
            if (message.OrganizationId is not { } organizationId) return await ShareAsync(message, cancellationToken);
            using var organization = organizations.Enter(organizationId);
            return await SaveAsync(ct => message.Rearm ? triggers.RequestRearmAsync(ct) : triggers.ReviewAsync(ct), cancellationToken);
        });

    public Task<Result> RequestReviewAsync(CancellationToken cancellationToken) =>
        OperationLog.RunQuietAsync(logger, clock, "RequestWhatsAppBroadcastReview", () =>
            SaveAsync(ct => triggers.ReviewAsync(ct, WhatsAppBroadcastTriggerIssuer.BurstDelay), cancellationToken));

    public Task<Result> RequestRecoveryAsync(CancellationToken cancellationToken) =>
        OperationLog.RunAsync(logger, clock, "RecoverWhatsAppBroadcasts", () => SaveAsync(async ct =>
        {
            await queue.SendAsync(new RecheckWhatsAppBroadcasts(), ct);
            await queue.SendAsync(new RecheckWhatsAppBroadcasts(), PreviousVersionMargin, ct);
        }, cancellationToken));

    private async Task<Result> AdvanceAsync(TriggerWhatsAppBroadcast? trigger, int limitFailures, CancellationToken ct)
    {
        var startedAt = clock.GetTimestamp();
        var withdrawn = await RepeatAsync(() => dispatch.PauseNextAsync(ct, trigger), startedAt);
        if (withdrawn.IsFailure) return withdrawn.Error;
        // El cierre no manda nada: solo saca lo que ya no puede salir.
        var sent = trigger is { Closing: true } ? false
            : await RepeatAsync(() => dispatch.DispatchNextAsync(ct, trigger, limitFailures), startedAt);
        if (sent.IsFailure) return sent.Error;
        if (!withdrawn.Value && !sent.Value) return Result.Success();
        // Sigue la misma revisión: Meta no contestó una vez más por haberla partido.
        return await SaveAsync(token => trigger is null
            ? triggers.ReviewAsync(token, limitFailures: limitFailures)
            : triggers.ScheduleAtAsync(trigger, null, token), ct);
    }

    /// <summary>True si se terminó el tramo y puede quedar más. Mirar una sin nada para hacer no gasta una tanda.</summary>
    private async Task<Result<bool>> RepeatAsync(Func<Task<Result<WhatsAppBroadcastStep>>> step, long startedAt)
    {
        for (var batch = 0; batch < MaxBatchesPerRun && clock.GetElapsedTime(startedAt) < RunBudget;)
        {
            var done = await step();
            if (done.IsFailure) return done.Error;
            if (done.Value == WhatsAppBroadcastStep.Idle) return false;
            if (done.Value == WhatsAppBroadcastStep.Advanced) batch++;
        }
        return true;
    }

    /// <summary>Le deja a cada organización con difusiones abiertas su propia señal: una que falla no frena ni repite a las demás.</summary>
    private async Task<Result> ShareAsync(RecheckWhatsAppBroadcasts message, CancellationToken ct)
    {
        var page = await channels.ListOrganizationsWithOpenBroadcastsAsync(message.After, PageSize, ct);
        if (page.Count == 0) return Result.Success();
        return await SaveAsync(async token =>
        {
            foreach (var organizationId in page) await queue.SendAsync(new RecheckWhatsAppBroadcasts(organizationId, Rearm: true), token);
            if (page.Count == PageSize) await queue.SendAsync(message with { After = page[^1] }, token);
        }, ct);
    }

    /// <summary>
    /// El inicio y el cierre de cada una, con la vigencia de hoy, y la revisión de la organización. El mismo aviso para la misma fecha lejana se
    /// guarda una vez, y repetido no manda de más: cada uno vuelve a mirar cómo está todo.
    /// </summary>
    private async Task<Result> RearmAsync(CancellationToken ct)
    {
        var open = await broadcasts.ListOpenAsync(ct);
        return await SaveAsync(async token =>
        {
            foreach (var broadcast in open) await triggers.RearmAsync(broadcast, token);
            await triggers.RestartReviewAsync(token);
        }, ct);
    }

    private Task<Result> SaveAsync(Func<CancellationToken, Task> send, CancellationToken ct) =>
        unitOfWork.ExecuteInTransactionAsync(async token =>
        {
            await send(token);
            return Result.Success();
        }, CommitPolicy.OnSuccess, ct);
}
