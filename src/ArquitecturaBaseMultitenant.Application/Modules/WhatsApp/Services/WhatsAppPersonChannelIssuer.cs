using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Conversations;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Models.Conversations;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

/// <summary>El lado de WhatsApp de la pregunta de un empleado: si su chat la sigue permitiendo y el aviso de que ya hay respuesta.</summary>
internal sealed class WhatsAppPersonChannelIssuer(WhatsAppAssistantAccessGuard access, ITenantContext tenant, IMessageQueue queue)
    : ILinkedPersonChannel
{
    public async Task<bool> IsCurrentAsync(Guid userId, LinkedPersonOrigin origin, CancellationToken ct) =>
        tenant.TenantId is { } organization && await access.CheckAsync(origin.ChatId, userId,
            new(organization, origin.ChatId, userId, origin.PeriodId, origin.PhoneId, origin.AllowedAtUtc), ct) is not null;

    public Task AnswerReadyAsync(LinkedPersonTurn turn, CancellationToken ct) => queue.SendAsync(Deliver(turn), ct);

    public Task QuestionRemovedAsync(LinkedPersonTurn turn, CancellationToken ct) => queue.SendAsync(Deliver(turn) with { Removed = true }, ct);

    private static DeliverWhatsAppPersonAnswer Deliver(LinkedPersonTurn turn) => new(turn.TenantId,
        turn.AccountId, turn.Origin.ChatId, turn.Origin.MessageId, turn.Origin.PeriodId, turn.Origin.PhoneId, turn.Origin.AllowedAtUtc,
        turn.ConversationId, turn.TurnId);
}
