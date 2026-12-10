namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;

public sealed record SendWhatsAppAttachmentRequest(string? FileName, string? MediaType, long? ByteLength,
    Stream? Content, string? Text)
{
    public override string ToString() => nameof(SendWhatsAppAttachmentRequest);
}
