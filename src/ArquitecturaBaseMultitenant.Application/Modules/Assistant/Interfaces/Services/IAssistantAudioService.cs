using ArquitecturaBaseMultitenant.Application.Models.Files;
using ArquitecturaBaseMultitenant.Application.Models.Idempotency;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Services;

public interface IAssistantAudioService
{
    Task<Result<IdempotentReplayResponse<AssistantAudioAcceptedResponse>>> UploadAsync(AssistantAudioUploadRequest request, CancellationToken ct);
    Task<Result<AssistantAudioStatusResponse>> GetAsync(Guid requestId, CancellationToken ct);
    Task<Result<StoredFileResponse>> DownloadAsync(Guid requestId, CancellationToken ct);
}
