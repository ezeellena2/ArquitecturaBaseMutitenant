namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;

public enum WhatsAppChatFileKind
{
    Image,
    Audio,
    Video,
    Document,
}

public enum WhatsAppChatFileState
{
    Pending,
    Stored,
    Failed,
    Skipped,
}

/// <summary>Metadatos de un único archivo del chat. En espera o sin descarga todavía no tiene nombre o tamaño verificado.</summary>
public sealed record WhatsAppChatFileResponse(Guid Id, string? Name, WhatsAppChatFileKind Kind, string? MediaType, long? Size,
    WhatsAppChatFileState State, bool HasThumbnail)
{
    public override string ToString() => nameof(WhatsAppChatFileResponse);
}

/// <summary>Identidad del mensaje aceptado para envío.</summary>
public sealed record WhatsAppChatAttachmentAcceptedResponse(Guid MessageId);
