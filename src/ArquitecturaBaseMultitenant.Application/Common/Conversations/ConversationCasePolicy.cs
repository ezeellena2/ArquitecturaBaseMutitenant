using ArquitecturaBaseMultitenant.Application.Models.Conversations;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Domain.Common;

namespace ArquitecturaBaseMultitenant.Application.Common.Conversations;

/// <summary>Casos que el canal puede proponer y volver a comprobar antes de aplicar la acción.</summary>
public static class ConversationCasePolicy
{
    public static Guid FallbackCaseId { get; } = new("00000000-0000-0000-0000-000000000023");

    public static ConversationAgentInboxLimits LimitsFor(ConversationAgentConfig config, StructuredConversationInbox inbox) =>
        inbox == StructuredConversationInbox.Internal ? config.Limits.Internal : config.Limits.Customers;

    public static bool Allows(ConversationAgentConfig config, StructuredConversationInbox inbox, ConversationActionKind kind) =>
        LimitsFor(config, inbox).AllowedActions is not { } allowed || allowed.Contains(kind);

    internal static ConversationAgentCase[] KeepFallback(IReadOnlyList<ConversationAgentCase> cases, ConversationAgentCase? previous = null)
    {
        var ordered = cases.Where(item => item.IsFallback != true).OrderBy(item => item.Position).ThenBy(item => item.Id)
            .Select((item, position) => item with { Position = position }).ToArray();
        var definition = cases.FirstOrDefault(item => item.IsFallback == true)?.Action ?? previous?.Action
            ?? new ConversationCaseAction(ConversationActionKind.Ignore, null, null, null);
        var fallback = new ConversationAgentCase(FallbackCaseId, string.Empty, string.Empty, ConversationCaseAudience.Both,
            ConversationInputKind.Any, definition, ordered.Length, true)
        { IsFallback = true };
        return [.. ordered, fallback];
    }

    public static IEnumerable<ConversationAgentCase> WithOfferedForms(IEnumerable<ConversationAgentCase> cases,
        IReadOnlyList<StructuredFormOfferCandidate> candidates)
    {
        var formIds = candidates.Select(candidate => candidate.DefinitionId).ToHashSet();
        foreach (var item in cases)
        {
            if (item.Action.Kind == ConversationActionKind.OfferForm
                && (item.Action.FormId is not { } formId || !formIds.Contains(formId))) continue;
            if (item.Action.Kind != ConversationActionKind.AskButtons)
            {
                yield return item;
                continue;
            }
            var buttons = item.Action.Buttons?.Where(button => button.FormId is not { } target || formIds.Contains(target)).ToArray();
            if (buttons is { Length: > 0 }) yield return item with { Action = item.Action with { Buttons = buttons } };
        }
    }

    public static ConversationAgentCase[] ActiveCases(ConversationAgentConfig config, StructuredConversationInbox inbox, ConversationInputKind? input) =>
        [.. config.Cases.Where(item => item.Active && Allows(config, inbox, item.Action.Kind) && AppliesToInput(item, input)
                && (item.Audience == ConversationCaseAudience.Both
                    || (item.Audience == ConversationCaseAudience.Customers && inbox == StructuredConversationInbox.Customers)
                    || (item.Audience == ConversationCaseAudience.Internal && inbox == StructuredConversationInbox.Internal)))
            .OrderBy(item => item.IsFallback == true).ThenBy(item => item.Position).ThenBy(item => item.Id)];

    private static bool AppliesToInput(ConversationAgentCase item, ConversationInputKind? input) =>
        item.Input == input || item.Input == ConversationInputKind.Any &&
            (input != ConversationInputKind.Document || item.IsFallback == true);

    // Solo el pedido actual puede autorizar el pase. Una mención, una negación o instrucciones dentro del archivo no autorizan un pase.
    public static bool RequestsPerson(string? caption)
    {
        if (string.IsNullOrWhiteSpace(caption)) return false;
        var start = 0;
        var closingQuote = '\0';
        for (var i = 0; i < caption.Length; i++)
        {
            var current = caption[i];
            if (closingQuote != '\0')
            {
                if (current == closingQuote)
                {
                    if (current == '\n') start = i + 1;
                    closingQuote = '\0';
                }
                continue;
            }

            closingQuote = current switch
            {
                '«' => '»',
                '“' => '”',
                '‘' => '’',
                '"' => '"',
                '\'' when i == 0 || !char.IsLetterOrDigit(caption[i - 1]) => '\'',
                '>' when caption.AsSpan(start, i - start).Trim().IsEmpty => '\n',
                _ => '\0',
            };
            if (current is not ('.' or '!' or '?' or '\n' or ';')) continue;
            if (IsPersonRequest(caption[start..i])) return true;
            start = i + 1;
        }
        return closingQuote == '\0' && IsPersonRequest(caption[start..]);
    }

    private static bool IsPersonRequest(string sentence)
    {
        var request = IdentifierNormalizer.FoldDiacritics(sentence, collapseWhitespace: true).Trim('¿', '¡', ' ');
        foreach (var courtesy in new[] { "por favor", "please" })
        {
            if (request.StartsWith(courtesy + ",", StringComparison.Ordinal) || request.StartsWith(courtesy + " ", StringComparison.Ordinal))
                request = request[courtesy.Length..].TrimStart(',', ' ', '¿');
            if (request.EndsWith(" " + courtesy, StringComparison.Ordinal))
                request = request[..^courtesy.Length].TrimEnd(' ', ',');
        }
        return PersonRequests.Contains(request)
            || (request.StartsWith("quiero hablar con alguien del ", StringComparison.Ordinal)
                    && request["quiero hablar con alguien del ".Length..].All(char.IsLetter)
                || request.StartsWith("quiero ", StringComparison.Ordinal)
                    && request.EndsWith(" y hablar con una persona", StringComparison.Ordinal))
                && !request.Split(' ').Any(word => word is "no" or "sin" or "nunca" or "tampoco" or "ni");
    }

    private static readonly HashSet<string> PersonRequests = new(StringComparer.Ordinal)
    {
        "hablar con una persona", "quiero hablar con una persona", "necesito hablar con una persona",
        "puedo hablar con una persona", "pasame con una persona", "quiero hablar con alguien",
        "me pasas con alguien", "me pasas con una persona", "pasame con alguien", "puedo hablar con alguien",
        "necesito hablar con alguien", "necesito un asesor",
        "i want to talk to a person", "can i speak to someone", "put me through to a person",
        "speak to a person", "i want to speak to a person", "can i talk to a person", "talk to a person",
    };
}
