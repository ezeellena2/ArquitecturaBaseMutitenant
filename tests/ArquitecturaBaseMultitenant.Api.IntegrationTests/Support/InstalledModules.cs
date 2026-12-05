using ArquitecturaBaseMultitenant.Application.Services.Auth;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;

/// <summary>
/// Si un módulo quitable está instalado: existe su composición de Application (<c>Modules.&lt;M&gt;.&lt;M&gt;Module</c>). Una lista
/// fija de un test del núcleo que nombra piezas de un módulo las espera solo si está, así su retiro no la toca.
/// </summary>
internal static class InstalledModules
{
    public static bool IsInstalled(string module) =>
        typeof(TenantSpaceProvisioner).Assembly.GetType($"ArquitecturaBaseMultitenant.Application.Modules.{module}.{module}Module") is not null;
}
