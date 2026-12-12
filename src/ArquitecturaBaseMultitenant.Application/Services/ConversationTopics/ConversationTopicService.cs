using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Common.Validation;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Identity;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Common;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.Users;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Services.ConversationTopics;

internal abstract class ConversationTopicService<TTopic>(IConversationTopicStore<TTopic> topics, IUserDisplayNameReader names,
    IUserStatusReader users, ICurrentUser current, IRequestValidator validator, IUnitOfWork unitOfWork, TimeProvider clock,
    ILogger logger, Error notFound, IPermissionService permissions, ITenantContext tenant, string dismissPermission)
    : IConversationTopicService where TTopic : ConversationTopic
{
    public Task<Result<PagedResult<UnansweredTopicResponse>>> ListAsync(ConversationTopicListRequest request, CancellationToken ct) =>
        OperationLog.RunAsync<PagedResult<UnansweredTopicResponse>>(logger, clock, "ConversationTopicList", async () =>
        {
            if (await validator.ValidateAsync(request, ct) is { } invalid) return invalid;
            var page = await topics.ListAsync(request, ct);
            var reviewers = page.Items.SelectMany(topic => new[] { topic.ReviewedByUserId, topic.DismissedByUserId })
                .OfType<Guid>().Distinct().ToArray();
            var displayNames = await names.FindAsync(reviewers, ct);
            return page.Map(topic => new UnansweredTopicResponse(topic.Id, topic.Topic, topic.Description, topic.Questions, topic.People,
                topic.LastAtUtc, (UnansweredTopicState)topic.State, DisplayName(topic.ReviewedByUserId), topic.ReviewedAtUtc,
                DisplayName(topic.DismissedByUserId), topic.DismissedAtUtc, topic.Version));

            string? DisplayName(Guid? userId) => userId is { } id ? displayNames.GetValueOrDefault(id) : null;
        });

    public Task<Result<UnansweredTopicFilterCountsResponse>> CountAsync(string? search, CancellationToken ct) =>
        OperationLog.RunAsync<UnansweredTopicFilterCountsResponse>(logger, clock, "ConversationTopicCount", async () =>
        {
            if (await validator.ValidateAsync(new ConversationTopicListRequest { Search = search }, ct) is { } invalid) return invalid;
            return await topics.CountAsync(search, ct);
        });

    public Task<Result<VersionResponse>> ReviewAsync(Guid id, uint version, CancellationToken ct) =>
        OperationLog.RunAsync<VersionResponse>(logger, clock, "ConversationTopicReview", () => ChangeAsync(id, version,
            (topic, reviewer, nowUtc, _) => Task.FromResult(reviewer is { } operatorId ? topic.Review(operatorId, nowUtc)
                : Result.Failure(AccessErrors.Wrong)), allowCredential: false, ct));

    public Task<Result<VersionResponse>> DismissAsync(Guid id, uint version, CancellationToken ct) =>
        OperationLog.RunAsync<VersionResponse>(logger, clock, "ConversationTopicDismiss", () => ChangeAsync(id, version,
            async (topic, reviewer, nowUtc, inner) => topic.Dismiss(reviewer, nowUtc,
                reviewer is { } operatorId ? (await names.FindAsync([operatorId], inner)).GetValueOrDefault(operatorId) : null),
            allowCredential: true, ct));

    private async Task<Result<VersionResponse>> ChangeAsync(Guid id, uint version,
        Func<TTopic, Guid?, DateTime, CancellationToken, Task<Result>> change, bool allowCredential, CancellationToken ct)
    {
        var reviewer = current.UserId;
        var saved = await unitOfWork.ExecuteInTransactionAsync<Result<TTopic>>(async inner =>
        {
            if (!await CanChangeAsync(reviewer, allowCredential, inner)) return AccessErrors.Wrong;
            if (await topics.GetForUpdateAsync(id, inner) is not { } topic) return notFound;
            if (topic.Version != version) return RequestErrors.ConcurrencyConflict;
            var updated = await change(topic, reviewer, clock.GetUtcNow().UtcDateTime, inner);
            return updated.IsSuccess ? topic : updated.Error;
        }, CommitPolicy.OnSuccess, ct);
        return VersionResponse.Of(saved);
    }

    private async Task<bool> CanChangeAsync(Guid? reviewer, bool allowCredential, CancellationToken ct)
    {
        if (reviewer is { } userId)
        {
            await topics.LockReviewerAsync(userId, ct);
            return await users.GetStatusAsync(userId, ct) == UserStatus.Active;
        }

        if (!allowCredential || current.Access != Access.Business || current.IntegrationCredentialId is not { } credential
            || tenant.TenantKind != TenantKind.Business || tenant.TenantId is not { } organization) return false;

        var granted = await permissions.GetIntegrationPermissionsAsync(credential, ct);
        return granted.TenantId == organization && granted.Assigned.Contains(dismissPermission, StringComparer.Ordinal);
    }
}
