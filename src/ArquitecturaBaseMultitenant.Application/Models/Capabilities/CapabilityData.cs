using System.Text.Json.Serialization;

namespace ArquitecturaBaseMultitenant.Application.Models.Capabilities;

/// <summary>
/// Lo que devuelve una lectura del catálogo: un dato tipado por capacidad, que cada canal serializa a su manera (el turno del
/// Asistente, el resultado del MCP). Nunca lleva más de lo que la pantalla equivalente muestra a quien llama.
/// </summary>
public abstract record CapabilityData
{
    /// <summary>Una proyección acotada para el modelo. El MCP serializa el resultado previsto para su credencial.</summary>
    [JsonIgnore]
    public CapabilityAssistantProjection? AssistantProjection { get; init; }
}

/// <summary>Lo que una lectura permite copiar al turno y las cuentas que quedan asociadas al mensaje.</summary>
public sealed record CapabilityAssistantProjection(object Data, IReadOnlyList<Guid> SubjectUserIds)
{
    public override string ToString() => nameof(CapabilityAssistantProjection);
}
