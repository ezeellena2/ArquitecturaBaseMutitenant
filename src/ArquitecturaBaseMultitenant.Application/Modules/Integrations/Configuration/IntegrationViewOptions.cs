using ArquitecturaBaseMultitenant.Application.Modules.Integrations.Models;

namespace ArquitecturaBaseMultitenant.Application.Modules.Integrations.Configuration;

/// <summary>
/// La dirección MCP que muestra nuestras vistas en otro programa. De fábrica solo se revisa: confirmar se prende conexión por
/// conexión, después de comprobar con ese programa que la IA no recibe el comprobante ni puede pedirlo.
/// </summary>
public sealed class IntegrationViewOptions
{
    public const string SectionName = "Integrations:Views";

    /// <summary>El archivo compilado de la vista. Sin él, el de <c>wwwroot/mcp-views</c> que trae el build del front.</summary>
    public string? FilePath { get; set; }

    /// <summary>
    /// Las credenciales que usa un programa ya verificado, cada una como <c>identificador:prefijo</c>. El prefijo es la parte pública
    /// del secreto: al rotarlo cambia, y la credencial deja de confirmar hasta que se verifique de nuevo. Vacía, nadie confirma.
    /// </summary>
    public IReadOnlyList<string> ConfirmingCredentials { get; set; } = [];

    /// <summary>Si esa credencial, con ese secreto, es de un programa verificado.</summary>
    public bool Confirms(Guid credentialId, string prefix) => ConfirmingCredentials.Any(entry =>
        TryRead(entry, out var id, out var verified) && id == credentialId && string.Equals(verified, prefix, StringComparison.Ordinal));

    /// <summary>Una entrada mal escrita no se ignora: sin aviso, parecería que confirmar quedó prendido.</summary>
    public static bool IsValid(IntegrationViewOptions options) =>
        options?.ConfirmingCredentials is { } credentials && credentials.All(entry => TryRead(entry, out _, out _));

    private static bool TryRead(string? entry, out Guid credentialId, out string prefix)
    {
        prefix = string.Empty;
        credentialId = Guid.Empty;
        if (entry?.Split(':') is not [var id, var written] || !Guid.TryParseExact(id, "D", out credentialId) || credentialId == Guid.Empty
            || !IntegrationCredentialToken.IsPrefix(written)) return false;
        prefix = written;
        return true;
    }
}
