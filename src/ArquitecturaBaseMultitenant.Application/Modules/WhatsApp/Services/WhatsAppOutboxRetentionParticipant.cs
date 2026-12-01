using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

/// <summary>
/// Conecta la purga física del outbox (30 días) con la consolidación previa en chats y difusiones de WhatsApp sin acoplar el núcleo al módulo.
/// </summary>
internal sealed class WhatsAppOutboxRetentionParticipant(WhatsAppOutboxRetentionWriter writer) : IOutboxRetentionParticipant
{
    public Task<IReadOnlyList<OutboxRetentionOrganization>> ResolveOrganizationsAsync(IReadOnlyList<OutboxRetentionItem> batch, CancellationToken ct) =>
        writer.ResolveOrganizationsFromOutboxAsync(batch, ct);

    public Task ConsolidateGlobalAsync(IReadOnlyList<OutboxRetentionItem> batch, CancellationToken ct) =>
        writer.ConsolidateGlobalOutboxAsync(batch, ct);

    public Task ConsolidateOrganizationAsync(Guid organizationId, IReadOnlyList<OutboxRetentionItem> batch, CancellationToken ct) =>
        writer.ConsolidateOrganizationOutboxAsync(batch, ct);
}
