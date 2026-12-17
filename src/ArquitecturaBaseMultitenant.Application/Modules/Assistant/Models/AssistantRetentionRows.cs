using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;

public sealed record AssistantConversationRetentionRow(Guid Id, Guid OwnerUserId, Access Access);
public sealed record AssistantFileCleanupRow(Guid Id, string StorageKey, DateTime CreatedAtUtc);

/// <summary>Un adjunto que quedó sin mensaje, con el dueño y el acceso de su conversación para tomar su lock.</summary>
public sealed record AssistantUnboundAttachmentRetentionRow(Guid Id, Guid ConversationId, Guid OwnerUserId, Access Access);
