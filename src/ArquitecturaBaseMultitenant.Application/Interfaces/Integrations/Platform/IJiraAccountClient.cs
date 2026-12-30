namespace ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Platform;

/// <summary>Consulta únicamente la identidad activa. Los proyectos y tipos los valida cada consumidor.</summary>
public interface IJiraAccountClient
{
    Task<string?> IdentifyAsync(string site, string email, string apiKey, CancellationToken ct);
}
