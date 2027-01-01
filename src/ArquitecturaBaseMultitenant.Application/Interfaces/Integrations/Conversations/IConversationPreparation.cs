namespace ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Conversations;

/// <summary>Progreso opcional de una única llamada admitida. No transporta el texto ni autoriza a leer.</summary>
internal interface IConversationPreparation
{
    Task<IDisposable?> BeginAsync(Guid tenantId, Guid channelId, Guid chatId, Guid messageId, DateTime dueAtUtc,
        Task pending, CancellationToken ct);
}
