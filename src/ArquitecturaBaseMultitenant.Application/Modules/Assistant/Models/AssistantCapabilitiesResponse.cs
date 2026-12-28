using System.Text.Json.Serialization;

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
