namespace ArquitecturaBaseMultitenant.Api.Modules.Integrations.Mcp.Views;

/// <summary>
/// Marca la dirección MCP que muestra vistas. La ruta elige el catálogo, nunca acredita quién llama ni demuestra que llama una vista:
/// la credencial, el módulo y las cuotas se controlan igual en las dos.
/// </summary>
internal sealed class McpViewEndpoint
{
    internal const string Path = IntegrationCredentialMiddleware.Path + "/vistas";

    internal static bool IsCurrent(HttpContext? context) => context?.GetEndpoint()?.Metadata.GetMetadata<McpViewEndpoint>() is not null;
}
