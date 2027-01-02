using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Conversations;
using ArquitecturaBaseMultitenant.Application.Models.Conversations;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Assistant;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;

/// <summary>
/// Antes y después de cada paso de una pregunta que llegó por un canal, comprueba que siga permitida en ese chat. Una pregunta de la
/// app pasa siempre. Sin el canal instalado, la del canal no sigue.
/// </summary>
internal sealed class AssistantPersonChannelGuard(IAssistantTurnRepository turns, IEnumerable<ILinkedPersonChannel> channels)
{
    // El origen de un turno no cambia. Lo que se relee en cada paso es si sigue vigente.
    private readonly Dictionary<Guid, LinkedPersonOrigin> _origins = [];

    internal async Task<bool> IsCurrentAsync(AssistantTurnWork work, CancellationToken ct)
    {
        if (work.Channel is null) return true;
        if (work.OwnerUserId is not { } owner || channels.SingleOrDefault() is not { } channel) return false;
        if (!_origins.TryGetValue(work.Id, out var origin))
        {
            if (await turns.FindChannelQuestionAsync(owner, work.Id, ct) is not { } question) return false;
            _origins[work.Id] = origin = question.Origin;
        }
        return await channel.IsCurrentAsync(owner, origin, ct);
    }
}
