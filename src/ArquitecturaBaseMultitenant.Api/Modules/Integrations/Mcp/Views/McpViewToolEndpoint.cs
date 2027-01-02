using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Organization;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ModelContextProtocol.Protocol;

namespace ArquitecturaBaseMultitenant.Api.Modules.Integrations.Mcp.Views;

/// <summary>
/// Atiende la dirección de vistas: reparte cada llamada a su herramienta y deja lo demás a la de siempre. La que guarda directo de
/// una acción activada no existe acá, tampoco por su nombre.
/// </summary>
internal sealed class McpViewToolEndpoint(McpViewCatalog catalog, McpCapabilityCatalog direct, McpToolEndpoint technical, McpActionReviewTool review,
    McpActionChoicesTool choices, McpActionConfirmTool confirm, McpActionStatusTool status, McpToolResults results, ITenantAvailability availability, ITenantContext tenant)
{
    internal async ValueTask<ListToolsResult> ListAsync(CancellationToken ct) => new() { Tools = [.. await catalog.ListAsync(ct)] };

    internal async ValueTask<CallToolResult> CallAsync(CallToolRequestParams? request, ClientCapabilities? capabilities, CancellationToken ct)
    {
        var name = request?.Name ?? string.Empty;
        var confirms = name is McpViewCatalog.ConfirmName or McpViewCatalog.StatusName;
        var forView = confirms || name is McpViewCatalog.UpdateName or McpViewCatalog.OptionsName;
        if (forView && (catalog.Html is null || (confirms && !catalog.CanConfirm))) throw McpToolEndpoint.ToolNotFound();
        var action = forView ? null : await catalog.FindReviewAsync(name, ct);
        if (!forView && action is null)
        {
            if ((await direct.ListAsync(ct, name)).SingleOrDefault()?.Action is { Definition.HasView: true }) throw McpToolEndpoint.ToolNotFound();
            return await technical.CallAsync(request, ct);
        }
        if ((await availability.GetAsync(tenant.RequiredTenantId, ct)).Rejection is { } paused) return results.Error(paused);

        var arguments = JsonSerializer.SerializeToElement(request?.Arguments ?? new Dictionary<string, JsonElement>(StringComparer.Ordinal));
        if (action is not null) return await review.ReviewAsync(action, arguments, McpViewCatalog.AnnouncesViews(capabilities), ct);
        return name switch
        {
            McpViewCatalog.UpdateName => await review.UpdateAsync(arguments, ct),
            McpViewCatalog.OptionsName => await choices.ListAsync(arguments, ct),
            McpViewCatalog.StatusName => await status.ReadAsync(arguments, ct),
            _ => await confirm.ConfirmAsync(arguments, ct),
        };
    }
}
