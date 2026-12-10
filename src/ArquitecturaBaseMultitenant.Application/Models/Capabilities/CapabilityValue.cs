namespace ArquitecturaBaseMultitenant.Application.Models.Capabilities;

/// <summary>
/// Lo que devuelve una lectura del núcleo: el mismo modelo que su servicio le da a la pantalla equivalente, sin recortar. Cada
/// canal arma con él lo que muestra (el turno del Asistente recorta filas y anota las personas; el MCP lo serializa).
/// </summary>
public sealed record CapabilityValue<T>(T Value) : CapabilityData;

/// <summary>Arma un <see cref="CapabilityValue{T}"/> sin repetir el tipo.</summary>
public static class CapabilityValue
{
    public static CapabilityValue<T> Of<T>(T value, CapabilityAssistantProjection? assistantProjection = null) =>
        new(value) { AssistantProjection = assistantProjection };
}
