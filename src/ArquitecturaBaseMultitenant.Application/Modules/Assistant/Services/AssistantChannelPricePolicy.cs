using System.Text.RegularExpressions;
using ArquitecturaBaseMultitenant.Application.Models.Conversations;
using ArquitecturaBaseMultitenant.Domain.Common;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;

/// <summary>Exige una cita comercial completa del asunto consultado, tanto al proponer como al recuperar.</summary>
internal static partial class AssistantChannelPricePolicy
{
    internal static bool Supports(string? input, string reply, ConversationAgentKnowledge? knowledge)
    {
        var question = IdentifierNormalizer.FoldDiacritics(input, collapseWhitespace: true);
        var answer = IdentifierNormalizer.FoldDiacritics(reply, collapseWhitespace: true);
        var subject = ClaimSubject(answer, reply);
        if (subject is null && !Commercial().IsMatch(question) && !AsksAmount().IsMatch(question)
            && !(question.Contains("presupuesto", StringComparison.Ordinal) && Amount().IsMatch(answer))
            && !AmountCode().IsMatch(input ?? string.Empty)) return true;
        if (knowledge is null || question.Length == 0) return false;

        // La pregunta de la FAQ solo identifica a qué se refiere «es gratis». Nunca aporta el valor.
        var faq = knowledge.Faq.Any(item => SameText(item.Question, input) && SameText(item.Answer, reply));

        // La segunda parte de una consulta puede pedir el horario o el domicilio. No basta una cifra aislada,
        // un «sí» al importe sugerido por el contacto ni un número copiado de otra fuente.
        if (subject is null)
            return (faq && Amount().IsMatch(answer)) || OtherFact(question, answer, reply, knowledge);

        // No recortar una frase de un párrafo: la condición, la unidad o una excepción pueden venir después.
        if (!faq && !SameText(knowledge.Products, reply) && !SameText(knowledge.Policies, reply)) return false;
        return subject.Length == 0 ? faq : Questions().Split(question).Any(part => Subject(part) == subject);
    }

    private static string? ClaimSubject(string answer, string reply)
    {
        var claim = Commercial().Match(answer);
        if (!claim.Success)
        {
            claim = AmountCode().Match(reply);
            if (!claim.Success) return null;
            return Subject(IdentifierNormalizer.FoldDiacritics(reply[..claim.Index], collapseWhitespace: true));
        }
        var subject = Subject(answer[..claim.Index]);
        return Amount().IsMatch(subject) ? string.Empty : subject;
    }

    private static bool OtherFact(string question, string answer, string reply, ConversationAgentKnowledge knowledge)
    {
        if (Location().IsMatch(question) && knowledge.Location.Kind != ConversationBusinessLocationKind.Unknown
            && SameText(knowledge.Location.Address, reply)) return true;
        if (!Hours().IsMatch(question)) return false;
        if (Hours().IsMatch(answer) && (SameText(knowledge.Policies, reply) || SameText(knowledge.Products, reply)
            || knowledge.Faq.Any(item => Hours().IsMatch(IdentifierNormalizer.FoldDiacritics(item.Question))
                && SameText(item.Answer, reply)))) return true;
        var range = TimeRange().Match(answer);
        return range.Success && AssistantChannelResolutionPolicy.OpenSlots(knowledge.Hours)
            .Any(slot => slot.From == range.Groups["from"].Value && slot.To == range.Groups["to"].Value);
    }

    private static bool SameText(string? source, string? value) =>
        source is not null && string.Equals(source.Trim(), value?.Trim(), StringComparison.OrdinalIgnoreCase);

    private static string Subject(string phrase)
    {
        var words = Commercial().Replace(AsksAmount().Replace(phrase, " "), " ");
        return IdentifierNormalizer.CollapseWhitespace(Grammar().Replace(words, " ").Trim(' ', ':', '.', ','));
    }

    // Los indicadores solo exigen prueba. Ni una coincidencia léxica ni dos importes iguales acreditan el dato.
    [GeneratedRegex(@"\p{Sc}|\b(?:precios?|tarifas?|costos?|costes?|cuestan?|valen?|valor|importes?|arancel(?:es)?|" +
        @"presupuesto(?= (?:comercial|(?:es |de |por )?\d))|(?:salen?|saldrian?)(?= \d)|cobr(?:an?|arian?)|" +
        @"(?:son|es|serian?|it['’]s|is|are)(?= \d+(?:[.,]\d+)*(?:[.!?](?: |$)|$))|pagas?|pagar|gratis|gratuit[ao]s?|" +
        @"gratuidad|bonificad[ao]s?|sin (?:cargo|pago|cost[oe])|de regalo|de cortesia|no (?:se )?(?:cobra|paga)|" +
        @"no (?:tiene|hay) (?:cargo|cost[oe]|que pagar)|pesos?|dolares?|euros?|prices?|costs?|fees?|charges?|free|" +
        @"complimentary|no (?:payment|charge)|on the house|pay|dollars?)\b", RegexOptions.CultureInvariant)]
    private static partial Regex Commercial();

    // Una sigla junto a un importe requiere respaldo, sin mantener aquí otro catálogo de monedas.
    [GeneratedRegex(@"\b[A-Z]{3}\s*\d|\b\d+(?:[.,]\d+)*\s*[A-Z]{3}\b", RegexOptions.CultureInvariant)]
    private static partial Regex AmountCode();

    [GeneratedRegex(@"^\d+(?:[.,]\d+)*\.?$", RegexOptions.CultureInvariant)]
    private static partial Regex Amount();

    [GeneratedRegex(@"^¿?cuanto[?!.]*$|\b(?:a cuanto|cuanto (?:salen?|saldrian?|es|por)|how much|worth)\b", RegexOptions.CultureInvariant)]
    private static partial Regex AsksAmount();

    [GeneratedRegex(@"\b(?:el|la|los|las|de|del|un|una|es|esta|son|cuanto|cual|que|tiene|por|me|presupuesto|para|" +
        @"the|a|an|it['’]s|it|is|are|what|of|does|for)\b", RegexOptions.CultureInvariant)]
    private static partial Regex Grammar();

    [GeneratedRegex(@"[¿?¡!;\n]+| (?:y|and) ", RegexOptions.CultureInvariant)]
    private static partial Regex Questions();

    [GeneratedRegex(@"\b(?:horarios?|abren|abrimos|cierran|cerramos|hora|hours?|open|close|time)\b", RegexOptions.CultureInvariant)]
    private static partial Regex Hours();

    [GeneratedRegex(@"^(?<from>\d{2}:\d{2})\s*(?:–|-|a|to)\s*(?<to>\d{2}:\d{2})\.?$", RegexOptions.CultureInvariant)]
    private static partial Regex TimeRange();

    [GeneratedRegex(@"\b(?:donde|direccion|domicilio|where|address)\b", RegexOptions.CultureInvariant)]
    private static partial Regex Location();
}
