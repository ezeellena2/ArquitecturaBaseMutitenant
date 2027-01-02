using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Helpdesk;

/// <summary>Solo la cuenta técnica acredita una salida mediante la propiedad de adhesión o la marca histórica.</summary>
internal sealed partial class JiraTicketClient
{
    private const string JoinProperty = "helpdesk.join";

    private static IEnumerable<object> TextLines(string text) =>
        text.ReplaceLineEndings("\n").Split('\n').Select(line =>
            line.Length == 0 ? new { type = "paragraph", content = Array.Empty<object>() } : Paragraph(line));

    private static bool AppendComment(Comment item, string service, List<HelpdeskComment> comments)
    {
        if (string.IsNullOrWhiteSpace(item.Author?.AccountId)
            || Updated(item.Created) is not { } created || Updated(item.Updated) is not { } updated || updated < created
            || item.Body is not { Type: "doc", Version: 1 } body) return false;
        if (item.Author.AccountId != service)
        {
            comments.Add(new(item.Id!, Published(PlainText(body).Trim()), created, updated, null));
            return true;
        }
        if (body.Content is not { Length: > 0 } blocks) return false;

        var lines = new List<string>();
        foreach (var block in blocks)
        {
            if (block is not { Type: "paragraph" }) return false;
            var nodes = block.Content ?? [];
            if (nodes.Any(n => n is not { Type: "text", Text: not null } and not { Type: "hardBreak" })) return false;
            lines.Add(string.Concat(nodes.Select(n => n.Type == "hardBreak" ? "\n" : n.Text)));
        }
        var joins = item.Properties?.Where(property => property?.Key == JoinProperty).Take(2).ToArray();
        if (joins is { Length: > 0 })
        {
            if (joins.Length != 1 || !TryReadJoin(joins[0].Value, out var messageId)) return false;
            comments.Add(new(item.Id!, null, created, updated, messageId) { JoinReceipt = true });
            return true;
        }
        if (TryReadLegacyMarker(lines[0], out var id))
            comments.Add(new(item.Id!, null, created, updated, id));
        return true;
    }

    private static string? Published(string text)
    {
        const string marker = "#cliente";
        if (!text.StartsWith(marker, StringComparison.Ordinal) || text.Length == marker.Length
            || !char.IsWhiteSpace(text[marker.Length])) return null;
        return text[marker.Length..].Trim() is { Length: > 0 } published ? published : null;
    }

    // El equipo escribe en Jira con listas, menciones, enlaces o imágenes. Se toma el texto y lo demás se omite: una nota
    // interna con una mención no puede frenar el estado ni las respuestas del pedido.
    private static string PlainText(Node node)
    {
        if (node.Type == "hardBreak") return "\n";
        if (node.Text is { } text) return text;
        if (node.Attrs.ValueKind == JsonValueKind.Object && node.Type is "mention" or "emoji" or "inlineCard"
            && node.Attrs.TryGetProperty(node.Type == "inlineCard" ? "url" : "text", out var value))
            return value.ToString();
        var separator = node.Type is "paragraph" or "heading" or "codeBlock" ? "" : "\n";
        return string.Join(separator, (node.Content ?? []).Select(PlainText));
    }

    private static bool TryReadLegacyMarker(string header, out Guid id)
    {
        const string prefix = "[soporte:";
        id = default;
        return header.Length == prefix.Length + 33 && header.StartsWith(prefix, StringComparison.Ordinal)
            && header.EndsWith(']') && Guid.TryParseExact(header.AsSpan(prefix.Length, 32), "N", out id)
            && id != Guid.Empty;
    }

    private static bool TryReadJoin(JsonElement value, out Guid id)
    {
        id = default;
        return value.ValueKind == JsonValueKind.Object && value.TryGetProperty("messageId", out var field)
            && field.ValueKind == JsonValueKind.String && field.GetString() is { Length: 32 } text
            && Guid.TryParseExact(text, "N", out id) && id != Guid.Empty;
    }

    private sealed record Comment(string? Id, Account? Author, string? Created, string? Updated, Node? Body,
        CommentProperty[]? Properties) : IRow;
    private sealed record CommentProperty(string? Key, JsonElement Value);
    private sealed record Node(string? Type, int? Version, Node[]? Content, string? Text, JsonElement Attrs);
}
