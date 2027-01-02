using System.Globalization;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Conversations;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Idempotency;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Models.Capabilities;
using ArquitecturaBaseMultitenant.Application.Models.Conversations;
using ArquitecturaBaseMultitenant.Application.Models.Request;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;

/// <summary>Solo admite preguntas y entrega respuestas privadas dentro del alcance vigente de la persona vinculada.</summary>
internal sealed class LinkedPersonAssistantRequester(IExecutionActorContext actors, ICurrentUser user, ITenantContext tenant,
    IIdempotentRequestContext requests, AssistantAccessPolicy access, ILinkedPersonTurnSource turns) : ILinkedPersonAssistant
{
    public async Task<Result<LinkedPersonTurn>> AskAsync(LinkedPersonQuestion question, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(question);
        if (actors.Actor is not { } actor || requests.Request is not { } request
            || request.Key == Guid.Empty || string.IsNullOrWhiteSpace(request.Route) || string.IsNullOrWhiteSpace(request.BodyHash)
            || string.IsNullOrWhiteSpace(question.Text) || !await AuthorizedAsync(actor, question.Origin, ct)
            || requests.Request != request) return AccessErrors.Wrong;

        ct.ThrowIfCancellationRequested();
        var admitted = await turns.AdmitAsync(actor, question, request, ct);
        ct.ThrowIfCancellationRequested();
        if (!await AuthorizedAsync(actor, question.Origin, ct) || requests.Request != request) return AccessErrors.Wrong;
        ct.ThrowIfCancellationRequested();
        if (admitted.IsFailure) return admitted.Error;
        var turn = admitted.Value;
        if (!Matches(actor, turn) || turn.RequestId != request.Key || turn.Origin != question.Origin) return AccessErrors.Wrong;
        return turn;
    }

    public Task<Result<LinkedPersonAnswer>> ReadAsync(LinkedPersonTurn turn, CancellationToken ct) =>
        ReadAsync(turn, null, ct);

    Task<Result<LinkedPersonAnswer>> ILinkedPersonAssistant.ReadAsync(LinkedPersonTurn turn,
        Func<CancellationToken, Task<bool>> channelAllowed, CancellationToken ct) =>
        ReadAsync(turn, channelAllowed, ct);

    private async Task<Result<LinkedPersonAnswer>> ReadAsync(LinkedPersonTurn turn,
        Func<CancellationToken, Task<bool>>? channelAllowed, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(turn);
        if (actors.Actor is not { } actor || !Matches(actor, turn) || !await AuthorizedAsync(actor, turn.Origin, ct))
            return AccessErrors.Wrong;

        ct.ThrowIfCancellationRequested();
        // Las huellas de lo consultado se comparan en el idioma en el que se leyó.
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(actor.Culture);
        var reply = await turns.FindAsync(actor, turn.TurnId, ct);
        ct.ThrowIfCancellationRequested();
        if (reply is null || reply.Receipt != turn || !await AuthorizedAsync(actor, turn.Origin, ct))
            return AccessErrors.Wrong;
        ct.ThrowIfCancellationRequested();
        if (channelAllowed is not null)
        {
            var channelIsCurrent = await channelAllowed(ct);
            ct.ThrowIfCancellationRequested();
            if (!channelIsCurrent || !SameActor(actor)) return AccessErrors.Wrong;
        }
        var answer = reply.Answer;
        if (answer.State is LinkedPersonAnswerState.Pending or LinkedPersonAnswerState.Failed
            or LinkedPersonAnswerState.Stopped or LinkedPersonAnswerState.Expired or LinkedPersonAnswerState.Revoked)
            return new LinkedPersonAnswer(answer.State, null);

        // Las empresas pueden cambiar durante la comprobación del vínculo. La última espera verifica todas las lecturas.
        if (answer.State != LinkedPersonAnswerState.Complete || string.IsNullOrWhiteSpace(answer.Text)
            || reply.Reads is null) return AccessErrors.Wrong;
        var allowed = await access.StillMeetsAsync(reply.Reads, ct);
        ct.ThrowIfCancellationRequested();
        if (!SameActor(actor)) return AccessErrors.Wrong;
        if (allowed) return answer;
        // Con los permisos y las empresas en orden, lo que ya no coincide es lo consultado.
        var permitted = await access.StillMeetsAsync([.. reply.Reads.Select(read => read with { Recheck = null })], ct);
        ct.ThrowIfCancellationRequested();
        return permitted && SameActor(actor) ? new LinkedPersonAnswer(LinkedPersonAnswerState.Changed, null) : AccessErrors.Wrong;
    }

    private async Task<bool> AuthorizedAsync(ExecutionActor actor, LinkedPersonOrigin origin, CancellationToken ct)
    {
        if (!SameActor(actor) || origin is null || origin.ChatId == Guid.Empty || origin.MessageId == Guid.Empty
            || origin.PeriodId == Guid.Empty || origin.PhoneId == Guid.Empty || origin.AllowedAtUtc.Kind != DateTimeKind.Utc
            || origin.AllowedAtUtc <= DateTime.MinValue) return false;
        var current = await turns.IsCurrentAsync(actor, origin, ct);
        ct.ThrowIfCancellationRequested();
        if (!current || !SameActor(actor)) return false;
        var allowed = await access.CanExecuteAsync(Access.Business, [], null, ct);
        ct.ThrowIfCancellationRequested();
        return allowed && SameActor(actor);
    }

    private bool SameActor(ExecutionActor actor) =>
        actors.Actor == actor && actor.Channel == CapabilityChannel.WhatsApp
        && actor.Access == Access.Business && user.Access == Access.Business && user.IntegrationCredentialId is null
        && actor.OwnerUserId != Guid.Empty && actor.OwnerUserId == user.UserId
        && user.SessionStartedAtUtc == actor.SessionStartedAtUtc && actor.TenantKind == TenantKind.Business
        && tenant.TenantKind == TenantKind.Business && actor.TenantId is { } id && id != Guid.Empty && tenant.TenantId == id;

    private static bool Matches(ExecutionActor actor, LinkedPersonTurn turn) =>
        turn.TenantId == actor.TenantId && turn.AccountId == actor.OwnerUserId && turn.RequestId != Guid.Empty
        && turn.ConversationId != Guid.Empty && turn.TurnId != Guid.Empty;
}
