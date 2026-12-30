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

        var admitted = await turns.AdmitAsync(actor, question, request, ct);
        if (!await AuthorizedAsync(actor, question.Origin, ct) || requests.Request != request) return AccessErrors.Wrong;
        if (admitted.IsFailure) return admitted.Error;
        var turn = admitted.Value;
        if (!Matches(actor, turn) || turn.RequestId != request.Key || turn.Origin != question.Origin) return AccessErrors.Wrong;
        return turn;
    }

    public async Task<Result<LinkedPersonAnswer>> ReadAsync(LinkedPersonTurn turn, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(turn);
        if (actors.Actor is not { } actor || !Matches(actor, turn) || !await AuthorizedAsync(actor, turn.Origin, ct))
            return AccessErrors.Wrong;

        var reply = await turns.FindAsync(actor, turn.TurnId, ct);
        if (reply is null || reply.Receipt != turn || !SameActor(actor))
            return AccessErrors.Wrong;
        var answer = reply.Answer;
        if (answer.State is LinkedPersonAnswerState.Pending or LinkedPersonAnswerState.Failed
            or LinkedPersonAnswerState.Stopped or LinkedPersonAnswerState.Expired)
        {
            if (!await AuthorizedAsync(actor, turn.Origin, ct)) return AccessErrors.Wrong;
            return answer with { Text = null };
        }

        // Los nombres de las consultas no acreditan el alcance de las lecturas del turno.
        if (answer.State != LinkedPersonAnswerState.Complete || string.IsNullOrWhiteSpace(answer.Text)
            || reply.Reads is null || !await access.StillMeetsAsync(reply.Reads, ct)
            || !await AuthorizedAsync(actor, turn.Origin, ct)) return AccessErrors.Wrong;
        return answer;
    }

    private async Task<bool> AuthorizedAsync(ExecutionActor actor, LinkedPersonOrigin origin, CancellationToken ct) =>
        SameActor(actor) && origin is not null && origin.ChatId != Guid.Empty && origin.MessageId != Guid.Empty
        && origin.PeriodId != Guid.Empty && origin.PhoneId != Guid.Empty && origin.AllowedAtUtc.Kind == DateTimeKind.Utc
        && origin.AllowedAtUtc > DateTime.MinValue && await turns.IsCurrentAsync(actor, origin, ct)
        && await access.CanExecuteAsync(Access.Business, [], null, ct) && SameActor(actor);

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
