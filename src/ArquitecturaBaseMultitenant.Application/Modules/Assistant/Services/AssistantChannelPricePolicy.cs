using System.Globalization;
using System.Text.RegularExpressions;
using ArquitecturaBaseMultitenant.Application.Models.Conversations;
using ArquitecturaBaseMultitenant.Domain.Common;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;

/// <summary>Comprueba cada cifra y afirmación comercial contra el dato consultado, tanto al proponer como al recuperar.</summary>
internal static partial class AssistantChannelPricePolicy
{
    internal static bool Supports(string? input, string question, string reply, ConversationAgentKnowledge? knowledge, DateOnly? localDate)
    {
        var answer = IdentifierNormalizer.FoldDiacritics(reply, collapseWhitespace: true);
        var subject = ClaimSubject(answer, reply);
        var schedule = Hours().IsMatch(answer) || ClockOrRange().IsMatch(answer);
        if (subject is null && !schedule && ConfirmedAddress(question, reply, knowledge)) return true;

        // Las excepciones del calendario prevalecen sobre cualquier texto libre, incluso una FAQ exacta.
        // En una pregunta doble, un precio separado sigue necesitando su propia fuente.
        var price = Commercial().IsMatch(question) || AsksAmount().IsMatch(question) || AmountCode().IsMatch(input ?? string.Empty);
        if (Today().IsMatch(question) || Today().IsMatch(answer))
        {
            var asksHours = Hours().IsMatch(question) || WorkingToday().IsMatch(question);
            if (schedule || asksHours && !(price && subject is not null))
                return (!price || asksHours) && knowledge is not null && localDate is { } date && ConfirmedToday(answer, knowledge.Hours, date);
        }
        if (subject is null && !reply.Any(char.IsDigit) && !price) return true;
        if (knowledge is null || question.Length == 0) return false;
        return ConfirmedFact(input, question, answer, reply, knowledge, subject);
    }

    private static bool ConfirmedAddress(string question, string reply, ConversationAgentKnowledge? knowledge) =>
        knowledge is not null && knowledge.Location.Kind != ConversationBusinessLocationKind.Unknown
        && Location().IsMatch(question) && reply.Any(char.IsLetter) && SameText(knowledge.Location.Address, reply);

    private static bool ConfirmedFact(string? input, string question, string answer, string reply,
        ConversationAgentKnowledge knowledge, string? subject)
    {
        // Una FAQ identifica también el asunto de una respuesta breve como «es gratis».
        var faq = knowledge.Faq.Any(item => SameText(item.Question, input) && SameText(item.Answer, reply));
        var quoted = SameText(knowledge.Products, reply) || SameText(knowledge.Policies, reply);
        if (subject is null)
            return faq || OtherFact(question, answer, reply, knowledge, quoted);

        // La unidad, condición o excepción puede venir después del precio. No recortar la cita.
        if (!faq && !quoted) return false;
        return subject.Length == 0 ? faq : Questions().Split(question).Any(part => PriceSubject(part) == subject);
    }

    private static string? ClaimSubject(string answer, string reply)
    {
        var claim = Commercial().Match(answer);
        if (!claim.Success)
        {
            claim = AmountCode().Match(reply);
            if (!claim.Success) return null;
            answer = IdentifierNormalizer.FoldDiacritics(reply[..claim.Index], collapseWhitespace: true);
        }
        else answer = answer[..claim.Index].Trim();
        var subject = Subject(Copula().Replace(answer, ""));
        return Amount().IsMatch(subject) ? string.Empty : subject;
    }

    private static bool OtherFact(string question, string answer, string reply, ConversationAgentKnowledge knowledge, bool quoted)
    {
        if (Hours().IsMatch(question) && ConfirmedHours(question, answer, knowledge.Hours, quoted)) return true;
        if (!quoted) return false;

        // El número se mantiene unido al dato consultado («la visita dura…», «el código del servicio es…»).
        var fact = Statement().Match(answer);
        if (!fact.Success) return false;
        var subject = Subject(answer[..fact.Index]);
        var request = Duration().IsMatch(fact.Value) ? DurationQuestion() : FactQuestion();
        return subject.Length > 0 && Questions().Split(question).Any(part =>
            request.Match(part.Trim()) is { Success: true } match && Subject(match.Groups["subject"].Value) == subject);
    }

    private static bool ConfirmedToday(string answer, ConversationKnowledgeHours hours, DateOnly date)
    {
        var special = hours.SpecialDates.FirstOrDefault(item => item.Date == date);
        var weekday = ((int)date.DayOfWeek + 6) % 7;
        var day = special is null ? hours.Days.ElementAtOrDefault(weekday)
            : new ConversationKnowledgeDay(special.State, special.Slots);
        return day?.State switch
        {
            ConversationBusinessDayState.Closed => answer.TrimEnd('.') is
                "hoy estamos cerrados" or "hoy no abrimos" or "we are closed today" or "closed today",
            ConversationBusinessDayState.AllDay => answer.TrimEnd('.') is
                "hoy abrimos todo el dia" or "we are open all day today",
            ConversationBusinessDayState.Open => MatchesSlot(day, TimeRange().Match(answer)),
            _ => false,
        };
    }

    private static bool ConfirmedHours(string question, string answer, ConversationKnowledgeHours hours, bool quoted)
    {
        var days = Weekdays(question);
        if (quoted && Hours().IsMatch(answer)) return days.Count == 0 || days.SetEquals(Weekdays(answer));
        var range = TimeRange().Match(answer);
        return days.Count == 0 ? hours.Days.Any(day => MatchesSlot(day, range))
            : days.All(index => index < hours.Days.Count && MatchesSlot(hours.Days[index], range));
    }

