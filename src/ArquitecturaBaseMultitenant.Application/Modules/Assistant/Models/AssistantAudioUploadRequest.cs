namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;

public sealed record AssistantAudioUploadRequest(Guid? RequestId, Stream? Content, long? ByteLength)
{
    public override string ToString() => nameof(AssistantAudioUploadRequest);
}
