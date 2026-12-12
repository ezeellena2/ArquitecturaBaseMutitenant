using System.Globalization;
using System.Text.RegularExpressions;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

internal static partial class FormRuleTextPolicy
{
    [GeneratedRegex(@"\{([^{}]+)\}", RegexOptions.CultureInvariant)]
    internal static partial Regex Placeholder();

    internal static string Render(string template, string displayNumber, string? reason, IReadOnlyDictionary<Guid, string> values) =>
        Placeholder().Replace(template, match => match.Groups[1].Value switch
        {
            "number" => displayNumber,
            "reason" => reason ?? string.Empty,
            var key when Guid.TryParse(key, CultureInfo.InvariantCulture, out var id) => values.GetValueOrDefault(id) ?? string.Empty,
            _ => string.Empty,
        });
}
