namespace ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Platform;

/// <summary>Permite a cada consumidor decir en qué proyecto trabaja, para comprobar los permisos sin que Plataforma lo conozca.</summary>
public interface IJiraProjectSource
{
    string? ProjectKey { get; }
}
