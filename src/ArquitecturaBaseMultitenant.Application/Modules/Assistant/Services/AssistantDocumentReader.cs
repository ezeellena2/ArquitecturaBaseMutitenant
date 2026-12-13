using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Configuration;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Users;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;

internal sealed class AssistantDocumentReader(AssistantChannelContextResolver context, AssistantChannelModelPolicy models,
    IAssistantChannelProvider provider, IAssistantChannelWorkLedgerService ledger, IAssistantSettingsService settings,
    ITenantContext tenant, IOptions<AssistantOptions> options, TimeProvider clock, ILogger<AssistantDocumentReader> logger)
    : IStructuredDocumentReader
{
    public Task<Result<StructuredDocumentClassification>> ClassifyAsync(StructuredDocumentInput input, CancellationToken ct) =>
        OperationLog.RunAsync<StructuredDocumentClassification>(logger, clock, "ClassifyAssistantDocument",
            () => ExecuteAsync(input, AssistantDocumentReadKind.Classify, (value, token) => AssistantDocumentPromptBuilder.BuildAsync(value, true, token),
                AssistantDocumentResultPolicy.Classification, ct));

    public Task<Result<StructuredDocumentExtraction>> ExtractAsync(StructuredDocumentInput input, CancellationToken ct) =>
        OperationLog.RunAsync<StructuredDocumentExtraction>(logger, clock, "ExtractAssistantDocument",
            () => ExecuteAsync(input, AssistantDocumentReadKind.Extract, (value, token) => AssistantDocumentPromptBuilder.BuildAsync(value, false, token),
                AssistantDocumentResultPolicy.Extraction, ct));

    public Task<Result<StructuredDocumentSheetMap>> MapSheetAsync(StructuredDocumentInput input, CancellationToken ct) =>
        OperationLog.RunAsync<StructuredDocumentSheetMap>(logger, clock, "MapAssistantDocumentSheet",
            () => ExecuteAsync(input, AssistantDocumentReadKind.MapSheet, AssistantDocumentPromptBuilder.BuildSheetAsync,
                AssistantDocumentResultPolicy.SheetMapping, ct));

    private async Task<Result<T>> ExecuteAsync<T>(StructuredDocumentInput input, AssistantDocumentReadKind kind,
        Func<StructuredDocumentInput, CancellationToken, Task<IReadOnlyList<ChatMessage>?>> buildPrompt,
        Func<string?, StructuredDocumentInput, T?> parse, CancellationToken ct) where T : class
    {
        if (input.OperationId == Guid.Empty || input.ChannelId == Guid.Empty || input.DocumentId == Guid.Empty
            || tenant.TenantId is not { } organization) return ConversationAgentErrors.Unavailable;

        var identity = new AssistantChannelWorkIdentity(input.OperationId, input.ChannelId, input.DocumentId);
        var binding = new AssistantFinancialBinding(null, Access.Business, organization, input.ChannelId, input.DocumentId);
        var prior = await ledger.ReplayDocumentAsync(identity, binding, ct);
        if (prior.IsFailure) return prior.Error;
        if (prior.Value is { } stored) return Restore<T>(kind, input, stored);
        if (await context.ReadAsync(ct) is not { } place) return ConversationAgentErrors.Unavailable;

        var selected = await models.ResolveDocumentAsync(ct);
        if (selected.IsFailure) return selected.Error;
        var model = selected.Value;
        var messages = await buildPrompt(input, ct);
        if (messages is null || !provider.Fits(model.Binding, messages)) return AssistantErrors.ProviderContextTooLarge;

        var client = await provider.OpenAsync(model.Binding, ct);
        if (client.IsFailure)
        {
            await settings.RecordProviderOutcomeAsync(model.Binding.Mode, client.Error.Code, model.Version, ct);
            return ConversationAgentErrors.ProviderFailed;
        }
        using var opened = client.Value;

        var admitted = await ledger.AdmitAsync(identity, binding, model, place, ct);
        if (admitted.IsSuccess && admitted.Value.Id != identity.TurnId)
            admitted = await ledger.AdmitAsync(identity, binding, model, place, ct);
        if (admitted.IsFailure) return admitted.Error;
        var work = admitted.Value;
        if (work.Id == identity.TurnId && work.IsTerminal)
        {
            var completed = await ledger.ReplayDocumentAsync(identity, binding, ct);
            if (completed.IsFailure) return completed.Error;
            return completed.Value is { } recorded ? Restore<T>(kind, input, recorded) : ConversationAgentErrors.Uncertain;
        }
        if (work.Id != identity.TurnId || work.ModelId != model.Binding.ModelId || work.ProviderModelId != model.Binding.ProviderModelId
            || work.Effort != model.Binding.Effort.ToString() || (work.Funding == AssistantKeyFunding.OwnKey) != (model.Binding.Mode == AssistantMode.OwnKey))
            return ConversationAgentErrors.Uncertain;
        if (work.CallStarted) return ConversationAgentErrors.Retryable;

        var started = await ledger.BeginAsync(identity, binding, ct);
        if (started.IsFailure) return ConversationAgentErrors.Retryable;
        var remaining = work.DeadlineAtUtc - clock.GetUtcNow().UtcDateTime;
        using var deadline = new CancellationTokenSource(remaining > TimeSpan.Zero ? remaining : TimeSpan.Zero, clock);
        using var call = CancellationTokenSource.CreateLinkedTokenSource(ct, deadline.Token);
        AssistantChannelProviderResponse response;
        try
        {
            response = input.BeforeProviderAttempt is null || await input.BeforeProviderAttempt(call.Token)
                ? await provider.InvokeAsync(opened, messages, call.Token)
                : new(null, new(0, 0, 0, 0, 0, 0, 0, true), ConversationAgentErrors.UnavailableCode);
        }
        catch (OperationCanceledException) when (call.IsCancellationRequested)
        {
            response = new(null, null, AssistantErrors.ProviderUncertainCode);
        }

        using var finish = new CancellationTokenSource(options.Value.FinalizationTimeout, clock);
        var read = response.FailureCode is null ? parse(response.Text, input) : null;
        var validated = read is not null ? AssistantDocumentReplayPolicy.Write(kind, input, read) : null;
        var finalized = await ledger.FinishDocumentAsync(identity, binding, response with { Text = null }, validated, finish.Token);
        if (finalized.IsFailure) return ConversationAgentErrors.Uncertain;
        if (response.FailureCode != ConversationAgentErrors.UnavailableCode)
            await settings.RecordProviderOutcomeAsync(model.Binding.Mode, response.FailureCode, model.Version, finish.Token);
        if (read is not null) return read;
        return response.FailureCode == AssistantErrors.ProviderUncertainCode ? ConversationAgentErrors.Uncertain : ConversationAgentErrors.ProviderFailed;
    }

    private static Result<T> Restore<T>(AssistantDocumentReadKind kind, StructuredDocumentInput input, string payload) where T : class =>
        AssistantDocumentReplayPolicy.Read<T>(kind, input, payload) is { } restored ? restored : ConversationAgentErrors.Uncertain;
}
