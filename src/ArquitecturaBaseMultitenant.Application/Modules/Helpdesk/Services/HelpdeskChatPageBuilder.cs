using System.Globalization;
using ArquitecturaBaseMultitenant.Application.Common.Formatting;
using ArquitecturaBaseMultitenant.Application.Common.Text;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Resources;
using ArquitecturaBaseMultitenant.Domain.Common;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Services;

/// <summary>Divide el recorrido interactivo en pasos con el mismo contenido en ambos idiomas.</summary>
internal static class HelpdeskChatPageBuilder
{
    // Límites del mensaje con lista, también comprobados al entregar por el transporte.
    private const int BodyLimit = 1024;
    private const int TitleLimit = 24;
    private const int RowLimit = 10;
    private static readonly CultureInfo[] Languages = [CultureInfo.GetCultureInfo("es"), CultureInfo.GetCultureInfo("en")];

    internal static int Organizations(IReadOnlyList<HelpdeskChatOrganization> organizations, int page,
        List<HelpdeskChatChoice> choices)
    {
        var repeated = organizations.GroupBy(org => TextNormalizer.CleanName(org.Name)!, StringComparer.OrdinalIgnoreCase)
            .Where(group => group.Count() > 1).Select(group => group.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var culture in Languages)
        {
            repeated.Add(Text("Next", culture));
            repeated.Add(Text("Previous", culture));
        }

        // Solo se guardan los destinos de esta página, en el orden estable del índice de accesos.
        var lines = organizations.Select((org, index) =>
        {
            var number = org.Name.Length > TitleLimit || repeated.Contains(TextNormalizer.CleanName(org.Name)!)
                || org.Name.Contains(" · ", StringComparison.Ordinal) ? index + 1 : 0;
            return (Organization: org, Number: number);
        }).ToArray();
        var lineLength = lines.Where(row => row.Number > 0)
            .Select(row => Label(row.Organization, row.Number).Length + 1).DefaultIfEmpty(1).Max();
        var space = BodyLimit - Languages.Max(culture => Text("Organization", culture).Length);
        var rows = Math.Clamp(space / lineLength, 1, RowLimit);
        if (lines.Length > rows) rows = Math.Min(RowLimit - 2, rows);
        page = Math.Clamp(page, 0, Math.Max(0, lines.Length - 1) / rows);
        var offset = page * rows;
        foreach (var row in lines.Skip(offset).Take(rows))
            choices.Add(HelpdeskChatChoice.Create("Select", row.Organization, row.Number));
        if (page > 0) choices.Add(HelpdeskChatChoice.Create("Previous"));
        if (offset + rows < lines.Length) choices.Add(HelpdeskChatChoice.Create("Next"));
        return page;
    }

    internal static string OrganizationPrompt(HelpdeskChatDraft draft, CultureInfo culture)
    {
        var lines = draft.Choices.Where(choice => choice.Organization is not null && choice.Number > 0)
            .Select(choice => Label(choice.Organization!, choice.Number));
        return string.Join("\n", lines.Prepend(Text("Organization", culture)));
    }

    internal static string Label(HelpdeskChatOrganization? org, int number)
    {
        if (org is null) return string.Empty;
        if (number == 0) return org.Name;
        var name = string.IsNullOrEmpty(org.Slug) ? org.Name : $"{org.Name} ({org.Slug})";
        return FormattableString.Invariant($"{number} · {name}");
    }

    internal static string Title(HelpdeskChatChoice choice, CultureInfo culture)
    {
        if (choice.Organization is { } org)
        {
            if (choice.Number == 0) return org.Name;
            var title = FormattableString.Invariant($"{choice.Number} · {org.Name}");
            return title.Length <= TitleLimit ? title : TextNormalizer.Truncate(title, TitleLimit - 1)!.TrimEnd() + "…";
        }

        return choice.Action == "RemovePhoto"
            ? Format("RemovePhoto", culture, choice.Number) : Text(choice.Action, culture);
    }

    // La cuenta puede cambiar de idioma entre dos botones. Ambas traducciones reservan el mismo espacio.
    internal static IReadOnlyList<string> Parts(HelpdeskChatDraft draft)
    {
        var description = draft.Description!;
        var available = BodyLimit - Languages.Max(culture => Summary(draft, culture, string.Empty).Length);
        if (description.Length <= available) return [description];
        available -= Languages.Max(culture => Format("Part", culture, TextLimits.LongText, TextLimits.LongText).Length + 1);
        var parts = new List<string>();
        var offset = 0;
        while (offset < description.Length)
        {
            var count = 0;
            while (offset + count < description.Length)
            {
                var length = StringInfo.GetNextTextElementLength(description.AsSpan(offset + count));
                if (count + length > available) break;
                count += length;
            }
            // Incluso si una secuencia de marcas supera el espacio, nunca partir un par UTF-16.
            if (count == 0) count = TextNormalizer.Truncate(description[offset..], available)!.Length;
            parts.Add(description.Substring(offset, count));
            offset += count;
        }
        return parts;
    }

    internal static string Review(HelpdeskChatDraft draft, CultureInfo culture)
    {
        var parts = Parts(draft);
        var summary = Summary(draft, culture, parts[draft.Page]);
        return parts.Count == 1 ? summary : Format("Part", culture, draft.Page + 1, parts.Count) + "\n" + summary;
    }

    private static string Summary(HelpdeskChatDraft draft, CultureInfo culture, string description) =>
        Format("Summary", culture, Label(draft.Organization, draft.OrganizationNumber),
            Text(draft.Type!.Value.ToString(), culture), description, Text(draft.Visibility!.Value.ToString(), culture), draft.Photos.Length);

    private static string Format(string key, CultureInfo culture, params object[] args) =>
        DisplayFormatter.FormatResource(Text(key, culture), culture, args);

    private static string Text(string key, CultureInfo culture) => HelpdeskTexts.Get("Chat." + key, culture);
}
