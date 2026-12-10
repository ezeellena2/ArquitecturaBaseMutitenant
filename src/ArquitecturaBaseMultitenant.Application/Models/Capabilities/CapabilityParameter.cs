namespace ArquitecturaBaseMultitenant.Application.Models.Capabilities;

/// <summary>
/// Un parámetro de una capacidad, del que sale su esquema JSON. Puede ser un escalar, un objeto cerrado o una lista acotada.
/// </summary>
public sealed record CapabilityParameter(string Name, string Type, bool Required = false, string[]? Values = null)
{
    public IReadOnlyList<CapabilityParameter>? Fields { get; private init; }
    public CapabilityParameter? Item { get; private init; }
    public int? MaxItems { get; private init; }
    public int? TextLimit { get; init; }
    public int? IntegerLimit { get; init; }

    public static CapabilityParameter WithFields(string name, IReadOnlyList<CapabilityParameter> fields) =>
        new(name, "object") { Fields = fields };

    public static CapabilityParameter Array(string name, CapabilityParameter item, int maxItems) =>
        new(name, "array") { Item = item, MaxItems = maxItems };

    /// <summary>La página, desde 1.</summary>
    public static CapabilityParameter Page => new("page", "integer", true);
    /// <summary>El tamaño de la página, hasta <see cref="CapabilityLimits.PageRows"/>.</summary>
    public static CapabilityParameter PageSize => new("pageSize", "integer", true);
}
