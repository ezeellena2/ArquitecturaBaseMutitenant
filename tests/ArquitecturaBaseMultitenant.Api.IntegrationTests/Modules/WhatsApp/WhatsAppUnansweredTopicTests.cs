using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Common;
using ArquitecturaBaseMultitenant.Application.Models.Notifications;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Domain.Auditing;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Features;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.WhatsApp;

[Collection(ApiTestGroup.Name)]
public sealed class WhatsAppUnansweredTopicTests(ApiFactory factory)
{
    private const string Root = "/api/organization/whatsapp/unanswered-topics";
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task An_unanswered_topic_is_private_and_returns_to_review_after_a_new_question()
    {
        using var client = factory.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        using (var anonymous = await client.GetAsync(Root, Ct)) Assert.Equal(HttpStatusCode.Unauthorized, anonymous.StatusCode);
        var owner = await AccountJourney.RegisterAsync(factory, client, Ct);
        var tenantId = await OrganizationJourney.StageAsync(factory, owner, "Temas pendientes", Ct);
        await AccountJourney.AuthorizeAsync(client, "business", Ct, tenantId);
        using (var inactive = await client.GetAsync(Root, Ct)) Assert.Equal(HttpStatusCode.NotFound, inactive.StatusCode);
        await EnableAsync(tenantId);

        await using var scope = factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        using var tenant = services.GetRequiredService<ITenantScope>().Enter(tenantId);
        var topics = services.GetRequiredService<IConversationTopicRepository<WhatsAppUnansweredTopic>>();
        var time = services.GetRequiredService<TimeProvider>();
        var askedAtUtc = time.GetUtcNow().UtcDateTime.AddMinutes(-1);
        var reporter = Guid.NewGuid();
        await WriteQuestionAsync(factory.Services, tenantId, reporter, askedAtUtc);
        await WriteQuestionAsync(factory.Services, tenantId, reporter, askedAtUtc.AddSeconds(1));

        var counts = await client.GetFromJsonAsync<UnansweredTopicFilterCountsResponse>(Root + "/filter-counts?search=tramites", Ct);
        Assert.Equal(new UnansweredTopicCountResponse(1, 2), counts!.Unreviewed);
        var opened = await ReadOneAsync(client, "pending");
        Assert.Equal(1, opened.People);
        Assert.Equal(UnansweredTopicState.Unreviewed, opened.State);
        Assert.Empty(await topics.ListReviewedAsync(10, Ct));
        var notices = await client.GetFromJsonAsync<NotificationListResponse>("/api/notifications", Ct);
        Assert.Equal("1", Assert.Single(notices!.Items, item => item.Kind == "assistantUnanswered").Params["count"]);

        var row = Root + $"/{opened.Id:D}";
        using var reviewed = await client.PostAsJsonAsync(row + "/review", new { version = opened.Version }, Ct);
        Assert.Equal(HttpStatusCode.OK, reviewed.StatusCode);
        Assert.Equal(["Trámites laborales"], await topics.ListReviewedAsync(10, Ct));
        var version = (await reviewed.Content.ReadFromJsonAsync<VersionResponse>(Ct))!.Version;
        using var stale = await client.PostAsJsonAsync(row + "/dismiss", new { version = opened.Version }, Ct);
        Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);
        using var dismissed = await client.PostAsJsonAsync(row + "/dismiss", new { version }, Ct);
        Assert.Equal(HttpStatusCode.OK, dismissed.StatusCode);
        Assert.Empty(await topics.ListReviewedAsync(10, Ct));

        await WriteQuestionAsync(factory.Services, tenantId, Guid.NewGuid(), time.GetUtcNow().UtcDateTime.AddSeconds(1));
        var reopened = await ReadOneAsync(client, "unreviewed");
        Assert.Equal(opened.Id, reopened.Id);
        Assert.Equal(3, reopened.Questions);
        Assert.Equal(2, reopened.People);
        Assert.Null(reopened.ReviewedBy);
        Assert.Null(reopened.DismissedBy);
        await using var unrelated = await RuntimeRoleConnection.OpenAsync(factory.RuntimeConnectionString, Guid.NewGuid(), Ct);
        await using var query = new NpgsqlCommand("""
            SELECT (SELECT count(*) FROM tenant."WhatsAppUnansweredTopics") +
                   (SELECT count(*) FROM tenant."WhatsAppUnansweredTopicReporters");
            """, unrelated);
        Assert.Equal(0L, await query.ExecuteScalarAsync(Ct));
    }

    private static async Task<UnansweredTopicResponse> ReadOneAsync(HttpClient client, string status) =>
        Assert.Single((await client.GetFromJsonAsync<PagedResult<UnansweredTopicResponse>>(
            Root + "?status=" + status + "&sort=-lastAtUtc", Json, Ct))!.Items);

    private static async Task WriteQuestionAsync(IServiceProvider root, Guid tenantId, Guid reporter, DateTime askedAtUtc)
    {
        await using var scope = root.CreateAsyncScope();
        var services = scope.ServiceProvider;
        using var tenant = services.GetRequiredService<ITenantScope>().Enter(tenantId);
        var topics = services.GetRequiredService<IConversationTopicRepository<WhatsAppUnansweredTopic>>();
        var saved = await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
        {
            const string name = "Trámites laborales";
            if (await topics.LockForQuestionAsync(ConversationTopic.KeyFor(name), ct) is not { } topic)
            {
                topic = new WhatsAppUnansweredTopic(name, "Piden información sobre trámites.", askedAtUtc);
                topics.Add(topic);
            }
            topic.RecordQuestion(await topics.TryAddReporterAsync(topic.Id, reporter, ct), askedAtUtc);
            return Result.Success();
        }, CommitPolicy.OnSuccess, Ct);
        Assert.True(saved.IsSuccess);
    }

    private async Task EnableAsync(Guid tenantId)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var result = await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
        {
            var features = services.GetRequiredService<ITenantFeatureRepository>();
            foreach (var key in new[] { WhatsAppFeature.Key, "assistant" })
                features.Add(TenantFeature.Create(tenantId, key, true, TenantFeatureSource.Manual, null).Value);
            services.GetRequiredService<ISecurityEventRepository>().Add(SecurityEvent.ForTenantFeatures(AuditActorKind.System,
                Guid.Empty, tenantId, "Prueba de temas", services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime));
            return Task.FromResult(Result.Success());
        }, CommitPolicy.OnSuccess, Ct);
        Assert.True(result.IsSuccess);
    }
}
