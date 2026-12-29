using System.Globalization;
using System.Text.RegularExpressions;
using ArquitecturaBaseMultitenant.Application.Common.Conversations;
using ArquitecturaBaseMultitenant.Application.Common.Text;
using ArquitecturaBaseMultitenant.Application.Models.Conversations;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Resources;
using ArquitecturaBaseMultitenant.Domain.Common;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;

/// <summary>Acota la propuesta a los datos confirmados y al pedido de este turno. Nunca concede una acción nueva.</summary>
internal static partial class AssistantChannelResolutionPolicy
{
    internal static ConversationProposedAction? Resolve(ConversationProposedAction item, ConversationTurnMessage? input,
        ConversationAgentCase? rule, ConversationAgentKnowledge? knowledge, bool canAnswer, bool gap, string culture, string? time)
    {
        if (item.Kind == ConversationActionKind.Handoff)
        {
            if (rule is not null || ConversationCasePolicy.RequestsPerson(input?.Text))
                return item with { Reply = null };
        }
        else if (item.Kind == ConversationActionKind.Ignore)
        {
            // El silencio de «Cualquier otra cosa» no decide una pregunta sin caso.
            if (rule is { IsFallback: not true } || !canAnswer || DeclinesReply(input?.Text))
                return item with { Reply = null };
        }
        else if (item.Kind == ConversationActionKind.AnswerFromKnowledge)
        {
            var reply = TextNormalizer.Clean(item.Reply);
            if (!gap && reply is not null && AssistantChannelPricePolicy.Supports(input?.Text, reply, knowledge)
                && SupportedFigures(reply, knowledge, time))
                return item with { Reply = reply };
        }
        else return item;

        if (!canAnswer) return null;
        return new(null, ConversationActionKind.AnswerFromKnowledge, null, MissingInformation(culture), null, [], []);
    }

    // El recibo no incluye la cultura del pedido. La aclaración del servidor nunca afirma un precio.
    internal static bool CanRestore(ConversationProposedAction item, ConversationTurnMessage? input,
        ConversationAgentKnowledge? knowledge) => item.Kind switch
        {
            ConversationActionKind.Handoff => item.CaseId is not null || ConversationCasePolicy.RequestsPerson(input?.Text),
            ConversationActionKind.AnswerFromKnowledge => item.Reply is { } reply &&
                (reply == MissingInformation("es") || reply == MissingInformation("en") ||
                    AssistantChannelPricePolicy.Supports(input?.Text, reply, knowledge)),
            _ => true,
        };

    private static string MissingInformation(string culture) =>
        AssistantTexts.GetIn("Channel.MissingInformation", CultureInfo.GetCultureInfo(culture));

    private static bool DeclinesReply(string? text) => text is not null &&
        IdentifierNormalizer.ToAsciiIdentifier(text, ' ') is "no hace falta responder" or "no respondas" or "no reply needed" or "do not reply";

    private static bool SupportedFigures(string reply, ConversationAgentKnowledge? knowledge, string? time)
    {
        if (!reply.Any(char.IsDigit)) return true;
        var facts = new HashSet<string>(StringComparer.Ordinal);
        foreach (var source in Sources(knowledge))
            if (source is not null)
                foreach (Match match in Figure().Matches(source))
                    facts.Add(match.Value);
        if (time is not null)
            foreach (Match match in Figure().Matches(time))
                if (match.Value.Contains(':', StringComparison.Ordinal)) facts.Add(match.Value);
        return Figure().Matches(reply).All(match => facts.Contains(match.Value));
    }

    // No cuentan las cifras del mensaje, ejemplos del perfil, IDs, pasos previos ni preguntas sin contestar.
    private static IEnumerable<string?> Sources(ConversationAgentKnowledge? knowledge)
    {
        if (knowledge is null) yield break;
        yield return knowledge.Products;
        yield return knowledge.Policies;
        foreach (var item in knowledge.Faq) yield return item.Answer;
        if (knowledge.Location.Kind != ConversationBusinessLocationKind.Unknown)
        {
            yield return knowledge.Location.Address;
            yield return knowledge.Location.Area;
            yield return knowledge.Location.Reference;
        }
        foreach (var slot in OpenSlots(knowledge.Hours))
        {
            yield return slot.From;
            yield return slot.To;
        }
    }

    internal static IEnumerable<ConversationKnowledgeSlot> OpenSlots(ConversationKnowledgeHours hours) =>
        hours.Days.Where(day => day.State == ConversationBusinessDayState.Open)
            .SelectMany(day => day.Slots).Concat(hours.SpecialDates.Where(day => day.State == ConversationBusinessDayState.Open)
                .SelectMany(day => day.Slots));

    [GeneratedRegex(@"\p{Sc}?\d+(?:[.:,]\d+)*%?", RegexOptions.CultureInvariant)]
    private static partial Regex Figure();
}
