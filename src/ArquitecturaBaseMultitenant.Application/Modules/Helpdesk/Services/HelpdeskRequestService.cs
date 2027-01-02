using System.Globalization;
using System.Reflection;
using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Common.Validation;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Capabilities;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Idempotency;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Files;
using ArquitecturaBaseMultitenant.Application.Models.AssistantActions;
using ArquitecturaBaseMultitenant.Application.Models.Idempotency;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Domain.Auditing;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Users;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Services;

/// <summary>Recibe pedidos bajo el bloqueo del actor para que dos copias no consuman el mismo lugar.</summary>
internal sealed class HelpdeskRequestService(HelpdeskAccessGuard access, HelpdeskSubmissionGuard submission,
    IHelpdeskRequestRepository requests, HelpdeskCaptureWriter uploads, IHelpdeskTurnWriter sync, IDurableIdempotencyWriter idempotency,
    IEnumerable<IAssistantScreenSource> screens, IUnitOfWork unitOfWork, IRequestValidator validator, TimeProvider clock,
    ILogger<HelpdeskRequestService> logger, IAuditLog audit) : IHelpdeskRequestService, IHelpdeskChatOrderService
{
    private static readonly string? ApiVersion = Assembly.GetEntryAssembly()?.GetName().Version?.ToString();

    public Task<Result<HelpdeskLimitsResponse>> GetLimitsAsync(CancellationToken ct) =>
        OperationLog.RunAsync(logger, clock, "HelpdeskLimitsGet", () => ReadLimitsAsync(ct));

    public Task<Result<HelpdeskLimitsResponse>> GetFormLimitsAsync(CancellationToken ct) =>
        OperationLog.RunAsync<HelpdeskLimitsResponse>(logger, clock, "HelpdeskFormLimitsGet", async () =>
        {
            var actor = await access.CheckReadAsync(all: false, allowIntegration: true, ct);
            if (actor.IsFailure) return actor.Error;
            var classifies = actor.Value.Member is not null
                && await submission.CanClassifyAsync(await submission.SettingsAsync(ct), ct);
            // Vuelve a comprobar el acceso: saber si Jira admite la clasificación pudo demorar.
            var limits = await ReadLimitsAsync(ct);
            return limits.IsSuccess ? limits.Value with { Classifies = classifies } : limits.Error;
        });

    private async Task<Result<HelpdeskLimitsResponse>> ReadLimitsAsync(CancellationToken ct)
    {
        var actor = await access.CheckReadAsync(all: false, allowIntegration: true, ct);
        if (actor.IsFailure) return actor.Error;
        var limits = await submission.SettingsAsync(ct);
        var video = actor.Value.Member is not null && uploads.Available
            ? await uploads.VideoLimitsAsync(ct) : null;
        var current = await access.CheckReadAsync(all: false, allowIntegration: true, ct);
        if (current.IsFailure) return current.Error;
        if (!current.Value.SameActor(actor.Value)) return HelpdeskAccessGuard.Forbidden;
        return new HelpdeskLimitsResponse(limits?.RequestsPerHour ?? HelpdeskSettingsLimits.DefaultRequestsPerHour,
            limits?.MaxCaptures ?? HelpdeskSettingsLimits.DefaultCaptures,
            limits?.MaxCaptureMegabytes ?? HelpdeskSettingsLimits.DefaultCaptureMegabytes,
            HelpdeskCapture.Types, uploads.Available, video);
    }

    public Task<Result<IdempotentReplayResponse<HelpdeskCreatedResponse>>> CreateAsync(CreateHelpdeskRequest request,
        string? screen, string? screenPath, IReadOnlyList<HelpdeskCapture> captures, CancellationToken ct) =>
        OperationLog.RunAsync(logger, clock, "HelpdeskRequestCreate", () =>
            CreateAsync(request, screen, screenPath, captures, null, null, ct));

    public Task<Result<AssistantActionWriteResult>> CreateFromLinkedChannelAsync(CreateHelpdeskRequest request, CancellationToken ct) =>
        OperationLog.RunAsync<AssistantActionWriteResult>(logger, clock, "HelpdeskLinkedChannelCreate", async () =>
        {
            if (request.Visibility != HelpdeskVisibility.Shared || request.LastTraceId is not null || request.VideoGrantId is not null)
                return RequestErrors.InvalidRequest;
            var saved = await CreateAsync(request, null, null, [], null, null, ct, HelpdeskRequestOrigin.WhatsApp);
            return saved.IsFailure ? saved.Error
                : AssistantActionWriteResult.FromReceipt(saved.Value) with { Path = ReturnUrls.Request(saved.Value.Value.Id) };
        });

    public Task<Result<IdempotentReplayResponse<HelpdeskCreatedResponse>>> CreateFromChatAsync(HelpdeskChatSubmission order,
        IReadOnlyList<HelpdeskCapture> captures,
        Func<CancellationToken, Task<Result<IdempotentReplayResponse<HelpdeskCreatedResponse>?>>> recover, CancellationToken ct) =>
        OperationLog.RunAsync(logger, clock, "HelpdeskChatRequestCreate", () =>
            CreateAsync(order.Request, null, null, captures, order.DraftId, recover, ct));

    private async Task<Result<IdempotentReplayResponse<HelpdeskCreatedResponse>>> CreateAsync(
        CreateHelpdeskRequest request, string? screen, string? screenPath, IReadOnlyList<HelpdeskCapture> captures,
        Guid? confirmedDraftId, Func<CancellationToken, Task<Result<IdempotentReplayResponse<HelpdeskCreatedResponse>?>>>? recover,
        CancellationToken ct, HelpdeskRequestOrigin origin = HelpdeskRequestOrigin.Web)
    {
        if (await validator.ValidateAsync(request, ct) is { } invalid) return invalid;
        var actor = await access.CheckRequesterAsync(ct);
        if (actor.IsFailure) return actor.Error;
        var member = actor.Value;
        var received = new List<VerifiedFile>();
        bool? committed = false;
        try
        {
            if (captures.Count != 0)
            {
                var (_, settings, full) = await submission.CheckLimitAsync(member.UserId, credential: false, ct);
                if (await RecheckAsync(member, ct) is { } lost) return lost;
                if (full is not null) return full;
                if (await uploads.PrepareAsync(captures, settings, received, ct) is { } rejected) return rejected;
            }

            var saved = await unitOfWork.ExecuteInTransactionAsync<Result<IdempotentReplayResponse<HelpdeskCreatedResponse>>>(async token =>
            {
                if (await submission.LockAccountAsync(member.UserId, token) is { } inactive) return inactive;
                var (nowUtc, limits, exceeded) = await submission.CheckLimitAsync(member.UserId, credential: false, token);
                if (await RecheckAsync(member, token) is { } denied) return denied;
                if (recover is not null)
                {
                    var prior = await recover(token);
                    if (prior.IsFailure) return prior.Error;
                    if (prior.Value is { } receipt) return receipt;
                }
                if (exceeded is not null) return exceeded;
                if (uploads.Check(captures, limits) is { } changed) return changed;

                var created = CreateRequest(request, member, confirmedDraftId, screen, screenPath, nowUtc, origin);
                if (created.IsFailure) return created.Error;

                var video = await ConsumeVideoAsync(request.VideoGrantId, member, token);
                if (video.IsFailure) return video.Error;

                var row = created.Value;
                requests.Add(row, HelpdeskParticipant.ForAuthor(row));
                uploads.Link(row.Id, received, video.Value);
                await sync.SendAsync(token);
                RecordChannel(row, origin);
                idempotency.Bind(HelpdeskRequestIdempotencyContributor.ReferenceKind, row.Id);
                committed = null;
                return HelpdeskRequestIdempotencyContributor.Response(row.Id, row.Title);
            }, CommitPolicy.OnSuccess, ct);
            // Si otra copia ganó el bloqueo, descartar las fotos preparadas localmente y conservar el vínculo ganador.
            committed = committed is null && saved.IsSuccess;
            if (saved.IsSuccess && await RecheckAsync(member, ct) is { } revoked) return revoked;
            return saved;
        }
        finally
        {
            // Ante un commit incierto decide el diario del núcleo al reconciliarse con PostgreSQL.
            if (committed.HasValue) await uploads.FinishAsync(received, committed.Value);
        }
    }

    private async Task<Result<Guid?>> ConsumeVideoAsync(Guid? grant, HelpdeskMemberAccess member, CancellationToken ct)
    {
        if (grant is not { } id) return Result.Success<Guid?>(null);
        if (!uploads.Available) return HelpdeskRequestErrors.FilesUnavailable;
        var video = await uploads.ConsumeVideoAsync(id, member, ct);
        if (await RecheckAsync(member, ct) is { } lost) return lost;
        return video is null ? HelpdeskRequestErrors.NotFound : Result.Success(video);
    }

    // Por dónde se confirmó solo queda en la auditoría: quien prestó el teléfono tiene que poder verlo.
    // El pedido guiado de Plataforma también nace con origen WhatsApp, pero no pasa por el canal de la organización.
    private void RecordChannel(HelpdeskRequest row, HelpdeskRequestOrigin channel)
    {
        if (channel == HelpdeskRequestOrigin.WhatsApp)
            audit.Record(AuditAction.Created, nameof(HelpdeskRequest), row.Id, new Dictionary<string, object?>());
    }

    public Task<Result<IdempotentReplayResponse>> CreateForIntegrationAsync(CreateHelpdeskRequest request, CancellationToken ct) =>
        OperationLog.RunAsync<IdempotentReplayResponse>(logger, clock, "HelpdeskIntegrationCreate", async () =>
        {
            if (await validator.ValidateAsync(request, ct) is { } invalid) return invalid;
            if (request.Visibility != HelpdeskVisibility.Shared || request.LastTraceId is not null || request.VideoGrantId is not null)
                return RequestErrors.InvalidRequest;
            var actor = await access.CheckIntegrationAsync(ct);
            if (actor.IsFailure) return actor.Error;
            var credential = actor.Value;
            var saved = await unitOfWork.ExecuteInTransactionAsync<Result<IdempotentReplayResponse>>(async token =>
            {
                await requests.LockCredentialAsync(credential, token);
                var (nowUtc, _, exceeded) = await submission.CheckLimitAsync(credential, credential: true, token);
                var current = await access.CheckIntegrationAsync(token);
                if (current.IsFailure) return current.Error;
                if (current.Value != credential) return HelpdeskAccessGuard.Forbidden;
                if (exceeded is not null) return exceeded;

                var created = HelpdeskRequest.CreateForIntegration(credential, request.Type!.Value, request.Title!,
                    request.Description!, nowUtc, ApiVersion);
                if (created.IsFailure) return created.Error;
                var row = created.Value;
                requests.Add(row, null);
                await sync.SendAsync(token);
                audit.Record(AuditAction.Created, nameof(HelpdeskRequest), row.Id, new Dictionary<string, object?>());
                idempotency.Bind(HelpdeskIntegrationIdempotencyContributor.ReferenceKind, row.Id);
                return HelpdeskIntegrationIdempotencyContributor.Receipt(row.Id);
            }, CommitPolicy.OnSuccess, ct);
            if (saved.IsFailure) return saved.Error;
            var recipient = await access.CheckIntegrationAsync(ct);
            if (recipient.IsFailure) return recipient.Error;
            return recipient.Value == credential ? saved : HelpdeskAccessGuard.Forbidden;
        });

    private Result<HelpdeskRequest> CreateRequest(CreateHelpdeskRequest request, HelpdeskMemberAccess member,
        Guid? confirmedDraftId, string? screen, string? screenPath, DateTime nowUtc, HelpdeskRequestOrigin origin)
    {
        var context = RegisteredScreen(screen, screenPath);
        return confirmedDraftId is { } draftId
            ? HelpdeskRequest.CreateFromPlatformChat(member.UserId, member.PeriodId, draftId, request.Type!.Value,
                request.Title!, request.Description!, request.Visibility!.Value, nowUtc, ApiVersion)
            : HelpdeskRequest.Create(member.UserId, member.PeriodId, origin,
                request.Type!.Value, request.Title!, request.Description!, request.Visibility!.Value, nowUtc,
                context.Name, context.Path, request.LastTraceId, ApiVersion);
    }

    private async Task<Error?> RecheckAsync(HelpdeskMemberAccess original, CancellationToken ct)
    {
        var current = await access.CheckRequesterAsync(ct);
        if (current.IsFailure) return current.Error;
        return original.SamePeriod(current.Value) ? null : HelpdeskAccessGuard.Forbidden;
    }

    private (string? Name, string? Path) RegisteredScreen(string? name, string? path)
    {
        if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(path)) return default;
        // El front manda solo la plantilla. Nunca persistimos una URL concreta, su consulta ni una leyenda libre.
        foreach (var source in screens)
        {
            foreach (var screen in source.Screens)
            {
                if (screen.Access != Access.Business || screen.Route.Split('?')[0] != path) continue;
                var key = $"Screen.{screen.Key}.Name";
                if (source.Texts.GetString(key, CultureInfo.InvariantCulture) == name
                    || source.Texts.GetString(key, CultureInfo.GetCultureInfo("en")) == name)
                    return (name, path);
            }
        }
        return default;
    }
}
