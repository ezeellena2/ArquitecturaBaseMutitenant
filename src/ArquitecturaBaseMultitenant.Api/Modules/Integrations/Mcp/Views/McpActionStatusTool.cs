using System.Globalization;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Models.AssistantActions;
using ArquitecturaBaseMultitenant.Application.Services.Capabilities;
using ModelContextProtocol.Protocol;

namespace ArquitecturaBaseMultitenant.Api.Modules.Integrations.Mcp.Views;

/// <summary>
/// Dice cómo quedó algo cuando se perdió la respuesta al confirmar, sin guardar ni reintentar. Con recibo, asegura que se hizo. Sin
/// él no lo afirma: muestra cómo está ahora, con los permisos de este momento.
/// </summary>
internal sealed class McpActionStatusTool(McpActionReviewInvoker reviews, McpReviewReceiptProtector protector, McpViewCatalog catalog,
    McpActionReviewTool review, McpActionConfirmTool confirm, McpToolResults results)
{
    internal async Task<CallToolResult> ReadAsync(JsonElement arguments, CancellationToken ct)
    {
        if (McpActionReviewTool.Read<StatusInput>(arguments) is not { } input || protector.OpenDraft(input.Draft) is not { } seal)
            return results.Error(McpActionReviewTool.Stale);
        if (await catalog.FindByKeyAsync(seal.ActionKey, ct) is not { } action) return await review.BlockAsync(seal.ActionKey, ct);
        CultureInfo.CurrentUICulture = CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(seal.Culture);

        var saved = await confirm.FindSavedAsync(action, seal, ct);
        if (saved.IsFailure) return await review.FailAsync(action, saved.Error, ct);
        if (saved.Value is { } done) return done;
        // Un alta todavía no tiene un registro que mirar.
        if (seal.TargetId is null) return Unconfirmed(McpTexts.Get("View.NotSavedYet"));

        var now = await reviews.ReviewAsync(action, new AssistantActionReviewInput(action.Definition, null, seal.TargetId, []), ct);
        if (now.IsSuccess) return Unconfirmed(now.Value.Result is { } current ? Describe(action.Definition, current, seal) : null);
        // Sin permiso se retiran los datos. Cualquier otro motivo, como que ya no exista, es cómo está ahora.
        var failed = await review.FailAsync(action, now.Error, ct);
        return failed.IsError == true ? Unconfirmed(results.TextOf(now.Error.Code)) : failed;
    }

    private CallToolResult Unconfirmed(string? current) =>
        results.View(new AssistantActionView(AssistantActionView.Unconfirmed) { CurrentSummary = current }, McpTexts.Get("View.Unconfirmed"));

    // Solo los campos que se iban a cambiar y de los que se sabe cómo están: lo que no se sabe no se completa.
    private static string? Describe(AssistantActionDefinition action, AssistantActionViewResult current, McpSealedReview seal)
    {
        var proposal = current.View.Proposal!;
        if (action.Kind == AssistantActionKind.Remove) return proposal.Target is { } still ? McpTexts.With("View.StillThere", still.Label) : null;
        string?[] parts =
        [
            proposal.Target?.Label,
            .. proposal.Fields.Where(field => seal.Values.Any(value => value.Field == field.Name))
                .Select(field => current.Controls.TryGetValue(field.Name, out var control) && AssistantActionViewBuilder.TextOf(control) is { } text ? $"{field.FieldName}: {text}" : null),
        ];
        var known = string.Join(" · ", parts.OfType<string>());
        return known.Length == 0 ? null : McpTexts.With("View.Now", known);
    }

    private sealed record StatusInput(string? Draft);
}
