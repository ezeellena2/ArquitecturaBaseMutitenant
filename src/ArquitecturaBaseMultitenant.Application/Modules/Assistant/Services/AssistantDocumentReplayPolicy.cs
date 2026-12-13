using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;

/// <summary>El intento reentregado sólo consume el resultado ya validado para el mismo lector y destino.</summary>
internal static class AssistantDocumentReplayPolicy
{
    internal static string Write<T>(AssistantDocumentReadKind kind, StructuredDocumentInput input, T result) =>
        AssistantTurnJson.Serialize(new DocumentReplay<T>(KeyOf(kind, input), result));

    internal static T? Read<T>(AssistantDocumentReadKind kind, StructuredDocumentInput input, string payload) where T : class
    {
        try
        {
            var read = JsonSerializer.Deserialize<DocumentReplay<T>>(payload, AssistantTurnJson.Options);
            return read is not null && read.Key == KeyOf(kind, input) ? read.Result : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static DocumentReplayKey KeyOf(AssistantDocumentReadKind kind, StructuredDocumentInput input)
    {
        var target = kind == AssistantDocumentReadKind.Extract && input.Candidates is [{ } selected] ? selected : null;
        return new(kind, input.OperationId, input.ChannelId, input.DocumentId, target?.DefinitionId, target?.VersionId);
    }

    private sealed record DocumentReplay<T>(DocumentReplayKey Key, T Result)
    {
        public override string ToString() => nameof(DocumentReplay<T>);
    }

    private sealed record DocumentReplayKey(AssistantDocumentReadKind Kind, Guid OperationId, Guid ChannelId, Guid DocumentId,
        Guid? DefinitionId, Guid? VersionId);
}

internal enum AssistantDocumentReadKind { Classify, Extract, MapSheet }
