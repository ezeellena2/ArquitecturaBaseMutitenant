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
        ConversationAgentCase? rule, ConversationAgentKnowledge? knowledge, bool canAnswer, bool gap, string culture, string? time,
        DateOnly? localDate)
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
            if (!gap && reply is not null && SupportedAnswer(input?.Text, reply, knowledge, time, localDate, receipt: false))
                return item with { Reply = reply };
        }
        else return item;

        if (!canAnswer) return null;
        return new(null, ConversationActionKind.AnswerFromKnowledge, null, MissingInformation(culture), null, [], []);
    }

    // El recibo no incluye la cultura del pedido. La aclaración del servidor nunca afirma un precio.
    internal static bool CanRestore(ConversationProposedAction item, ConversationTurnMessage? input,
        ConversationAgentKnowledge? knowledge, DateOnly? localDate) => item.Kind switch
        {
            ConversationActionKind.Handoff => item.CaseId is not null || ConversationCasePolicy.RequestsPerson(input?.Text),
            ConversationActionKind.AnswerFromKnowledge => item.Reply is { } reply &&
                (reply == MissingInformation("es") || reply == MissingInformation("en") ||
                    SupportedAnswer(input?.Text, reply, knowledge, time: null, localDate, receipt: true)),
            _ => true,
        };

    private static string MissingInformation(string culture) =>
        AssistantTexts.GetIn("Channel.MissingInformation", CultureInfo.GetCultureInfo(culture));

    private static bool DeclinesReply(string? text) => text is not null &&
        IdentifierNormalizer.ToAsciiIdentifier(text, ' ') is "no hace falta responder" or "no respondas" or "no reply needed" or "do not reply";

    private static bool SupportedAnswer(string? input, string reply, ConversationAgentKnowledge? knowledge, string? time,
        DateOnly? localDate, bool receipt)
    {
        var question = IdentifierNormalizer.FoldDiacritics(input, collapseWhitespace: true);
        if (!TimeOnly.TryParseExact(reply, "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var clock))
            return AssistantChannelPricePolicy.Supports(input, question, reply, knowledge, localDate);

        // El recibo autenticado conserva la hora del pedido original. No se la compara con la hora del reintento.
        if (!CurrentTime().IsMatch(question)) return false;
        if (receipt) return true;
        // La línea del servidor puede incluir además el desplazamiento de la zona. Solo cuenta la primera hora.
        var stamp = RequestClock().Match(time ?? string.Empty).Value;
        return TimeOnly.TryParseExact(stamp, ["H:mm", "h:mm tt"], CultureInfo.InvariantCulture, DateTimeStyles.None, out var request)
            && request == clock;
    }

    [GeneratedRegex(@"\b(?:que hora es|hora (?:actual|local)|what time is it|current (?:local )?time|time now)\b", RegexOptions.CultureInvariant)]
    private static partial Regex CurrentTime();

    [GeneratedRegex(@"\b\d{1,2}:\d{2}(?: [AP]M)?\b", RegexOptions.CultureInvariant)]
    private static partial Regex RequestClock();
}
