using ArquitecturaBaseMultitenant.Application.Models.Conversations;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

/// <summary>
/// Junta lo que la persona escribió o dijo de corrido, con la misma pausa y el mismo tope con los que se espera una ráfaga. Así no depende de
/// cuánto tardó en llegar o en transcribirse. Lo que queda afuera no se pierde: el chat lo sigue esperando.
/// </summary>
internal static class WhatsAppPersonBurstPolicy
{
    internal const int MaxLines = 50;
    // Meta informa la hora en segundos enteros.
    private static readonly TimeSpan Rounding = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan MaxPause = WhatsAppChat.AssistantTurnDebounce + Rounding;
    internal static readonly TimeSpan MaxLength = WhatsAppChat.AssistantBurstLimit + Rounding;

    /// <summary>Del más viejo al más nuevo, y el que disparó el turno al final. <paramref name="asked"/> ya es de otra pregunta.</summary>
    internal static IReadOnlyList<ConversationTurnMessage> Select(IReadOnlyList<WhatsAppInboundRow> lines, ConversationTurnMessage trigger,
        IReadOnlySet<Guid> asked)
    {
        var (burst, earliestUtc, length) = (new List<ConversationTurnMessage> { trigger }, trigger.AtUtc, trigger.Text.Length);
        foreach (var line in lines.Where(line => line.Id != trigger.Id && line.AtUtc <= trigger.AtUtc)
            .OrderByDescending(line => line.AtUtc).ThenByDescending(line => line.Id))
        {
            if (earliestUtc - line.AtUtc > MaxPause || trigger.AtUtc - line.AtUtc > MaxLength || asked.Contains(line.Id)) break;
            earliestUtc = line.AtUtc;
            if (string.IsNullOrWhiteSpace(line.Text)) continue;
            length += line.Text.Length + 1;
            if (length > TextLimits.AssistantMessage) break;
            burst.Insert(0, new(line.Id, line.AtUtc, true, line.Audio ? ConversationInputKind.Audio : ConversationInputKind.Text, line.Text));
        }
        return burst;
    }
}
