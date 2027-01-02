using System.Security.Cryptography;
using System.Text;
using ArquitecturaBaseMultitenant.Application.Models.Conversations;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;

/// <summary>Lee la única palabra que puede contestar el modelo. Cualquier otra cosa no lleva el mensaje al Asistente de la persona.</summary>
internal static class AssistantPersonIntentPolicy
{
    internal static LinkedPersonIntent? Parse(string? text) => text?.Trim().Trim('"', '.').ToLowerInvariant() switch
    {
        "question" => LinkedPersonIntent.Question,
        "authoring" => LinkedPersonIntent.Authoring,
        "mixed" => LinkedPersonIntent.Mixed,
        "unclear" => LinkedPersonIntent.Unclear,
        "other" => LinkedPersonIntent.Other,
        _ => null,
    };

    /// <summary>El mismo mensaje se clasifica una sola vez, también si la persona permite el canal después de preguntar.</summary>
    internal static Guid WorkId(Guid messageId) =>
        new(SHA256.HashData(Encoding.UTF8.GetBytes($"person-intent:{messageId:N}")).AsSpan(0, 16));
}
