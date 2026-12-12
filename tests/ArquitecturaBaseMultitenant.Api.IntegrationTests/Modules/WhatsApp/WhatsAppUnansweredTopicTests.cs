using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Common;
using ArquitecturaBaseMultitenant.Application.Models.Notifications;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Domain.Auditing;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.Users;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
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
        var topics = services.GetRequiredService<IWhatsAppUnansweredTopicRepository>();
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
        var audit = await AssertTopicAuditAsync(services, opened.Id, AuditActorKind.User, owner.UserId);
        Assert.DoesNotContain("Trámites", audit.Changes, StringComparison.Ordinal);
        Assert.DoesNotContain(reporter.ToString(), audit.Changes, StringComparison.OrdinalIgnoreCase);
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

    [Fact]
    public async Task A_credential_needs_current_organization_permission_to_dismiss_and_is_audited_as_the_actor()
    {
        using var client = factory.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        var owner = await AccountJourney.RegisterAsync(factory, client, Ct);
        var organization = await OrganizationJourney.StageAsync(factory, owner, "Temas por integración", Ct);
        var other = await OrganizationJourney.StageAsync(factory, owner, "Otra organización", Ct);
        await EnableAsync(organization);
        var nowUtc = factory.Services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
        await WriteQuestionAsync(factory.Services, organization, Guid.NewGuid(), nowUtc);
        var actorId = Guid.NewGuid();
        var grant = new TopicCredentialGrant(actorId, organization);
        await using var credentialHost = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.AddScoped<ICurrentUser>(_ => new TopicCredential(actorId));
            services.AddScoped<IIntegrationPermissionReader>(provider =>
                new TopicCredentialPermissions(provider.GetRequiredService<ITenantContext>(), grant));
        }));

        await using var scope = credentialHost.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var scopes = services.GetRequiredService<ITenantScope>();
        var service = services.GetRequiredService<IWhatsAppUnansweredTopicService>();
        using var current = scopes.Enter(organization, TenantKind.Business);
        var db = services.GetRequiredService<ApplicationDbContext>();
        var topic = await db.Set<WhatsAppUnansweredTopic>().AsNoTracking().SingleAsync(Ct);

        var forbidden = await service.DismissAsync(topic.Id, topic.Version, Ct);
        Assert.Equal(AccessErrors.Wrong.Code, forbidden.Error.Code);
        grant.CanDismiss = true;
        await using (var separate = credentialHost.Services.CreateAsyncScope())
        {
            var isolated = separate.ServiceProvider;
            using var unrelated = isolated.GetRequiredService<ITenantScope>().Enter(other, TenantKind.Business);
            var foreignService = isolated.GetRequiredService<IWhatsAppUnansweredTopicService>();
            Assert.Equal(AccessErrors.Wrong.Code, (await foreignService.DismissAsync(topic.Id, topic.Version, Ct)).Error.Code);
        }
        var dismissed = await service.DismissAsync(topic.Id, topic.Version, Ct);
        Assert.True(dismissed.IsSuccess, dismissed.Error.Code);
        var stored = await db.Set<WhatsAppUnansweredTopic>().AsNoTracking().SingleAsync(Ct);
        Assert.Equal(ConversationTopicState.Dismissed, stored.State);
        Assert.Null(stored.DismissedByUserId);
        Assert.Null(stored.DismissedBySort);
        await AssertTopicAuditAsync(services, topic.Id, AuditActorKind.Integration, actorId);
    }

    private static async Task<AuditEntry> AssertTopicAuditAsync(IServiceProvider services, Guid id, AuditActorKind actor, Guid actorId)
    {
        var db = services.GetRequiredService<ApplicationDbContext>();
        var rows = await db.Set<AuditEntry>().AsNoTracking()
            .Where(entry => entry.EntityId == id && entry.EntityType == nameof(WhatsAppUnansweredTopic)
                && entry.ActorKind == actor && entry.ActorId == actorId)
            .OrderByDescending(entry => entry.OccurredAtUtc).ThenByDescending(entry => entry.Id).ToArrayAsync(Ct);
        Assert.NotEmpty(rows);
        using var changes = JsonDocument.Parse(rows[0].Changes);
        Assert.Equal(nameof(ConversationTopic.State), Assert.Single(changes.RootElement.EnumerateObject()).Name);
        return rows[0];
    }

    private sealed class TopicCredential(Guid id) : ICurrentUser
    {
        public Guid? UserId => null;
        public Access? Access => Domain.Users.Access.Business;
        public Guid? IntegrationCredentialId => id;
    }

    private sealed class TopicCredentialGrant(Guid credential, Guid organization)
    {
        public Guid Credential { get; } = credential;
        public Guid Organization { get; } = organization;
        public bool CanDismiss { get; set; }
    }

    private sealed class TopicCredentialPermissions(ITenantContext tenant, TopicCredentialGrant grant) : IIntegrationPermissionReader
    {
        public Task<IntegrationPermissionGrantsRow?> FindActiveGrantsAsync(Guid credentialId, CancellationToken ct) =>
            Task.FromResult<IntegrationPermissionGrantsRow?>(credentialId == grant.Credential && tenant.TenantId == grant.Organization
                ? new(grant.CanDismiss ? [Permissions.WhatsApp.Manage] : [], new Dictionary<Guid, IReadOnlyList<string>>()) : null);
    }

    private static async Task<UnansweredTopicResponse> ReadOneAsync(HttpClient client, string status) =>
        Assert.Single((await client.GetFromJsonAsync<PagedResult<UnansweredTopicResponse>>(
            Root + "?status=" + status + "&sort=-lastAtUtc", Json, Ct))!.Items);

    private static async Task WriteQuestionAsync(IServiceProvider root, Guid tenantId, Guid reporter, DateTime askedAtUtc)
    {
        await using var scope = root.CreateAsyncScope();
        var services = scope.ServiceProvider;
        using var tenant = services.GetRequiredService<ITenantScope>().Enter(tenantId);
        var topics = services.GetRequiredService<IWhatsAppUnansweredTopicRepository>();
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
