using ArquitecturaBaseMultitenant.Application.Common.Exceptions;
using ArquitecturaBaseMultitenant.Application.Common;
using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Security;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Configuration;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;

internal sealed class AssistantAudioTranscriptionService(IAssistantAudioRepository audio, IAssistantAudioAttemptService attempt,
    AssistantAudioInputResolver input, IAssistantSpeechClient client, IExclusiveSlots slots, ITenantContext tenant,
    IOptions<AssistantOptions> options, TimeProvider clock, ILogger<AssistantAudioTranscriptionService> logger, IAssistantOperationsReader? operations = null)
    : IAssistantAudioTranscriptionService
{
    public Task<Result> ConsumeAsync(TranscribeAssistantAudio message, CancellationToken ct) =>
        OperationLog.RunAsync(logger, clock, "AssistantAudioTranscribe", () => ConsumeCoreAsync(message, ct));

    public Task GiveUpAsync(TranscribeAssistantAudio message, CancellationToken ct) =>
        OperationLog.RunAsync(logger, clock, "AssistantAudioGiveUp", async () =>
        {
            if (!Owns(message) || await audio.FindAsync(message.RequestId, false, ct) is not { State: AssistantAudioState.Pending } row)
                return Result.Success();
            await using var slot = await slots.TakeForDeliveryAsync("assistant-audio-speech", row.Id, ct);
            using var lease = slot.LinkUntilLeaseLost(ct);
            if ((await attempt.FinishAsync(row, new(null, null, null), lease.Token)).IsFailure)
                throw Invariant.Broken("An admitted audio could not be closed.");
            return Result.Success();
        });

    private async Task<Result> ConsumeCoreAsync(TranscribeAssistantAudio message, CancellationToken ct)
    {
        if (!Owns(message) || await audio.FindAsync(message.RequestId, false, ct) is not { State: AssistantAudioState.Pending } row)
            return Result.Success();

        await using var slot = await slots.TakeForDeliveryAsync("assistant-audio-speech", row.Id, ct);
        using var lease = slot.LinkUntilLeaseLost(ct);
        if (await input.OpenAsync(row, lease.Token) is not { } original)
            return await attempt.FinishAsync(row, new(null, null, null), lease.Token);
        await using var bytes = original.Content;

        var begin = await attempt.BeginAsync(row, lease.Token);
        if (begin.IsFailure) return begin.Error;
        if (begin.Value is null) return Result.Success();

        AssistantChannelProviderResponse response;
        try
        {
            var remaining = row.DeadlineAtUtc - clock.GetUtcNow().UtcDateTime;
            var timeout = operations is null ? options.Value.TurnTimeout
                : TimeSpan.FromSeconds((await operations.ReadAsync(ct)).TurnTimeoutSeconds);
            if (remaining > timeout) remaining = timeout;
            using var deadline = new CancellationTokenSource(remaining > TimeSpan.Zero ? remaining : TimeSpan.Zero, clock);
            using var call = CancellationTokenSource.CreateLinkedTokenSource(lease.Token, deadline.Token);
            call.Token.ThrowIfCancellationRequested();
            response = await client.TranscribeAsync(bytes, original.MediaType, call.Token);
        }
        catch (OperationCanceledException)
        {
            response = new(null, null, AssistantErrors.ProviderUncertainCode);
        }
        using var finish = new CancellationTokenSource(options.Value.FinalizationTimeout, clock);
        using var closure = slot.LinkUntilLeaseLost(finish.Token);
        return await attempt.FinishAsync(row, response, closure.Token);
    }

    private bool Owns(TranscribeAssistantAudio message) => message.TenantId is { } id && tenant.TenantId == id;
}
