using ArquitecturaBaseMultitenant.Application.Modules.Integrations.Configuration;
using Microsoft.Extensions.Options;

namespace ArquitecturaBaseMultitenant.Api.Modules.Integrations.Mcp.Views;

/// <summary>
/// El HTML único de la vista, que compila el front y se lee una sola vez al arrancar. Si no está, la dirección de vistas contesta la
/// revisión en texto con el enlace a la aplicación, sin guardar, y queda un aviso en los registros.
/// </summary>
internal sealed partial class McpViewFile
{
    private const string PublishedPath = "mcp-views/accion.html";

    public McpViewFile(IWebHostEnvironment environment, IOptions<IntegrationViewOptions> options, ILogger<McpViewFile> logger)
    {
        var path = options.Value.FilePath is { Length: > 0 } configured ? configured
            : string.IsNullOrEmpty(environment.WebRootPath) ? null : Path.Combine(environment.WebRootPath, PublishedPath);
        if (path is not null && File.Exists(path)) Html = File.ReadAllText(path);
        else LogMissing(logger);
    }

    internal string? Html { get; }

    [LoggerMessage(Level = LogLevel.Warning, Message = "The MCP action view file is missing. The views endpoint answers with text and a link to the application")]
    private static partial void LogMissing(ILogger logger);
}
