using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Security;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Extensions;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Repositories;

internal abstract class ConversationTopicRepository<TTopic, TReporter>(ApplicationDbContext db, ITenantContext tenant,
    IPrivacyKeyHasher hasher, Func<Guid, string, TReporter> createReporter) : IConversationTopicRepository<TTopic>
    where TTopic : ConversationTopic where TReporter : ConversationTopicReporter
{
    private static readonly SortMap<TTopic> SortFields = new()
    {
        ["topic"] = row => row.Topic,
        ["description"] = row => row.Description,
        ["questions"] = row => row.Questions,
        ["people"] = row => row.People,
        ["lastAtUtc"] = row => row.LastAtUtc,
        ["state"] = row => row.State,
        ["dismissedBy"] = row => row.DismissedBySort,
        ["dismissedAtUtc"] = row => row.DismissedAtUtc,
    };

    public Task<PagedResult<TTopic>> ListAsync(ConversationTopicListRequest request, CancellationToken ct) =>
        Filter(BaseQuery(request.Search), request.Filter)
            .ApplySort(SortDescriptor.Parse(request.Sort), SortFields, new SortDescriptor("lastAtUtc", true), topic => topic.Id)
            .ToPagedResultAsync(request, ct);

    public async Task<UnansweredTopicFilterCountsResponse> CountAsync(string? search, CancellationToken ct)
    {
        var counts = await BaseQuery(search).GroupBy(topic => topic.State).Select(group => new
        {
            State = group.Key,
            Topics = group.Count(),
            Questions = group.Sum(topic => (long)topic.Questions),
        }).ToListAsync(ct);
        var unreviewed = Count(ConversationTopicState.Unreviewed);
        var open = Count(ConversationTopicState.Open);
        return new UnansweredTopicFilterCountsResponse(new(unreviewed.Topics + open.Topics,
            Cap((long)unreviewed.Questions + open.Questions)), unreviewed, open, Count(ConversationTopicState.Dismissed));

        UnansweredTopicCountResponse Count(ConversationTopicState state) => counts.SingleOrDefault(item => item.State == state) is { } count
            ? new(count.Topics, Cap(count.Questions)) : new(0, 0);
    }

    public async Task<TTopic?> FindAsync(Guid id, CancellationToken ct)
    {
        db.RequireTransaction();
        var key = await db.Set<TTopic>().AsNoTracking().Where(topic => topic.TenantId == tenant.RequiredTenantId && topic.Id == id)
            .Select(topic => topic.TopicKey).SingleOrDefaultAsync(ct);
        return key is null ? null : await LockForQuestionAsync(key, ct);
    }

    public Task LockReviewerAsync(Guid reviewerId, CancellationToken ct) => db.AcquireAdvisoryLocksAsync([
        AdvisoryLockKeys.For(tenant.RequiredTenantId, "conversation-topic-reviewer", reviewerId),
    ], ct);

    public async Task ClearReviewerAsync(Guid reviewerId, CancellationToken ct)
    {
        db.RequireTransaction();
        await LockReviewerAsync(reviewerId, ct);
        await db.Set<TTopic>().Where(topic => topic.TenantId == tenant.RequiredTenantId &&
            (topic.ReviewedByUserId == reviewerId || topic.DismissedByUserId == reviewerId
                || topic.CreatedBy == reviewerId || topic.ModifiedBy == reviewerId))
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(topic => topic.ReviewedByUserId, topic => topic.ReviewedByUserId == reviewerId ? null : topic.ReviewedByUserId)
                .SetProperty(topic => topic.DismissedByUserId, topic => topic.DismissedByUserId == reviewerId ? null : topic.DismissedByUserId)
                .SetProperty(topic => topic.DismissedBySort, topic => topic.DismissedByUserId == reviewerId ? null : topic.DismissedBySort)
                .SetProperty(topic => topic.CreatedBy, topic => topic.CreatedBy == reviewerId ? null : topic.CreatedBy)
                .SetProperty(topic => topic.ModifiedBy, topic => topic.ModifiedBy == reviewerId ? null : topic.ModifiedBy), ct);
    }

    public async Task<TTopic?> LockForQuestionAsync(string key, CancellationToken ct)
    {
        db.RequireTransaction();
        var tenantId = tenant.RequiredTenantId;
        await db.AcquireAdvisoryLocksAsync([AdvisoryLockKeys.For(tenantId, typeof(TTopic).Name, key)], ct);
        return await db.Set<TTopic>().SingleOrDefaultAsync(topic => topic.TenantId == tenantId && topic.TopicKey == key, ct);
    }

    public async Task<bool> TryAddReporterAsync(Guid topicId, Guid sender, CancellationToken ct)
    {
        db.RequireTransaction();
        var tenantId = tenant.RequiredTenantId;
        var digest = hasher.ForConversationTopicReporter(tenantId, topicId, sender);
        if (await db.Set<TReporter>().AnyAsync(reporter => reporter.TenantId == tenantId && reporter.TopicId == topicId &&
            reporter.Digest == digest, ct)) return false;

        db.Add(createReporter(topicId, digest));
        return true;
    }

    public async Task<IReadOnlyList<string>> ListReviewedAsync(int limit, CancellationToken ct) =>
        await BaseQuery(null).Where(topic => topic.State == ConversationTopicState.Open)
            .OrderBy(topic => topic.Topic).ThenBy(topic => topic.Id).Select(topic => topic.Topic).Take(limit).ToListAsync(ct);

    public void Add(TTopic topic)
    {
        db.RequireTransaction();
        db.Add(topic);
    }

    private IQueryable<TTopic> BaseQuery(string? search) => db.Set<TTopic>().AsNoTracking()
        .Where(topic => topic.TenantId == tenant.RequiredTenantId).ApplySearch(search, topic => topic.Topic);

    private static IQueryable<TTopic> Filter(IQueryable<TTopic> query, ConversationTopicFilter status) => status switch
    {
        ConversationTopicFilter.Pending => query.Where(topic => topic.State != ConversationTopicState.Dismissed),
        ConversationTopicFilter.Unreviewed => query.Where(topic => topic.State == ConversationTopicState.Unreviewed),
        ConversationTopicFilter.Open => query.Where(topic => topic.State == ConversationTopicState.Open),
        ConversationTopicFilter.Dismissed => query.Where(topic => topic.State == ConversationTopicState.Dismissed),
        _ => throw new ArgumentOutOfRangeException(nameof(status)),
    };

    private static int Cap(long count) => (int)Math.Min(count, int.MaxValue);
}
