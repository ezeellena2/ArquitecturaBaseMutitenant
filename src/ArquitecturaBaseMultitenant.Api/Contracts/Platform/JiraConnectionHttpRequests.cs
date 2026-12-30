using ArquitecturaBaseMultitenant.Application.Models.Platform;

namespace ArquitecturaBaseMultitenant.Api.Contracts.Platform;

/// <summary>Alta, comprobación de la conexión vigente o renovación. Nunca se solicita la clave anterior.</summary>
public sealed record TestJiraConnectionHttpRequest(uint? Version, string? Site, string? Email, string? ApiKey)
{
    public TestJiraConnectionRequest ToModel() => new(Version, Site, Email, ApiKey);
    public override string ToString() => nameof(TestJiraConnectionHttpRequest);
}

/// <summary>La verificación de la sesión se hace por la ruta común de Plataforma.</summary>
public sealed record SaveJiraConnectionHttpRequest(uint? Version, Guid? TestId, string? Reason)
{
    public SaveJiraConnectionRequest ToModel() => new(Version, TestId, Reason);
    public override string ToString() => nameof(SaveJiraConnectionHttpRequest);
}
