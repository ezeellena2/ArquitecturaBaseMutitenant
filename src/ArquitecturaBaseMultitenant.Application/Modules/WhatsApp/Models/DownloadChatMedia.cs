using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;

/// <summary>Descarga un adjunto dentro del alcance de su chat. El sobre no guarda metadatos del proveedor.</summary>
public sealed record DownloadChatMedia(Guid? TenantId, Guid ChatId, Guid MessageId) : IQueuedMessage;
