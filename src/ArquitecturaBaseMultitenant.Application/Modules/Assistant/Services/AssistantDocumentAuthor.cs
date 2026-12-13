using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Users;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;

internal sealed class AssistantDocumentAuthor(IAssistantConfigurationPolicy configuration, IAssistantSettingsReader settings,
    AssistantTurnPreparationBuilder preparation, AssistantOperatorChannelRequester requester, TimeProvider clock,
    ILogger<AssistantDocumentAuthor> logger) : IStructuredDocumentAuthor
{
    public Task<Result<StructuredDocumentAuthoringResult>> ProposeAsync(StructuredDocumentAuthoringInput input, CancellationToken ct) =>
        OperationLog.RunAsync<StructuredDocumentAuthoringResult>(logger, clock, "ProposeFormFromDocument", () => ExecuteAsync(input, ct));

    private async Task<Result<StructuredDocumentAuthoringResult>> ExecuteAsync(StructuredDocumentAuthoringInput input, CancellationToken ct)
    {
        var session = await preparation.BuildAsync(null, ct);
        if (session.IsFailure) return session.Error;
        var actor = session.Value.Actor;
        if (actor.Access != Access.Business || actor.TenantId is null || !await input.IsCurrent(ct)) return AssistantErrors.TurnNotFound;
        var configured = await configuration.ResolveAuthoringAsync(ct);
        if (configured.IsFailure) return configured.Error;
        var config = configured.Value;
        if (config.MonthlyBudget is not { } budget) return AssistantErrors.SettingsNotConfigured;
        var version = config.Mode == AssistantMode.OwnKey ? (await settings.FindOrganizationAsync(ct))?.Version
            : (await settings.FindPlatformAsync(ct)).Version;
        if (version is null) return AssistantErrors.SettingsNotConfigured;
        var model = new AssistantChannelModel(new(config.Mode, config.Model.Id, config.Model.ProviderModelId, config.Effort),
            AssistantPriceSnapshotBuilder.Build(config.Model, config.Reference), budget, version.Value, config.DailyMessageLimit, OffersAuthoring: true);
        var prompt = await AssistantDocumentAuthoringPrompt.BuildAsync(input, ct);
        if (prompt is null) return AssistantErrors.ProviderContextTooLarge;
        var place = new AssistantRequestPlace(actor.Culture, session.Value.OrganizationTimeZoneId);
        return await requester.ExecuteAsync(Guid.NewGuid(), actor, model, place, prompt, Parse, ct, input.IsCurrent);
    }

    private static StructuredDocumentAuthoringResult? Parse(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        try
        {
            var result = JsonSerializer.Deserialize<StructuredDocumentAuthoringResult>(text, AssistantDocumentAuthoringPrompt.Json);
            return result is { Form.ValueKind: JsonValueKind.Object } ? result : null;
        }
        catch (JsonException) { return null; }
    }
}
