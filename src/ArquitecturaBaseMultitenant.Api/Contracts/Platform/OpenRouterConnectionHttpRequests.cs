using ArquitecturaBaseMultitenant.Application.Models.Platform;

namespace ArquitecturaBaseMultitenant.Api.Contracts.Platform;

/// <summary>Sin clave comprueba la conexión vigente. Con clave prueba una candidata sin reemplazar la actual.</summary>
public sealed record TestOpenRouterConnectionHttpRequest(uint? Version, string? ApiKey)
{
    public TestOpenRouterConnectionRequest ToModel() => new(Version, ApiKey);
    public override string ToString() => nameof(TestOpenRouterConnectionHttpRequest);
}

/// <summary>Confirma la clave ya probada con su referencia temporal y el motivo. La clave no vuelve a viajar.</summary>
public sealed record SaveOpenRouterConnectionHttpRequest(uint? Version, Guid? TestId, string? Reason)
{
    public SaveOpenRouterConnectionRequest ToModel() => new(Version, TestId, Reason);
    public override string ToString() => nameof(SaveOpenRouterConnectionHttpRequest);
}
