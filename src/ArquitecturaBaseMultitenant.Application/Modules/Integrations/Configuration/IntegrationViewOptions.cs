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

    /// <summary>Las credenciales que usa un programa ya verificado. Vacía, nadie confirma desde una vista.</summary>
    public IReadOnlyList<Guid> ConfirmingCredentials { get; set; } = [];

    public static bool IsValid(IntegrationViewOptions options) =>
        options?.ConfirmingCredentials is { } credentials && credentials.All(id => id != Guid.Empty);
}
