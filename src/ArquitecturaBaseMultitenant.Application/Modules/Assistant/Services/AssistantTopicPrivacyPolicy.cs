using System.Text.RegularExpressions;
using ArquitecturaBaseMultitenant.Application.Common.Text;
using ArquitecturaBaseMultitenant.Application.Models.Conversations;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;

/// <summary>Descarta temas que repiten un nombre explícito del mensaje o un nombre completo escrito con mayúsculas.</summary>
internal static partial class AssistantTopicPrivacyPolicy
{
    private const string CapitalizedWord = @"\p{Lu}[\p{Ll}\p{M}]+(?:[-'’]\p{Lu}?[\p{Ll}\p{M}]+)*";

    internal static bool CopiesPersonName(string title, string description, IReadOnlyList<ConversationTurnMessage> messages)
    {
        var topic = WordsOf(title);
        var detail = WordsOf(description);
        foreach (var message in messages)
        {
            if (!message.IsIncoming || TextNormalizer.CleanName(message.Text) is not { } source) continue;
            if (CopiesName(DeclaredName(), source, topic, detail) || CopiesName(FullName(), source, topic, detail)) return true;
        }

        return false;
    }

    private static bool CopiesName(Regex pattern, string source, string topic, string description)
    {
        foreach (Match match in pattern.Matches(source))
        {
            var name = WordsOf(match.Groups["name"].Value);
            if (topic.Contains(name, StringComparison.OrdinalIgnoreCase) ||
                description.Contains(name, StringComparison.OrdinalIgnoreCase)) return true;
        }

        return false;
    }

    private static string WordsOf(string value) => " " + NonWords().Replace(value, " ").Trim() + " ";

    [GeneratedRegex(@"\b(?i:mi nombre es|me llamo|my name is)\s+(?<name>[\p{L}\p{M}]{2,}(?:[-'’][\p{L}\p{M}]+)*)\b|\b(?i:soy|i am|i['’]m|m[rs]s?\.?|sr[ai]?\.?)\s+(?<name>" + CapitalizedWord + @")\b",
        RegexOptions.CultureInvariant)]
    private static partial Regex DeclaredName();

    [GeneratedRegex(@"\b(?<name>" + CapitalizedWord + @"\s+(?:(?:de la|de los|del|de|van|von)\s+)?" + CapitalizedWord + @")\b",
        RegexOptions.CultureInvariant)]
    private static partial Regex FullName();

    [GeneratedRegex(@"[^\p{L}\p{M}]+", RegexOptions.CultureInvariant)]
    private static partial Regex NonWords();
}
