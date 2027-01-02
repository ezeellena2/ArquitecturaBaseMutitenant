using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Conversations;
using ArquitecturaBaseMultitenant.Application.Models.Conversations;
using ArquitecturaBaseMultitenant.Application.Models.Idempotency;
using ArquitecturaBaseMultitenant.Application.Models.Request;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Services;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;

/// <summary>Une el motor de turnos con el canal por el que preguntó la persona. El canal decide la vigencia y el motor, todo lo demás.</summary>
internal sealed class LinkedPersonTurnRequester(IAssistantPersonTurnService turns, AssistantPersonReplyBuilder replies,
    IEnumerable<ILinkedPersonChannel> channels) : ILinkedPersonTurnSource
{
    public async Task<bool> IsCurrentAsync(ExecutionActor actor, LinkedPersonOrigin origin, CancellationToken ct) =>
        channels.SingleOrDefault() is { } channel && await channel.IsCurrentAsync(actor.OwnerUserId, origin, ct);

    public async Task<Result<LinkedPersonTurn>> AdmitAsync(ExecutionActor actor, LinkedPersonQuestion question, IdempotentRequest request,
        CancellationToken ct) => request.Key != question.Origin.MessageId ? AccessErrors.Wrong
            : await turns.AdmitAsync(actor, question, token => IsCurrentAsync(actor, question.Origin, token), ct);

    public Task<LinkedPersonReply?> FindAsync(ExecutionActor actor, Guid turnId, CancellationToken ct) => replies.BuildAsync(actor, turnId, ct);
}
