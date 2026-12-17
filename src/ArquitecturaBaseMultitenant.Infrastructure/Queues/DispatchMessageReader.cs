using System.Collections.Frozen;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Models.Messaging;

namespace ArquitecturaBaseMultitenant.Infrastructure.Queues;

internal enum DispatchReadStatus { Ready, Unknown, Invalid }

internal sealed record DispatchReadResult(
    DispatchReadStatus Status,
    QueuedMessageDefinition? Definition = null,
    IQueuedMessage? Message = null,
    string? TraceParent = null);

/// <summary>
/// Lector del contrato v1 de la ADR 0083. Solo el catálogo instalado decide el tipo.
/// Desconocer una versión durante un despliegue permite diferirla sin consumir un intento de negocio.
/// </summary>
internal sealed class DispatchMessageReader(QueuedMessageCatalog catalog)
{
    private const int CurrentVersion = 1;

    // ADR 0060 admite campos adicionales y parámetros opcionales ausentes, incluso en turnos históricos.
    private static readonly JsonSerializerOptions BodyOptions = new()
    {
        AllowDuplicateProperties = false,
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true
    };

    private readonly FrozenDictionary<string, QueuedMessageDefinition> _contracts =
        catalog.All.ToFrozenDictionary(definition => definition.Identity, StringComparer.Ordinal);

    internal DispatchReadResult Read(string contract, int version, string queue, Guid? tenantId, ReadOnlySpan<byte> payload)
    {
        if (version < 1 || tenantId == Guid.Empty || !QueuedMessageDefinition.IsValidIdentity(contract)
            || !QueuedMessageDefinition.IsValidQueueName(queue))
            return new(DispatchReadStatus.Invalid);

        if (version > CurrentVersion || !_contracts.TryGetValue(contract, out var definition))
            return new(DispatchReadStatus.Unknown);

        if (queue != definition.Queue || (definition.RunsAsPlatform && tenantId is not null))
            return new(DispatchReadStatus.Invalid);

        try
        {
            var root = JsonSerializer.Deserialize<JsonElement>(payload, BodyOptions);
            var body = root.Deserialize(definition.MessageType, BodyOptions);
            var trace = root.ValueKind == JsonValueKind.Object && root.TryGetProperty("$traceparent", out var parent)
                && parent.ValueKind == JsonValueKind.String ? parent.GetString() : null;
            return body is IQueuedMessage message && message.TenantId == tenantId
                ? new(DispatchReadStatus.Ready, definition, message, trace)
                : new(DispatchReadStatus.Invalid);
        }
        catch (JsonException)
        {
            return new(DispatchReadStatus.Invalid);
        }
    }
}
