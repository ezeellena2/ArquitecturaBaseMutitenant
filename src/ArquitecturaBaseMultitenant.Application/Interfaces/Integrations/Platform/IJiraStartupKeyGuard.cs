namespace ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Platform;

/// <summary>Permite a cada consumidor detectar su clave de arranque en un motivo sin exponerla a Plataforma.</summary>
public interface IJiraStartupKeyGuard
{
    bool ContainsKey(string reason);
}
