#pragma warning disable MCPEXP003 // La extensión de vistas es experimental: queda encerrada en esta clase, con la versión fija del resto de MCP.
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using ArquitecturaBaseMultitenant.Api.Modules.Integrations.Mcp.Writers;
using ArquitecturaBaseMultitenant.Application.Models.AssistantActions;
using ArquitecturaBaseMultitenant.Application.Modules.Integrations.Configuration;
using Microsoft.Extensions.Options;
using ModelContextProtocol.Extensions.Apps;
using ModelContextProtocol.Protocol;

namespace ArquitecturaBaseMultitenant.Api.Modules.Integrations.Mcp.Views;

/// <summary>
/// El catálogo de la dirección de vistas. Por cada acción activada ofrece revisar en lugar de la herramienta que guarda, y suma las
/// que puede llamar solo la vista. Lo demás queda como en la dirección técnica.
/// </summary>
internal sealed partial class McpViewCatalog(McpCapabilityCatalog catalog, McpViewFile file, IOptions<IntegrationViewOptions> options,
    IHttpContextAccessor accessor)
{
    internal const string ActionUri = "ui://portal/accion";
    internal const string UpdateName = "action_update_v1";
    internal const string OptionsName = "action_options_v1";
    internal const string ConfirmName = "action_confirm_v1";
    internal const string StatusName = "action_status_v1";
    /// <summary>Un borrador o un comprobante sellado. Más que esto no lo emitió este servidor.</summary>
    internal const int MaxSealLength = 200_000;

    internal static string MimeType => McpApps.HtmlMimeType;

    internal string? Html => file.Html;

    /// <summary>
    /// Si esta conexión puede confirmar desde la vista. Se prende por credencial, cuando se comprobó que su programa reserva la
    /// llamada y su respuesta a la vista. Vale para el secreto con que se comprobó: al rotarlo solo se revisa, hasta verificar de nuevo.
    /// </summary>
    internal bool CanConfirm => Html is not null
        && accessor.HttpContext?.Items[IntegrationCredentialAuthenticationHandler.CredentialKey] is IntegrationCredentialAuthenticationHandler.VerifiedCredential credential
        && options.Value.Confirms(credential.Row.CredentialId, credential.Prefix);

    /// <summary>Si el programa avisó en este pedido que muestra vistas. No haberlo avisado no prueba lo contrario.</summary>
    internal static bool AnnouncesViews(ClientCapabilities? capabilities) =>
        capabilities is not null && McpApps.GetUiCapability(capabilities)?.MimeTypes?.Contains(McpApps.HtmlMimeType) == true;

    internal async Task<IReadOnlyList<Tool>> ListAsync(CancellationToken ct)
    {
        var tools = new List<Tool>();
        var hasView = false;
        foreach (var entry in await catalog.ListAsync(ct))
        {
            if (entry.Action is not { Definition.HasView: true } action)
            {
                tools.Add(entry.Tool);
                continue;
            }
            hasView = true;
            tools.Add(DescribeReview(action, entry.Tool.Description));
        }
        if (hasView && Html is not null)
        {
            tools.Add(ForView(UpdateName, "View.UpdateTool", readOnly: true, UpdateSchema()));
            tools.Add(ForView(OptionsName, "View.OptionsTool", readOnly: true, OptionsSchema()));
            if (CanConfirm)
            {
                tools.Add(ForView(ConfirmName, "View.ConfirmTool", readOnly: false, ConfirmSchema()));
                tools.Add(ForView(StatusName, "View.StatusTool", readOnly: true, StatusSchema()));
            }
        }
        return [.. tools.OrderBy(tool => tool.Name, StringComparer.Ordinal)];
    }

    /// <summary>La acción que revisa esa herramienta, si la credencial la puede usar ahora.</summary>
    internal async Task<McpAction?> FindReviewAsync(string toolName, CancellationToken ct) =>
        ReviewName().Match(toolName) is { Success: true } name
            ? await FindAsync($"{name.Groups["key"].Value}_v{name.Groups["version"].Value}", ct) : null;

    /// <summary>Una acción activada por su clave, <c>users.invite@1</c>, con los permisos y los módulos de ahora.</summary>
    internal async Task<McpAction?> FindByKeyAsync(string actionKey, CancellationToken ct)
    {
        var parts = actionKey.Split('@');
        return parts.Length == 2 ? await FindAsync($"{parts[0].Replace('.', '_')}_v{parts[1]}", ct) : null;
    }

    private async Task<McpAction?> FindAsync(string directName, CancellationToken ct) =>
        (await catalog.ListAsync(ct, directName)).SingleOrDefault()?.Action is { Definition.HasView: true } action ? action : null;

    private Tool DescribeReview(McpAction action, string? description)
    {
        var name = McpCapabilityCatalog.Name(action.Definition.Id, action.Definition.Version);
        var version = name.LastIndexOf("_v", StringComparison.Ordinal);
        var tool = new Tool
        {
            Name = name[..version] + "_review" + name[version..],
            Description = McpTexts.With("View.ReviewTool", description ?? string.Empty),
            Annotations = new ToolAnnotations { ReadOnlyHint = true, DestructiveHint = false },
            InputSchema = McpActionSchema.ForReview(action.Definition, action.Source.Texts),
        };
        return Html is null ? tool : WithView(tool, [McpUiToolVisibility.Model, McpUiToolVisibility.App]);
    }

    private static Tool ForView(string name, string text, bool readOnly, JsonObject schema) => WithView(new Tool
    {
        Name = name,
        Description = McpTexts.Get(text),
        Annotations = new ToolAnnotations { ReadOnlyHint = readOnly, DestructiveHint = !readOnly },
        InputSchema = JsonSerializer.SerializeToElement(schema),
    }, [McpUiToolVisibility.App]);

    private static Tool WithView(Tool tool, IList<string> visibility)
    {
        tool.Meta = new JsonObject
        {
            ["ui"] = JsonSerializer.SerializeToNode(new McpUiToolMeta { ResourceUri = ActionUri, Visibility = visibility }, McpApps.SerializerOptions),
        };
        return tool;
    }

    private static JsonObject UpdateSchema() => McpSchemas.Object(new JsonObject
    {
        ["draft"] = McpSchemas.Text(MaxSealLength),
        ["changes"] = McpSchemas.Array(McpSchemas.Object(new JsonObject
        {
            ["field"] = McpSchemas.Text(AssistantActionLimits.TextLength),
            ["value"] = new JsonObject(),
        }, "field", "value"), 50),
    }, "draft");

    private static JsonObject OptionsSchema() => McpSchemas.Object(new JsonObject
    {
        ["draft"] = McpSchemas.Text(MaxSealLength),
        ["field"] = McpSchemas.Text(AssistantActionLimits.TextLength),
        ["search"] = McpSchemas.Text(AssistantActionLimits.TextLength),
        ["page"] = new JsonObject { ["type"] = "integer", ["minimum"] = 1, ["maximum"] = MaxPage },
        ["dependsOn"] = McpSchemas.Text(AssistantActionLimits.TextLength),
    }, "draft", "field");

    private static JsonObject StatusSchema() => McpSchemas.Object(new JsonObject { ["draft"] = McpSchemas.Text(MaxSealLength) }, "draft");

    private static JsonObject ConfirmSchema() => McpSchemas.Object(new JsonObject
    {
        ["draft"] = McpSchemas.Text(MaxSealLength),
        ["receipt"] = McpSchemas.Text(MaxSealLength),
    });

    /// <summary>Más allá no hay una lista que una persona recorra: se busca.</summary>
    internal const int MaxPage = 1000;

    [GeneratedRegex(@"^(?<key>[a-z_]+)_review_v(?<version>\d{1,4})$", RegexOptions.CultureInvariant)]
    private static partial Regex ReviewName();
}
#pragma warning restore MCPEXP003
