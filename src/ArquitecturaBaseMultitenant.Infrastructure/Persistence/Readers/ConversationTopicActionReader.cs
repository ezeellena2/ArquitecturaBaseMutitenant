using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.AssistantActions;
using ArquitecturaBaseMultitenant.Domain.Common;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Readers;

internal sealed class ConversationTopicActionReader<TTopic>(ApplicationDbContext db, ITenantContext tenant, IFeatureService features)
    : IConversationTopicActionReader<TTopic> where TTopic : ConversationTopic
{
    public Task<AssistantActionTargetView?> FindPendingAsync(Guid id, CancellationToken ct) =>
        TargetAsync(Pending().Where(topic => topic.Id == id), ct);

    public Task<AssistantActionTargetView?> FindPendingAsync(string key, CancellationToken ct) =>
        TargetAsync(Pending().Where(topic => topic.TopicKey == key), ct);

    private IQueryable<TTopic> Pending() => db.Set<TTopic>().AsNoTracking().Where(topic =>
        topic.TenantId == tenant.RequiredTenantId && topic.State != ConversationTopicState.Dismissed);

    private async Task<AssistantActionTargetView?> TargetAsync(IQueryable<TTopic> query, CancellationToken ct) =>
        await features.IsEnabledAsync("assistant", ct)
            ? await query.Select(topic => new AssistantActionTargetView(topic.Id, topic.Topic, topic.Version, null)).SingleOrDefaultAsync(ct)
            : null;
}
