namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;

/// <summary>La ayuda que lee el modelo y la pantalla autorizada que el servidor puede adjuntar por separado.</summary>
public sealed record AssistantHelpArticleResponse(string TopicKey, string Title, string Text)
{
    [System.Text.Json.Serialization.JsonIgnore]
    internal string? Screen { get; init; }
}