    // Un tramo completo debe proceder del mismo día abierto. No mezclar extremos ni fechas especiales.
    private static bool MatchesSlot(ConversationKnowledgeDay day, Match range) =>
        range.Success && day.State == ConversationBusinessDayState.Open
        && day.Slots.Any(slot => slot.From == range.Groups["from"].Value && slot.To == range.Groups["to"].Value);

    private static HashSet<int> Weekdays(string text)
    {
        var words = IdentifierNormalizer.ToAsciiIdentifier(text, ' ').Split(' ').ToHashSet(StringComparer.Ordinal);
        var result = new HashSet<int>();
        foreach (var culture in new[] { "es", "en" })
        {
            var names = CultureInfo.GetCultureInfo(culture).DateTimeFormat.DayNames;
            for (var day = 0; day < names.Length; day++)
            {
                var name = IdentifierNormalizer.FoldDiacritics(names[day]);
                if (words.Contains(name) || words.Contains(name + "s")) result.Add((day + 6) % 7);
            }
        }
        return result;
    }

    private static bool SameText(string? source, string? value) =>
        source is not null && string.Equals(source.Trim(), value?.Trim(), StringComparison.OrdinalIgnoreCase);

    // Se retira la fórmula de la pregunta y un único artículo inicial. La «A» de «Plan A» es parte del nombre.
    private static string PriceSubject(string part) =>
        Subject(PriceQuestion().Replace(part.Trim(), ""));

    private static string Subject(string phrase) =>
        Article().Replace(phrase.Trim(' ', ':', '.', ','), "");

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

    [GeneratedRegex(@"^¿?cuanto[?!.]*$|\b(?:a cuanto|cuanto (?:me )?(?:salen?|saldrian?|es|por)|how much|worth)\b", RegexOptions.CultureInvariant)]
    private static partial Regex AsksAmount();

    [GeneratedRegex(@"^(?:(?:cuanto|cual|que|me|es|esta|tiene|salen?|saldrian?|cuestan?|valen?|valor|precios?|tarifas?|cost[oe]s?|presupuesto|" +
        @"de|del|por|para|how much|what|is|does|of|for|prices?|costs?|fees?)\b[ :]+)+| (?:costs?|cuestan?|valen?)$", RegexOptions.CultureInvariant)]
    private static partial Regex PriceQuestion();

    [GeneratedRegex(@"^(?:el|la|los|las|un|una|the|a|an) ", RegexOptions.CultureInvariant)]
    private static partial Regex Article();

    [GeneratedRegex(@"(?:^| )(?:es|son|is|are|it['’]s|it is)$", RegexOptions.CultureInvariant)]
    private static partial Regex Copula();

    [GeneratedRegex(@" (?:dura|duran|lasts?|es|son|is|are) ", RegexOptions.CultureInvariant)]
    private static partial Regex Statement();

    [GeneratedRegex(@" (?:dura|duran|lasts?) ", RegexOptions.CultureInvariant)]
    private static partial Regex Duration();

    [GeneratedRegex(@"^(?:cuanto (?:tiempo )?duran? (?<subject>.+)|how long (?:does|do) (?<subject>.+) last)$", RegexOptions.CultureInvariant)]
    private static partial Regex DurationQuestion();

    [GeneratedRegex(@"^(?:(?:cual|que) (?:es|son)|what (?:is|are)) (?<subject>.+)$", RegexOptions.CultureInvariant)]
    private static partial Regex FactQuestion();

    [GeneratedRegex(@"[¿?¡!;\n]+| (?:y|and) ", RegexOptions.CultureInvariant)]
    private static partial Regex Questions();

    [GeneratedRegex(@"\b(?:hoy|today)\b", RegexOptions.CultureInvariant)]
    private static partial Regex Today();

    [GeneratedRegex(@"\b(?:trabajan?|(?:do|are) you work(?:ing)?)\b", RegexOptions.CultureInvariant)]
    private static partial Regex WorkingToday();

    // Para exigir el calendario alcanza una hora o franja dentro de una frase. Para acreditarla,
    // ConfirmedToday exige la respuesta completa y los dos extremos del mismo tramo.
    private const string Hour = @"\d{1,2}(?:[:.h]?\d{2})?(?:\s*(?:[ap]\.?m\.?|hs?))?";

    [GeneratedRegex(@"\b(?:\d{1,2}[:h]\d{2}|\d{1,2}\s*(?:[ap]\.?m|hs?)|" + Hour +
        @"\s*(?:\p{Pd}|a|hasta|to|until|through|y|and)\s*" + Hour + @")\b", RegexOptions.CultureInvariant)]
    private static partial Regex ClockOrRange();

    [GeneratedRegex(@"\b(?:horarios?|abren?|abrimos|cierran?|cerramos|abiert[oa]s?|cerrad[oa]s?|atienden?|atendemos|hora|" +
        @"hours?|open(?:s|ing)?|close[ds]?|closing|time)\b", RegexOptions.CultureInvariant)]
    private static partial Regex Hours();

    [GeneratedRegex(@"^(?<from>\d{2}:\d{2})\s*(?:–|-|a|to)\s*(?<to>\d{2}:\d{2})\.?$", RegexOptions.CultureInvariant)]
    private static partial Regex TimeRange();

    [GeneratedRegex(@"\b(?:donde|direccion|domicilio|where|address)\b", RegexOptions.CultureInvariant)]
    private static partial Regex Location();
}
