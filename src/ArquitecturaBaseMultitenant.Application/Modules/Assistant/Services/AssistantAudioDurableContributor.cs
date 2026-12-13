using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Idempotency;
using ArquitecturaBaseMultitenant.Application.Models.Idempotency;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;

internal sealed class AssistantAudioDurableContributor(AssistantAudioAccessPolicy policy) : IDurableIdempotencyContributor
{
    internal const string ReferenceKind = AssistantAudio.FileUse;
    public string Kind => ReferenceKind;

    public async Task<Result<IdempotentReplayResponse>> ReplayAsync(Guid targetId, CancellationToken ct)
    {
        var row = await policy.FindOwnedAsync(targetId, ct);
        return row.IsFailure ? row.Error : Response(row.Value);
    }

    internal static IdempotentReplayResponse<AssistantAudioAcceptedResponse> Response(AssistantAudio row) =>
        IdempotentReplayResponse.Json(ReferenceKind, row.RequestId, 202, new AssistantAudioAcceptedResponse(row.State));
}
