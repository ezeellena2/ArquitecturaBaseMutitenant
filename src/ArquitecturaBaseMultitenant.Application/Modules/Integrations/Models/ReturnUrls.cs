namespace ArquitecturaBaseMultitenant.Application.Modules.Integrations.Models;

/// <summary>Rutas del front propias del módulo Integraciones.</summary>
internal static class ReturnUrls
{
    public static string CredentialDetail(Guid credentialId) => $"/org/configuracion/integraciones/{credentialId:D}";
}
