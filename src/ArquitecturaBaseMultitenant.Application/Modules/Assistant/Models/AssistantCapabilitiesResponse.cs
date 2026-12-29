using System.Text.Json.Serialization;
using ArquitecturaBaseMultitenant.Application.Models.AssistantActions;
using ArquitecturaBaseMultitenant.Application.Models.Capabilities;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;

/// <summary>Catálogo localizado y acotado por las fuentes instaladas. Las capacidades nunca incluyen valores de registros.</summary>
public sealed record AssistantCapabilitiesResponse(IReadOnlyList<AssistantCapabilityArea> Areas)
{
    [JsonIgnore]
    internal IReadOnlyList<AssistantReadRequirement> Requirements { get; init; } = [];

    /// <summary>Solo para responder una pregunta concreta del mismo acceso. No se publica en el catálogo HTTP.</summary>
    [JsonIgnore]
    internal IReadOnlyList<AssistantCatalogExplanation> Explanations { get; init; } = [];
}

internal sealed record AssistantCatalogExplanation(string Example, string Description, string Message);

public sealed record AssistantCapabilityArea(string Access, string Area, IReadOnlyList<AssistantCapabilityItem> Items);

public sealed record AssistantCapabilityItem(string Kind, string Key, int Version, string Example, string Description,
    string? ConfirmIn, string? Permission, IReadOnlyList<AssistantCapabilityChannel> Channels);

public sealed record AssistantCapabilityChannel(string Channel, bool On, string? Reason);

/// <summary>Declaración del área antes de aplicar el acceso y los canales habilitados.</summary>
internal sealed record AssistantCatalogEntry(string Kind, string Key, int Version, string Area, string Example, string Description,
    IReadOnlyList<string> Modules, IReadOnlyList<string> Required, IReadOnlyList<string> AnyOf, CapabilityExposure Exposure,
    bool Mcp, AssistantActionDefinition? Action = null, string? McpExclusion = null);
