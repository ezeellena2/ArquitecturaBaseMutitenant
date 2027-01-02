using ModelContextProtocol.Protocol;

namespace ArquitecturaBaseMultitenant.Api.Modules.Integrations.Mcp.Views;

/// <summary>
/// Los recursos de las dos direcciones: la ayuda de siempre y, en la de vistas, el archivo de la vista. El archivo no lleva datos,
/// pero se entrega solo a quien hoy puede revisar alguna acción.
/// </summary>
internal sealed class McpResourceEndpoint(McpHelpTool help, McpViewCatalog catalog, IHttpContextAccessor accessor)
{
    internal async ValueTask<ListResourcesResult> ListAsync(CancellationToken ct)
    {
        var listed = await help.ListResourcesAsync(ct);
        if (await HasViewAsync(ct))
            listed.Resources = [.. listed.Resources, new Resource { Uri = McpViewCatalog.ActionUri, Name = McpTexts.Get("View.Name"), MimeType = McpViewCatalog.MimeType }];
        return listed;
    }

    internal async ValueTask<ReadResourceResult> ReadAsync(ReadResourceRequestParams? request, CancellationToken ct)
    {
        if (request?.Uri != McpViewCatalog.ActionUri || !await HasViewAsync(ct)) return await help.ReadResourceAsync(request, ct);
        // Sin permisos de red: todo lo que necesita está adentro del archivo.
        return new ReadResourceResult
        {
            Contents = [new TextResourceContents { Uri = McpViewCatalog.ActionUri, MimeType = McpViewCatalog.MimeType, Text = catalog.Html! }],
        };
    }

    private async Task<bool> HasViewAsync(CancellationToken ct) => McpViewEndpoint.IsCurrent(accessor.HttpContext) && catalog.Html is not null
        && (await catalog.ListAsync(ct)).Any(tool => tool.Name == McpViewCatalog.UpdateName);
}
