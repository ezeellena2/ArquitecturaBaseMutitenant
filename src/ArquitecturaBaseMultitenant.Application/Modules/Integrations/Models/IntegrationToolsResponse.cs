namespace ArquitecturaBaseMultitenant.Application.Modules.Integrations.Models;

/// <summary>Datos para conectar un cliente. La vista previa nunca contiene una credencial ni sus secretos.</summary>
public sealed record IntegrationToolsResponse(string Address, DateTime? LastUsedAtUtc, IReadOnlyList<IntegrationToolResponse> Tools);

public sealed record IntegrationToolResponse(string Name, string Title, string Description, bool Saves, string? Permission,
    string Example, bool? Visible, bool ReadsThirdPartyText);
