namespace ArquitecturaBaseMultitenant.Api.Modules.Assistant.Contracts;

public sealed record AssistantAudioUploadHttpRequest(Guid? RequestId, IFormFile? File)
{
    public override string ToString() => nameof(AssistantAudioUploadHttpRequest);
}
