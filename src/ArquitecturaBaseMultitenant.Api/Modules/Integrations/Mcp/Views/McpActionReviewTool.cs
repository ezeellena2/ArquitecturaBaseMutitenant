using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using ArquitecturaBaseMultitenant.Api.Modules.Integrations.Mcp.Writers;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Capabilities;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.AssistantActions;
using ArquitecturaBaseMultitenant.Domain.Capabilities;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ModelContextProtocol.Protocol;

namespace ArquitecturaBaseMultitenant.Api.Modules.Integrations.Mcp.Views;

/// <summary>
/// Entrega la revisión de una acción: a la IA, un texto corto; a la vista, los datos y el borrador para seguir. Traduce también los
/// cortes (sin permiso, con el módulo apagado o sin nada que mostrar) al estado que dibuja la vista.
/// </summary>
internal sealed class McpActionReviewTool(McpActionReviewInvoker reviews, McpReviewReceiptProtector protector, McpViewCatalog catalog,
    McpToolResults results, IEnumerable<IAssistantScreenSource> screens, IEnumerable<IAssistantActionSource> sources, IFeatureService features,
    IPublicOrigin origin, McpViewReferenceReader reference)
{
    internal const string MetaKey = "portal/view";

    /// <summary>La revisión que pide la IA, con lo que entendió.</summary>
    internal async Task<CallToolResult> ReviewAsync(McpAction action, JsonElement arguments, bool announcesViews, CancellationToken ct)
    {
        var input = McpActionArguments.ParseForReview(action.Definition, action.Source.Texts, arguments);
        if (input.IsFailure) return results.Error(input.Error);
        var reviewed = await reviews.ReviewAsync(action, input.Value, ct);
        if (reviewed.IsFailure) return results.Error(reviewed.Error);
        // La IA recibe el detalle solo si la persona no lo va a ver en la vista.
        return await DeliverAsync(action, reviewed.Value, describe: catalog.Html is null || !announcesViews, ct);
    }

    /// <summary>La misma revisión después de que la persona corrigió algo en la vista.</summary>
    internal async Task<CallToolResult> UpdateAsync(JsonElement arguments, CancellationToken ct)
    {
        if (Read<UpdateInput>(arguments) is not { } input || protector.OpenDraft(input.Draft) is not { } seal) return results.Error(Stale);
        if (await catalog.FindByKeyAsync(seal.ActionKey, ct) is not { } action) return await BlockAsync(seal.ActionKey, ct);
        var previous = new AssistantActionReviewInput(action.Definition, null, seal.TargetId, seal.Inputs) { Issues = seal.Issues };
        var changed = McpActionArguments.ParseChanges(action.Definition, previous, input.Changes ?? []);
        if (changed.IsFailure) return results.Error(changed.Error);
        var reviewed = await reviews.ReviewAsync(action, changed.Value, ct);
        return reviewed.IsFailure ? await FailAsync(action, reviewed.Error, ct) : await DeliverAsync(action, reviewed.Value, describe: false, ct);
    }

    /// <summary>
    /// Un rechazo para la vista: perder el permiso o la empresa retira los datos; lo demás se corrige sobre lo que ya mostraba.
    /// </summary>
    internal async Task<CallToolResult> FailAsync(McpAction action, Error error, CancellationToken ct) =>
        error.Code == CapabilityErrors.NotAvailable.Code || error.Code == CompanyErrors.NotFound.Code ? await BlockAsync(action.Definition.Key, ct) : results.Error(error);

    /// <summary>La acción ya no está para esta credencial: dice si es el módulo o el permiso, sin mostrar ningún dato.</summary>
    internal async Task<CallToolResult> BlockAsync(string actionKey, CancellationToken ct)
    {
        var definition = sources.SelectMany(source => source.Definitions).SingleOrDefault(action => action.Key == actionKey && action.HasView);
        var reason = "accessLost";
        foreach (var module in definition?.Modules ?? [])
            if (!await features.IsEnabledAsync(module, ct)) reason = "moduleOff";
        return results.View(new AssistantActionView(AssistantActionView.Blocked) { Reason = reason }, results.TextOf(CapabilityErrors.NotAvailable.Code));
    }

    /// <summary>Lo revisado ya no vale: venció, se abrió en otra conexión o cambió algo desde que se vio.</summary>
    internal static readonly Error Stale = RequestErrors.ConcurrencyConflict;

    internal static T? Read<T>(JsonElement arguments) where T : class
    {
        try
        {
            return arguments.Deserialize<T>(InputJson);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static readonly JsonSerializerOptions InputJson = new(JsonSerializerDefaults.Web) { UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow };

    private async Task<CallToolResult> DeliverAsync(McpAction action, McpReviewed reviewed, bool describe, CancellationToken ct)
    {
        var url = UrlOf(action.Definition, reviewed.Seal.TargetId);
        var title = action.Source.Texts.GetString($"Action.{action.Definition.Key}.Name", CultureInfo.CurrentUICulture) ?? action.Definition.Id;
        if (reviewed.Result is not { } result)
            return results.View(new AssistantActionView(AssistantActionView.Blocked) { Reason = "unsupported" },
                $"{McpTexts.With("View.Unsupported", title)} {McpTexts.With("View.OpenApp", url)}", new JsonObject { [MetaKey] = new JsonObject { ["openUrl"] = url } });

        var text = new StringBuilder(McpTexts.With("View.Shown", title)).Append(' ')
            .Append(catalog.CanConfirm ? McpTexts.Get("View.Confirm") : McpTexts.With("View.OpenApp", url));
        if (describe) Describe(text, result.View);
        var meta = new JsonObject
        {
            ["draft"] = protector.SealDraft(reviewed.Seal),
            ["controls"] = NodeOf(result.Controls),
            ["reference"] = await reference.ReadAsync(result.View, ct) is { } data ? NodeOf(data) : null,
            ["canConfirm"] = catalog.CanConfirm,
            ["openUrl"] = url,
            ["kind"] = JsonNamingPolicy.CamelCase.ConvertName(action.Definition.Kind.ToString()),
            ["destructive"] = McpCapabilityCatalog.IsDestructive(action.Definition),
        };
        return results.View(result.View, text.ToString(), new JsonObject { [MetaKey] = meta });
    }

    private JsonNode? NodeOf(object value) => JsonNode.Parse(results.ToViewJson(value).GetRawText());

    // La revisión en texto, para un programa que no muestra vistas: lo mismo que se vería, sin identificadores.
    private static void Describe(StringBuilder text, AssistantActionView view)
    {
        var proposal = view.Proposal!;
        if (proposal.Target is { } target) text.Append('\n').Append("- ").Append(target.Label).Append(target.Detail is null ? null : $" ({target.Detail})");
        foreach (var value in proposal.Values.Where(value => value.Doubt is null))
        {
            var name = proposal.Fields.Single(field => field.Name == value.Field).FieldName;
            var shown = value.Label ?? (value.Value.ValueKind == JsonValueKind.Object ? value.FieldName : value.Value.ToString());
            text.Append('\n').Append("- ").Append(name).Append(": ").Append(shown);
        }
        foreach (var detail in proposal.Details ?? []) text.Append('\n').Append("- ").Append(detail);
        foreach (var issue in view.Issues ?? []) text.Append('\n').Append("- ").Append(issue.Message);
    }

    // La pantalla de siempre de esa acción, sin datos en la dirección.
    private string UrlOf(AssistantActionDefinition action, Guid? targetId)
    {
        var route = screens.SelectMany(source => source.Screens).SingleOrDefault(screen => screen.Key == action.Screen)?.Route ?? "/";
        return origin.Absolute(targetId is { } id ? route.Replace("{id}", id.ToString("D"), StringComparison.Ordinal) : route);
    }

    private sealed record UpdateInput(string? Draft, IReadOnlyList<AssistantActionInput>? Changes);
}
