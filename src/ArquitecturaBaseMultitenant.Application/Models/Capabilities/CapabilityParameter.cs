namespace ArquitecturaBaseMultitenant.Application.Models.Capabilities;

/// <summary>
/// Un parámetro de una capacidad, del que sale su esquema JSON: <c>integer</c>, <c>uuid</c>, <c>utc</c>, <c>month</c> o texto,
/// con sus valores permitidos si es una lista cerrada.
/// </summary>
public sealed record CapabilityParameter(string Name, string Type, bool Required = false, string[]? Values = null)
{
    /// <summary>La página, desde 1.</summary>
    public static CapabilityParameter Page => new("page", "integer", true);
    /// <summary>El tamaño de la página, hasta <see cref="CapabilityLimits.PageRows"/>.</summary>
    public static CapabilityParameter PageSize => new("pageSize", "integer", true);
}
