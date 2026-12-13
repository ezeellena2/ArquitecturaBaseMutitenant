using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Speech;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Configuration;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Application.Services.Features;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Users;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;

internal sealed partial class AssistantSpeechTranscriber(IAssistantSpeechClient client, AssistantChannelContextResolver context,
    ITenantContext tenant, IAssistantModelReader models, ModuleLimitResolver limits, IAssistantChannelWorkLedgerService ledger,
    IOptions<AssistantSpeechOptions> speech, IOptions<AssistantOptions> options, TimeProvider clock,
    ILogger<AssistantSpeechTranscriber> logger) : ISpeechTranscriber
{
    public Task<Result<string>> TranscribeAsync(Stream audio, string mediaType, CancellationToken ct) =>
        OperationLog.RunAsync<string>(logger, clock, "TranscribeAssistantAudio",
            () => Task.FromResult(Result.Failure<string>(ConversationAgentErrors.Unavailable)));

    public Task<Result<string>> TranscribeAsync(SpeechTranscriptionWork work, Stream audio, string mediaType, CancellationToken ct) =>
        OperationLog.RunAsync<string>(logger, clock, "TranscribeAssistantAudio",
            () => ExecuteAsync(work, audio, mediaType, ct));

    private async Task<Result<string>> ExecuteAsync(SpeechTranscriptionWork work, Stream audio, string mediaType, CancellationToken ct)
    {
        // La fila de trabajo comprueba de nuevo el módulo y la organización, incluso si el canal ya hizo el control.
        if (string.IsNullOrWhiteSpace(speech.Value.ApiKey) || !client.CanTranscribe(mediaType) || await context.ReadAsync(ct) is not { } place)
            return ConversationAgentErrors.Unavailable;
        var price = (await models.ListAllAsync(ct)).SingleOrDefault(model =>
            model.Provider == AssistantProvider.OpenAI && model.IsActive && model.ProviderModelId == speech.Value.Model);
        var budget = (await limits.ResolveAsync(AssistantModuleLimitContributor.MonthlyBudgetKey, tenant.RequiredTenantId, ct)).Amount;
        if (price?.Technical is null || budget is null) return ConversationAgentErrors.Unavailable;

        var turn = new AssistantChannelWorkIdentity(work.OperationId, work.ChannelId, work.MessageId);
        var binding = new AssistantFinancialBinding(null, Access.Business, tenant.RequiredTenantId, work.ChannelId, work.MessageId);
        var model = new AssistantChannelModel(new AssistantChatBinding(AssistantMode.PlatformKey, price.Id, price.ProviderModelId, AssistantEffort.Low),
            AssistantPriceSnapshotBuilder.Build(price, AssistantModelReferenceBuilder.Build(price)), budget, price.Version, DailyLimit: 0);
        var admitted = await ledger.AdmitAsync(turn, binding, model, place, ct);
        if (admitted.IsFailure) return admitted.Error;
        if (admitted.Value.IsTerminal || admitted.Value.ModelId != price.Id)
            return ConversationAgentErrors.Uncertain;
        if (admitted.Value.CallStarted)
            return ConversationAgentErrors.Retryable;

        var started = await ledger.BeginAsync(turn, binding, ct);
        if (started.IsFailure) return ConversationAgentErrors.Retryable;
        AssistantChannelProviderResponse response;
        try
        {
            var remaining = admitted.Value.DeadlineAtUtc - clock.GetUtcNow().UtcDateTime;
            using var deadline = new CancellationTokenSource(remaining > TimeSpan.Zero ? remaining : TimeSpan.Zero, clock);
            using var call = CancellationTokenSource.CreateLinkedTokenSource(ct, deadline.Token);
            response = await client.TranscribeAsync(audio, mediaType, call.Token);
        }
        catch (OperationCanceledException)
        {
            response = new(null, null, AssistantErrors.ProviderUncertainCode);
        }

        using var finish = new CancellationTokenSource(options.Value.FinalizationTimeout, clock);
        var succeeded = response.FailureCode is null && !string.IsNullOrWhiteSpace(response.Text);
        var finalized = await ledger.FinishAsync(turn, binding, response, succeeded, finish.Token);
        if (finalized.IsFailure) return ConversationAgentErrors.Uncertain;
        if (response.FailureCode is { } code) LogProviderFailure(logger, code);
        return succeeded ? Result.Success(response.Text!) : ConversationAgentErrors.ProviderFailed;
    }

    [LoggerMessage(EventId = 7664, Level = LogLevel.Warning, Message = "Speech transcription provider returned {FailureCode}.")]
    private static partial void LogProviderFailure(ILogger logger, string failureCode);
}
