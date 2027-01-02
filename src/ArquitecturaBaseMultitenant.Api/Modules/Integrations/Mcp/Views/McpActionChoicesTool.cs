using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.AssistantActions;
using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Models.AssistantActions;
using ArquitecturaBaseMultitenant.Application.Modules.Integrations.Services;
using ArquitecturaBaseMultitenant.Domain.Results;
using ModelContextProtocol.Protocol;

namespace ArquitecturaBaseMultitenant.Api.Modules.Integrations.Mcp.Views;

/// <summary>Lo que la persona puede elegir en un campo de la vista, de a páginas y con búsqueda. La fuente filtra antes de paginar.</summary>
internal sealed class McpActionChoicesTool(McpActionReviewInvoker reviews, McpReviewReceiptProtector protector, McpViewCatalog catalog,
    McpActionReviewTool review, IntegrationCapabilityCaller caller, McpToolResults results)
{
    internal async Task<CallToolResult> ListAsync(JsonElement arguments, CancellationToken ct)
    {
        if (McpActionReviewTool.Read<OptionsInput>(arguments) is not { } input || protector.OpenDraft(input.Draft) is not { } seal)
            return results.Error(McpActionReviewTool.Stale);
        if (await catalog.FindByKeyAsync(seal.ActionKey, ct) is not { } action) return await review.BlockAsync(seal.ActionKey, ct);
        var field = action.Definition.Fields.SingleOrDefault(item => item.Name == input.Field
            && item.Type is AssistantActionFieldType.Choice or AssistantActionFieldType.Choices or AssistantActionFieldType.Record);
        var page = input.Page ?? PagedRequest.DefaultPage;
        if (field is null || page is < PagedRequest.DefaultPage or > McpViewCatalog.MaxPage
            || input.Search is { Length: > AssistantActionLimits.TextLength }) return results.Error(Invalid(input.Field));
        // Sin lo que depende elegido todavía no hay nada para ofrecer.
        if (field.DependsOn is not null && string.IsNullOrWhiteSpace(input.DependsOn)) return results.Success(new ChoicesPage([], page, false));

        if (await ActionSaveInvoker.PermissionAsync(caller, action.Definition, seal.CompanyId, ct) is { } denied) return await review.FailAsync(action, denied, ct);
        var parent = field.DependsOn is null ? null : input.DependsOn;
        var request = new AssistantActionChoiceRequest(action.Definition, field.Name, input.Search, page, parent)
        {
            DependsOnId = Guid.TryParse(parent, out var id) ? id : null,
        };
        var listed = await reviews.InReadOnlyAsync(action, (source, inner) => source.ListChoicesAsync(request, inner), ct);
        if (listed.IsFailure) return await review.FailAsync(action, listed.Error, ct);
        if (await ActionSaveInvoker.PermissionAsync(caller, action.Definition, seal.CompanyId, ct) is { } revoked) return await review.FailAsync(action, revoked, ct);
        return results.Success(new ChoicesPage([.. listed.Value.Items.Select(row => new AssistantActionViewOption(row.Id, row.Name))],
            page, listed.Value.HasNext));
    }

    private static ValidationError Invalid(string? field) =>
        new(new Dictionary<string, string[]>(StringComparer.Ordinal) { [field ?? "field"] = [ValidationError.ErrorCode] });

    private sealed record OptionsInput(string? Draft, string? Field, string? Search, int? Page, string? DependsOn);

    private sealed record ChoicesPage(IReadOnlyList<AssistantActionViewOption> Items, int Page, bool HasMore);
}
