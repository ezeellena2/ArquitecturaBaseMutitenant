using System.Text.Json;

namespace ArquitecturaBaseMultitenant.Application.Models.Capabilities;

/// <summary>
/// Los argumentos de una capacidad, ya validados contra el esquema de sus <see cref="CapabilityParameter"/> por
/// <c>CapabilityInvoker</c>. B1 muda acá los lectores de <c>AssistantToolArguments</c> (página, textos, ids, fechas y KAN-101).
/// </summary>
public sealed class CapabilityArguments(JsonElement json)
{
    /// <summary>El objeto JSON tal como llegó, que ya cumple el esquema.</summary>
    public JsonElement Json { get; } = json;
}
