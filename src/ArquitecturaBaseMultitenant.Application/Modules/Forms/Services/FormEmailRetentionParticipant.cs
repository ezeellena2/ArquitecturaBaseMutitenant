using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Messaging;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

/// <summary>Conserva el estado final de un aviso al cumplirse la retención del outbox.</summary>
internal sealed class FormEmailRetentionParticipant(IFormActionRecipientRepository recipients, ITenantContext tenant) : IOutboxRetentionParticipant
{
    public Task<IReadOnlyList<OutboxRetentionOrganization>> ResolveOrganizationsAsync(IReadOnlyList<OutboxRetentionItem> batch, CancellationToken ct)
    {
        IReadOnlyList<OutboxRetentionOrganization> organizations = [.. batch
            .Where(item => item.Channel == OutboxChannel.Email && item.TenantId.HasValue)
            .GroupBy(item => item.TenantId!.Value)
            .Select(group => new OutboxRetentionOrganization(group.Key, [.. group.Select(item => item.Id)]))];
        return Task.FromResult(organizations);
    }

    public Task ConsolidateGlobalAsync(IReadOnlyList<OutboxRetentionItem> batch, CancellationToken ct) => Task.CompletedTask;

    public async Task ConsolidateOrganizationAsync(Guid organizationId, IReadOnlyList<OutboxRetentionItem> batch, CancellationToken ct)
    {
        if (tenant.TenantId != organizationId) throw new InvalidOperationException("The email history must be consolidated in its organization.");
        var byId = batch.Where(item => item.Channel == OutboxChannel.Email && item.TenantId == organizationId).ToDictionary(item => item.Id);
        if (byId.Count == 0) return;
        foreach (var recipient in await recipients.ListDeliveriesAsync(FormActionRecipientChannel.Email, byId.Keys, ct))
        {
            var item = byId[recipient.OutboxMessageId!.Value];
            var delivery = FormActionEmailDelivery.Read(item.Status, item.LastErrorCode);
            recipient.UpdateDelivery(delivery.State, delivery.FailureCode);
        }
    }
}
