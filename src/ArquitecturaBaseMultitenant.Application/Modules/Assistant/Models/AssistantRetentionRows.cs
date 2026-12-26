using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;

/// <summary>Una conversación que venció, con su dueño y su acceso para tomar su lock y releerla antes de borrarla.</summary>
public sealed record AssistantConversationRetentionRow(Guid Id, Guid OwnerUserId, Access Access);

/// <summary>Un archivo que se soltó y todavía está en el almacén.</summary>
public sealed record AssistantFileCleanupRow(Guid Id, string StorageKey);

/// <summary>Un adjunto que quedó sin mensaje, con el dueño y el acceso de su conversación para tomar su lock.</summary>
public sealed record AssistantUnboundAttachmentRetentionRow(Guid Id, Guid ConversationId, Guid OwnerUserId, Access Access);
