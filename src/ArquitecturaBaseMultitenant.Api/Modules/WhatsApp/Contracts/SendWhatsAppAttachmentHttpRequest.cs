namespace ArquitecturaBaseMultitenant.Api.Modules.WhatsApp.Contracts;

public sealed record SendWhatsAppAttachmentHttpRequest(IFormFile? File, string? Text)
{
    public override string ToString() => nameof(SendWhatsAppAttachmentHttpRequest);
}
