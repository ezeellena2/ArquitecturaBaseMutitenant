using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Models.Conversations;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;

/// <summary>Muestra una propuesta en un canal de texto. Un dato que no se puede nombrar entero la manda a la pantalla.</summary>
internal static class LinkedPersonProposalPolicy
{
    internal static LinkedPersonProposal From(AssistantProposalView view)
    {
        var shown = view.Response;
        var lines = shown.Values.Select(value => (value.FieldName, Text: TextOf(value), value.Before)).ToArray();
        var complete = lines.All(line => !string.IsNullOrWhiteSpace(line.FieldName) && line.Text is not null);
        var state = shown.State != AssistantProposalState.New ? LinkedPersonProposalState.Closed
            : complete && shown.ConfirmIn == "chat" ? LinkedPersonProposalState.Confirmable : LinkedPersonProposalState.NeedsScreen;
        return new(shown.Id, shown.Title ?? string.Empty, state)
        {
            Subject = shown.Target is { } target ? target.Detail is { Length: > 0 } detail ? $"{target.Label} · {detail}" : target.Label : null,
            Lines = [.. lines.Where(line => !string.IsNullOrWhiteSpace(line.FieldName) && line.Text is not null)
                .Select(line => new LinkedPersonProposalLine(line.FieldName!, line.Text!, line.Before))],
            Effect = shown.Effect,
            IsPrivate = view.Review?.IsPrivate ?? false,
        };
    }

    // Quitar una opción o cambiar una fila necesita decir qué se quita o qué cambia: eso lo dibuja la pantalla del área.
    // Un número sin su nombre también: su formato lo pone la pantalla.
    private static string? TextOf(AssistantProposalValueResponse value)
    {
        if (value.Value.ValueKind == JsonValueKind.Object
            && !(value.Value.TryGetProperty("op", out var op) && op.ValueKind == JsonValueKind.String && op.GetString() == "add")) return null;
        if (!string.IsNullOrWhiteSpace(value.Label)) return value.Label;
        return value.Value.ValueKind == JsonValueKind.String ? value.Value.GetString() : null;
    }
}
