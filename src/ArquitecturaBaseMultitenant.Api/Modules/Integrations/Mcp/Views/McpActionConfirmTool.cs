using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using ArquitecturaBaseMultitenant.Api.Modules.Integrations.Mcp.Writers;
using ArquitecturaBaseMultitenant.Application.Models.AssistantActions;
using ArquitecturaBaseMultitenant.Application.Models.Idempotency;
using ArquitecturaBaseMultitenant.Application.Modules.Integrations.Services;
using ArquitecturaBaseMultitenant.Domain.Capabilities;
using ArquitecturaBaseMultitenant.Domain.Results;
using ModelContextProtocol.Protocol;

namespace ArquitecturaBaseMultitenant.Api.Modules.Integrations.Mcp.Views;

/// <summary>
/// Confirma desde la vista, en dos llamadas que hace la vista al tocar el botón. Con el borrador emite el comprobante de exactamente
/// lo que se vio; con el comprobante vuelve a comprobar todo y guarda. El comprobante ata lo que se guarda con lo que se vio, pero no
/// prueba quién llama: quien tenga el borrador y esta herramienta lo consigue. Por eso está apagada salvo para una conexión verificada.
/// </summary>
internal sealed class McpActionConfirmTool(McpActionReviewInvoker reviews, McpReviewReceiptProtector protector, McpViewCatalog catalog,
    McpActionReviewTool review, McpActionInvoker actions, IntegrationCapabilityCaller caller, McpToolResults results, TimeProvider clock)
{
    internal async Task<CallToolResult> ConfirmAsync(JsonElement arguments, CancellationToken ct)
    {
        if (!catalog.CanConfirm) return results.Error(CapabilityErrors.NotAvailable);
        // Una de las dos: el pedido del comprobante o el comprobante.
        if (McpActionReviewTool.Read<ConfirmInput>(arguments) is not { } input || input.Draft is null == input.Receipt is null) return results.Error(McpActionReviewTool.Stale);
        var saving = input.Receipt is not null;
        if ((saving ? protector.OpenReceipt(input.Receipt) : protector.OpenDraft(input.Draft)) is not { } seal) return results.Error(McpActionReviewTool.Stale);
        if (await catalog.FindByKeyAsync(seal.ActionKey, ct) is not { } action) return await review.BlockAsync(seal.ActionKey, ct);

        // Lo que se compara es lo que se vio, en el idioma en que se vio.
        CultureInfo.CurrentUICulture = CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(seal.Culture);
        var confirmed = seal.ToResolution(action.Definition);
        // Si ya se guardó, lo dice aunque haya vencido: volver a tocar o a abrir nunca repite.
        var recovered = await FindSavedAsync(action, seal, ct);
        if (recovered.IsFailure) return await review.FailAsync(action, recovered.Error, ct);
        if (recovered.Value is { } already) return already;
        if (!seal.IsReady || seal.ExpiresAtUtc <= clock.GetUtcNow().UtcDateTime || seal.TargetKind != action.Definition.Target?.ReadRoute)
            return results.Error(McpActionReviewTool.Stale);

        var current = await reviews.ReadAgainAsync(action, seal, ct);
        if (current.IsFailure) return await review.FailAsync(action, current.Error, ct);
        if (current.Value is not { Result: not null, Seal: { IsReady: true } now } || now.ContentHash != seal.ContentHash)
            return results.Error(McpActionReviewTool.Stale);
        if (!saving)
            return results.View(new { ready = true }, McpTexts.Get("View.Ready"), new JsonObject
            {
                [McpActionReviewTool.MetaKey] = new JsonObject { ["receipt"] = protector.SealReceipt(now with { Culture = seal.Culture }) },
            });

        var saved = await actions.ConfirmAsync(action.Source, confirmed, RequestOf(action.Definition, seal), caller, ct);
        return saved.IsFailure ? await review.FailAsync(action, saved.Error, ct) : Done(action, seal, saved.Value);
    }

    /// <summary>Lo guardado con la clave de esa revisión, leído de su recibo. Nada si no se guardó o si la acción no deja recibo.</summary>
    internal async Task<Result<CallToolResult?>> FindSavedAsync(McpAction action, McpSealedReview seal, CancellationToken ct)
    {
        if (RequestOf(action.Definition, seal) is not { } request) return (CallToolResult?)null;
        var recovered = await actions.RecoverAsync(seal.ToResolution(action.Definition), request, caller, ct);
        if (recovered.IsFailure) return recovered.Error;
        return recovered.Value is { } saved ? Done(action, seal, saved) : null;
    }

    // La misma clave para todos los comprobantes de una revisión: tocar dos veces es un solo intento. Las ediciones y las bajas sin
    // comprobante durable van con la versión que se vio.
    private static IdempotentRequest? RequestOf(AssistantActionDefinition action, McpSealedReview seal) =>
        McpActionArguments.NeedsKey(action)
            ? new IdempotentRequest(seal.AttemptKey, seal.ContentHash, $"mcp:{McpCapabilityCatalog.Name(action.Id, action.Version)}") : null;

    private CallToolResult Done(McpAction action, McpSealedReview seal, AssistantActionSaved saved)
    {
        // Guardó y perdió el acceso antes de entregar: se dice que quedó, sin ningún dato.
        if (saved.Withheld is not null)
        {
            var hidden = McpTexts.Get("View.SavedWithoutAccess");
            return results.View(new AssistantActionView(AssistantActionView.Done) { Summary = hidden }, hidden);
        }
        var title = action.Source.Texts.GetString($"Action.{action.Definition.Key}.Name", CultureInfo.CurrentUICulture)!;
        var summary = seal.Subject is { } subject ? $"{title}: {subject}" : title;
        return results.View(new AssistantActionView(AssistantActionView.Done) { Summary = summary }, summary);
    }

    private sealed record ConfirmInput(string? Draft, string? Receipt);
}
