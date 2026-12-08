using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Common.Validation;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Resources;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

/// <summary>
/// Las difusiones de la organización del claim (ADR 0038): una plantilla Marketing aprobada a los contactos que aceptan
/// promociones (todos o los de una etiqueta), con el costo estimado antes de mandar. Los destinatarios se fijan al crearla
/// y el consentimiento se vuelve a mirar al salir. Se puede cancelar mientras está programada o en pausa. Crearla, reanudarla
/// y decir si se puede reanudar usan la misma regla de envío que la manda (<see cref="WhatsAppBroadcastChannelResolver"/>).
/// </summary>
internal sealed class WhatsAppBroadcastService(IWhatsAppBroadcastReader reader, IWhatsAppBroadcastRepository broadcasts, IWhatsAppTemplateReader templates,
    IWhatsAppContactReader contacts, WhatsAppCostResolver costs, WhatsAppBroadcastChannelResolver channels, IOutbox outbox,
    WhatsAppBroadcastTriggerIssuer triggers, IUnitOfWork unitOfWork, IRequestValidator validator, TimeProvider clock,
    ILogger<WhatsAppBroadcastService> logger) : IWhatsAppBroadcastService
{
    /// <summary>
    /// Tandas de la cola que saca al cancelar una pausada; lo que quede lo saca la vuelta de las difusiones, y mientras tanto no
    /// sale: la cola mira la difusión de cada mensaje al mandarlo.
    /// </summary>
    internal const int CancelWithdrawBatches = 2;

    public Task<Result<WhatsAppBroadcastListResponse>> ListAsync(WhatsAppBroadcastListRequest request, CancellationToken cancellationToken) =>
        OperationLog.RunAsync<WhatsAppBroadcastListResponse>(logger, clock, "WhatsAppBroadcastList", async () =>
        {
            if (await validator.ValidateAsync(request, cancellationToken) is { } invalid) return invalid;
            var page = await reader.ListAsync(request, cancellationToken);
            return new WhatsAppBroadcastListResponse(page with { Items = await WithPauseAsync(page.Items, cancellationToken) },
                await reader.CountScheduledAsync(cancellationToken), await reader.CountPausedAsync(cancellationToken));
        });

    public Task<Result<PagedResult<WhatsAppTemplateOptionResponse>>> ListTemplateOptionsAsync(WhatsAppTemplateOptionListRequest request,
        CancellationToken cancellationToken) =>
        OperationLog.RunAsync<PagedResult<WhatsAppTemplateOptionResponse>>(logger, clock, "WhatsAppBroadcastListTemplateOptions", async () =>
        {
            if (await validator.ValidateAsync(request, cancellationToken) is { } invalid) return invalid;
            // Solo las que se crearon con «No recibir más»: una Utility que Meta pasó a Marketing no sirve para difusiones (KAN-45).
            var page = await templates.ListApprovedAsync(false, null, [WhatsAppTemplateCategory.Marketing], unsubscribeButtonRequired: true,
                request, cancellationToken);
            var unit = page.Items.Count == 0 ? null : await costs.UnitAsync(null, WhatsAppTemplateCategory.Marketing, cancellationToken);
            return page.Map(template => WhatsAppTemplateResponseBuilder.Option(template, unit!));
        });

    public Task<Result<PagedResult<string>>> ListTagsAsync(WhatsAppTagListRequest request, CancellationToken cancellationToken) =>
        OperationLog.RunAsync<PagedResult<string>>(logger, clock, "WhatsAppBroadcastListTags", async () =>
        {
            if (await validator.ValidateAsync(request, cancellationToken) is { } invalid) return invalid;
            return await contacts.ListTagsAsync(request, cancellationToken);
        });

    public Task<Result<WhatsAppBroadcastDetailResponse>> GetAsync(Guid id, WhatsAppBroadcastDetailRequest request, CancellationToken cancellationToken) =>
        OperationLog.RunAsync<WhatsAppBroadcastDetailResponse>(logger, clock, "WhatsAppBroadcastGet", async () =>
        {
            if (await validator.ValidateAsync(request, cancellationToken) is { } invalid) return invalid;
            if (await FindAsync(id, cancellationToken) is not { } broadcast) return WhatsAppErrors.BroadcastNotFound;
            var recipients = await reader.ListRecipientsAsync(id, request, cancellationToken);
            return new WhatsAppBroadcastDetailResponse(broadcast, recipients with
            {
                Items = [.. recipients.Items.Select(recipient =>
                recipient with { FailureReason = WhatsAppConversationResponseBuilder.FailureText(recipient.FailureReason) })]
            });
        });

    public Task<Result<WhatsAppBroadcastEstimateResponse>> EstimateAsync(WhatsAppBroadcastEstimateRequest request, CancellationToken cancellationToken) =>
        OperationLog.RunAsync<WhatsAppBroadcastEstimateResponse>(logger, clock, "WhatsAppBroadcastEstimate", async () =>
        {
            if (await validator.ValidateAsync(request, cancellationToken) is { } invalid) return invalid;
            var audience = await AudienceAsync(request.TemplateId!.Value, request.Tag, cancellationToken);
            if (audience.IsFailure) return audience.Error;
            var estimate = await costs.EstimateAsync([.. audience.Value.Members.Select(member => member.WaId)], WhatsAppTemplateCategory.Marketing, cancellationToken);
            return new WhatsAppBroadcastEstimateResponse(audience.Value.Members.Count, estimate.Cost, estimate.Country, estimate.IsApproximate);
        });

    public Task<Result<WhatsAppBroadcastResponse>> CreateAsync(CreateWhatsAppBroadcastRequest request, CancellationToken cancellationToken) =>
        OperationLog.RunAsync<WhatsAppBroadcastResponse>(logger, clock, "WhatsAppBroadcastCreate", async () =>
        {
            if (await validator.ValidateAsync(request, cancellationToken) is { } invalid) return invalid;
            // Programada, tiene que ser para más adelante; sin fecha, sale enseguida.
            if (request.ScheduledAtUtc < clock.GetUtcNow().UtcDateTime) return FieldErrors.Validation("scheduledAtUtc", WhatsAppTexts.Get("WhatsApp.Validation.ScheduleInPast"));
            var audience = await AudienceAsync(request.TemplateId!.Value, request.Audience!.Tag, cancellationToken);
            if (audience.IsFailure) return audience.Error;
            var (template, members) = audience.Value;
            var variables = request.Variables?.Select(value => value.Trim()).ToList() ?? [];
            if (variables.Count != template.Variables.Count) return FieldErrors.Validation("variables", WhatsAppTexts.Get("WhatsApp.Validation.VariablesInvalid"));
            var estimate = await costs.EstimateAsync([.. members.Select(member => member.WaId)], WhatsAppTemplateCategory.Marketing, cancellationToken);
            if (estimate.Cost is null)
                return WhatsAppErrors.RatesUnavailable;
            var broadcast = WhatsAppBroadcast.Create(request.Name!, template.Id, template.Name, variables, request.Audience.Kind!.Value, request.Audience.Tag,
                request.ScheduledAtUtc, members.Count, estimate.Cost);
            var saved = await unitOfWork.ExecuteInTransactionAsync(async ct =>
            {
                var nowUtc = clock.GetUtcNow().UtcDateTime;
                broadcasts.Add(broadcast);
                broadcasts.AddRecipients(members.Select(member => WhatsAppBroadcastRecipient.Create(broadcast.Id, member.Id, PhoneNumber.Create(member.WaId).Value, nowUtc)));
                await triggers.ScheduleAsync(broadcast.Id, broadcast.ScheduledAtUtc, ct);
                return Result.Success();
            }, CommitPolicy.OnSuccess, cancellationToken);
            if (saved.IsFailure) return saved.Error;
            return await FindAsync(broadcast.Id, cancellationToken) is { } response ? response : WhatsAppErrors.BroadcastNotFound;
        });

    public Task<Result<WhatsAppBroadcastResponse>> CancelAsync(Guid id, CancelWhatsAppBroadcastRequest request, CancellationToken cancellationToken) =>
        OperationLog.RunAsync<WhatsAppBroadcastResponse>(logger, clock, "WhatsAppBroadcastCancel", async () =>
        {
            if (await validator.ValidateAsync(request, cancellationToken) is { } invalid) return invalid;
            var saved = await unitOfWork.ExecuteInTransactionAsync(async ct =>
            {
                if (await broadcasts.GetForUpdateAsync(id, request.Version, ct) is not { } broadcast)
                    return Result.Failure(WhatsAppErrors.BroadcastNotFound);
                var wasPaused = broadcast.Status == WhatsAppBroadcastStatus.Paused;
                var cancelled = broadcast.Cancel();
                if (cancelled.IsFailure) return cancelled;
                if (wasPaused) await WithdrawQueuedAsync(broadcast.Id, ct);
                return cancelled;
            }, CommitPolicy.OnSuccess, cancellationToken);
            if (saved.IsFailure) return saved.Error;
            return await FindAsync(id, cancellationToken) is { } response ? response : WhatsAppErrors.BroadcastNotFound;
        });

    public Task<Result<WhatsAppBroadcastResponse>> ResumeAsync(Guid id, ResumeWhatsAppBroadcastRequest request, CancellationToken cancellationToken) =>
        OperationLog.RunAsync<WhatsAppBroadcastResponse>(logger, clock, "WhatsAppBroadcastResume", async () =>
        {
            if (await validator.ValidateAsync(request, cancellationToken) is { } invalid) return invalid;
            var saved = await unitOfWork.ExecuteInTransactionAsync(async ct =>
            {
                if (await broadcasts.GetForUpdateAsync(id, request.Version, ct) is not { } broadcast)
                    return Result.Failure(WhatsAppErrors.BroadcastNotFound);
                if (broadcast.Status != WhatsAppBroadcastStatus.Paused)
                    return Result.Failure(WhatsAppErrors.BroadcastNotPaused);
                // La misma regla que arma «Reanudar» en la respuesta y que la manda (KAN-88).
                var resolution = await channels.ResolveAsync(broadcast.TemplateId, ct);
                if (resolution.Channel is null) return Result.Failure(resolution.Error ?? WhatsAppErrors.TemplateNotApproved);
                var resumed = broadcast.Resume();
                if (resumed.IsFailure) return resumed;
                await triggers.ScheduleAsync(broadcast.Id, scheduledAtUtc: null, ct);
                return resumed;
            }, CommitPolicy.OnSuccess, cancellationToken);
            if (saved.IsFailure) return saved.Error;
            return await FindAsync(id, cancellationToken) is { } response ? response : WhatsAppErrors.BroadcastNotFound;
        });

    /// <summary>La plantilla tiene que ser Marketing, estar aprobada y tener un número que la mande; y alguien tiene que aceptar promociones.</summary>
    private async Task<Result<(WhatsAppTemplateRow Template, IReadOnlyList<WhatsAppAudienceMember> Members)>> AudienceAsync(Guid templateId, string? tag,
        CancellationToken ct)
    {
        var resolution = await channels.ResolveAsync(templateId, ct);
        if (resolution.Channel is null) return resolution.Error ?? WhatsAppErrors.TemplateNotApproved;
        var members = await contacts.ListAudienceAsync(tag, ct);
        return members.Count == 0 ? WhatsAppErrors.BroadcastNoRecipients : (resolution.Template!, members);
    }

    /// <summary>
    /// Saca de la cola lo que la pausada dejó, con tope (KAN-54): lo que no entra lo saca la vuelta de las difusiones, que trata
    /// a una cancelada con cola como frenada, y la cola no lo manda (<c>WhatsAppCloudClient</c> la mira al mandar). Lo sacado no
    /// se ve hasta el commit, así que cada tanda sigue desde la anterior.
    /// </summary>
    private async Task WithdrawQueuedAsync(Guid broadcastId, CancellationToken ct)
    {
        var nowUtc = clock.GetUtcNow().UtcDateTime;
        Guid? after = null;
        for (var batch = 0; batch < CancelWithdrawBatches; batch++)
        {
            var queued = await broadcasts.ListQueuedAsync(broadcastId, after, WhatsAppBroadcastDispatchService.BatchSize, ct);
            if (queued.Count == 0) return;
            var withdrawn = await outbox.WithdrawAsync([.. queued.Select(recipient => recipient.OutboxMessageId!.Value)], ct);
            foreach (var recipient in queued)
                if (withdrawn.Contains(recipient.OutboxMessageId!.Value)) recipient.ReturnToPending(nowUtc);
            if (queued.Count < WhatsAppBroadcastDispatchService.BatchSize) return;
            after = queued[^1].Id;
        }
    }

    private async Task<WhatsAppBroadcastResponse?> FindAsync(Guid id, CancellationToken ct) =>
        await reader.FindAsync(id, ct) is { } found ? (await WithPauseAsync([found], ct))[0] : null;

    // Si se puede reanudar, y qué número y plazo la frenan hoy, con la misma regla que la reanuda y la manda (KAN-88).
    private async Task<IReadOnlyList<WhatsAppBroadcastResponse>> WithPauseAsync(IReadOnlyList<WhatsAppBroadcastResponse> items,
        CancellationToken ct)
    {
        Guid[] templateIds = [.. items.Where(item => item.Pause is not null).Select(item => item.Template.Id).Distinct()];
        if (templateIds.Length == 0) return items;
        var resolutions = await channels.ResolveManyAsync(templateIds, ct);
        return [.. items.Select(item => item.Pause is { } pause ? item with { Pause = Pause(pause, resolutions[item.Template.Id]) } : item)];
    }

    private static WhatsAppBroadcastPauseResponse Pause(WhatsAppBroadcastPauseResponse stored, WhatsAppBroadcastResolution resolution)
    {
        if (resolution.Channel is not null) return stored with { CanResume = true, RestrictedUntilUtc = null };
        var blocker = resolution.Blocker;
        return stored with
        {
            Reason = resolution.PauseReason ?? stored.Reason,
            ChannelNumber = blocker?.DisplayNumber ?? stored.ChannelNumber,
            CanResume = false,
            RestrictedUntilUtc = resolution.PauseReason == WhatsAppBroadcastPauseReason.ChannelRestricted
                && blocker is { IsPermanentlyRestricted: false } ? blocker.RestrictedUntilUtc : null,
        };
    }
}
