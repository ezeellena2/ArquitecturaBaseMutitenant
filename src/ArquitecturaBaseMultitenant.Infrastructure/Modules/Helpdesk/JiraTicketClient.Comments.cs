using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Helpdesk;

/// <summary>El primer párrafo acredita la intención. Nunca se publican los atributos ni las notas de la cuenta técnica.</summary>
internal sealed partial class JiraTicketClient
{
    private static IEnumerable<object> TextLines(string text) =>
        text.ReplaceLineEndings("\n").Split('\n').Select(line =>
            line.Length == 0 ? new { type = "paragraph", content = Array.Empty<object>() } : Paragraph(line));

    private static bool AppendComment(Comment item, string service, List<HelpdeskComment> comments)
    {
        if (string.IsNullOrWhiteSpace(item.Author?.AccountId)
            || Updated(item.Created) is not { } created || Updated(item.Updated) is not { } updated || updated < created
            || item.Body is not { Type: "doc", Version: 1, Content: { Length: > 0 } blocks }) return false;

        const string marker = "#cliente";
        const string prefix = "[soporte:";
        var lines = new List<string>();
        foreach (var block in blocks)
        {
            if (block is not { Type: "paragraph" }) return false;
            var nodes = block.Content ?? [];
            if (nodes.Any(n => n is not { Type: "text", Text: not null } and not { Type: "hardBreak" })) return false;
            lines.Add(string.Concat(nodes.Select(n => n.Type == "hardBreak" ? "\n" : n.Text)));
        }
        var header = lines[0];
        if (item.Author.AccountId == service)
        {
            if (header.Length == prefix.Length + 33 && header.StartsWith(prefix, StringComparison.Ordinal)
                && header.EndsWith(']') && Guid.TryParseExact(header.AsSpan(prefix.Length, 32), "N", out var id)
                && id != Guid.Empty)
                comments.Add(new(item.Id!, null, created, updated, id));
            return true;
        }

        var text = string.Join('\n', lines);
        var published = text.StartsWith(marker, StringComparison.Ordinal) && text.Length > marker.Length
            && char.IsWhiteSpace(text[marker.Length]) ? text[marker.Length..].Trim() : null;
        comments.Add(new(item.Id!, string.IsNullOrEmpty(published) ? null : published, created, updated, null));
        return true;
    }

    private sealed record Comment(string? Id, Account? Author, string? Created, string? Updated, Node? Body) : Row(Id);
    private sealed record Node(string? Type, int? Version, Node[]? Content, string? Text);
}
