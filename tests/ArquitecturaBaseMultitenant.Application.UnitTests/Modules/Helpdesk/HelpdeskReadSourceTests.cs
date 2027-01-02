using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Identity;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Models.Capabilities;
using ArquitecturaBaseMultitenant.Application.Models.Request;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Configuration;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Validation;
using ArquitecturaBaseMultitenant.Application.UnitTests.TestDoubles;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Users;
using Microsoft.Extensions.Options;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.Helpdesk;

/// <summary>SP-13. Los canales de lectura comparten el alcance de la pantalla y reducen lo que se puede guardar.</summary>
public sealed class HelpdeskReadSourceTests
{
    private const string Own = "my_helpdesk_requests";
    private const string Detail = "my_helpdesk_request";
    private const string All = "org_helpdesk_requests";
    private const string Limits = "org_helpdesk_limits";

    [Theory]
    [InlineData(Own, false, Permissions.Helpdesk.Request)]
    [InlineData(Detail, false, Permissions.Helpdesk.Request)]
    [InlineData(All, true, Permissions.Helpdesk.ReadAll)]
    [InlineData(Limits, true, Permissions.Helpdesk.Request)]
    public void Channels_are_explicit_and_never_accept_an_identity(string key, bool mcp, string permission)
    {
        using var scene = new Scene();
        var read = scene.Source.Capabilities.Single(item => item.Key == key);
        Assert.Equal(Access.Business, read.Access);
        Assert.Equal(HelpdeskFeature.Key, read.Module);
        Assert.Equal(1, read.Version);
        Assert.Equal(permission, Assert.Single(read.Permissions));
        Assert.True(read.Exposure.Allows(CapabilityChannel.Assistant, read.Access));
        // La ficha por identificador queda en la app: por WhatsApp alcanza con las dos listas.
        Assert.Equal(key != Detail, read.Exposure.Allows(CapabilityChannel.WhatsApp, read.Access));
        // Las de la organización exigen el acceso de Empresa en la propia lectura, como las de cualquier otra área.
        if (!mcp) Assert.False(read.Exposure.Allows(CapabilityChannel.WhatsApp, Access.Consumer));
        Assert.Equal(mcp, read.Exposure.Allows(CapabilityChannel.Mcp, read.Access));
        Assert.False(CapabilityArguments.IsValid(JsonSerializer.SerializeToElement(new { tenantId = scene.Actor.TenantId }), read.Parameters));
        Assert.Equal(key == All, CapabilityArguments.IsValid(
            JsonSerializer.SerializeToElement(new { requestedByUserId = scene.Actor.UserId }), read.Parameters));
    }

    [Fact]
    public async Task Private_titles_require_the_original_author_and_period_and_technical_access_never_has_them()
    {
        using var scene = new Scene();
        var own = (await scene.ReadAsync(Own)).Value;
        Assert.Contains("confidencial", Json(own));
        Assert.Empty(own.AssistantProjection!.Subjects);
        Assert.Equal(ErrorType.Forbidden, (await scene.ReadAsync(All)).Error.Type);

        scene.Actor.Granted = [Permissions.Helpdesk.Request, Permissions.Helpdesk.ReadAll];
        Assert.Contains("confidencial", Json((await scene.ReadAsync(All)).Value));
        scene.Scope = scene.Scope with { AuthorPeriodId = Guid.CreateVersion7() };
        Assert.True((await scene.ReadAsync(Own)).IsFailure);
        var old = (await scene.ReadAsync(All)).Value;
        Assert.DoesNotContain("confidencial", Json(old));
        Assert.DoesNotContain("confidencial", Json((await scene.ReadAsync(Detail)).Value));
        scene.Actor.CredentialId = Guid.CreateVersion7();
        Assert.True((await scene.ReadAsync(Own)).IsFailure);
        Assert.True((await scene.ReadAsync(Detail)).IsFailure);
        scene.Actor.Granted = [Permissions.Helpdesk.ReadAll];
        var technical = (await scene.ReadAsync(All)).Value;
        Assert.DoesNotContain("confidencial", Json(technical));
        Assert.Contains("Lucia", Json(technical));
    }

    [Fact]
    public async Task Screen_link_is_authorized_without_loading_the_description_and_is_checked_again_before_delivery()
    {
        using var scene = new Scene();
        scene.Scope = scene.Scope with { AuthorId = Guid.CreateVersion7() };
        Assert.Equal(HelpdeskRequestErrors.NotFound, (await scene.ReadAsync(Detail)).Error);
        scene.Scope = scene.Scope with { Visibility = HelpdeskVisibility.Shared };
        var summary = (await scene.ReadAsync(Detail)).Value;
        Assert.Contains($"/org/soporte/{scene.Id:D}", Json(summary));
        Assert.Contains("confidencial", Json(summary));
        Assert.DoesNotContain("Lucia", Json(summary));
        scene.AfterRead = () => scene.Scope = scene.Scope with { Status = HelpdeskRequestStatus.Resolved };
        Assert.Equal(HelpdeskRequestErrors.NotFound, (await scene.ReadAsync(Detail)).Error);
        scene.Actor.Granted = [Permissions.Helpdesk.ReadAll];
        Assert.True((await scene.ReadAsync(Detail)).IsFailure);
    }

    [Fact]
    public async Task Retention_is_current_and_the_cursor_and_count_are_not_a_complete_history()
    {
        using var scene = new Scene();
        scene.Count = 1001;
        var history = (await scene.ReadAsync(Own)).Value;
        var page = Assert.IsType<HelpdeskReadPage>(history.AssistantProjection!.Data);
        Assert.True(page.HistoryMayBeIncomplete);
        Assert.Equal(120, page.ClosedRetentionDays);
        Assert.Equal(500, page.InactiveRetentionDays);
        Assert.True(page.TotalCapped);
        Assert.Equal(1000, page.TotalCount);
        Assert.True(page.Partial);
        Assert.True(history.AssistantProjection.Recheck!.Matches((await scene.ReadAsync(Own)).Value));
        scene.ClosedDays = 180;
        Assert.False(history.AssistantProjection.Recheck.Matches((await scene.ReadAsync(Own)).Value));
        var recent = (await scene.ReadAsync(Own, new { fromUtc = scene.NowUtc.AddDays(-150) })).Value;
        Assert.False(Assert.IsType<HelpdeskReadPage>(recent.AssistantProjection!.Data).HistoryMayBeIncomplete);
    }

    [Fact]
    public async Task Authors_are_tagged_and_the_check_rejects_changed_or_removed_data()
    {
        using var scene = new Scene();
        scene.Actor.Granted = [Permissions.Helpdesk.ReadAll];
        var author = Guid.CreateVersion7();
        scene.Scope = scene.Scope with { AuthorId = author };
        var page = (await scene.ReadAsync(All, new { requestedByUserId = author, status = "Open", search = "Soporte" })).Value;
        Assert.Equal(author, scene.Query!.RequestedByUserId);
        Assert.Equal("Open", scene.Query.Status);
        Assert.Equal("Soporte", scene.Query.Search);
        Assert.Equal(CapabilityLimits.PageRows, scene.Query.Limit);
        Assert.DoesNotContain("confidencial", Json(page));
        Assert.Contains("Lucia", Json(page));
        Assert.DoesNotContain(author.ToString("D"), Json(page));
        var projection = page.AssistantProjection!;
        Assert.Equal(author, Assert.Single(projection.SubjectUserIds));
        Assert.Equal("Lucia", Assert.Single(projection.SubjectLabels));
        Assert.True(projection.Recheck!.Matches(page));
        scene.Deleted = true;
        var current = (await scene.ReadAsync(All)).Value;
        Assert.DoesNotContain("Lucia", Json(current));
        Assert.Empty(current.AssistantProjection!.Subjects);
        Assert.False(projection.Recheck.Matches(current));
        scene.Scope = scene.Scope with { TenantId = Guid.CreateVersion7() };
        Assert.Equal(HelpdeskRequestErrors.NotFound, (await scene.ReadAsync(All)).Error);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Revocation_denies_the_whole_page_even_when_only_the_total_would_be_visible(bool credential)
    {
        using var scene = new Scene();
        if (credential) scene.Actor.CredentialId = Guid.CreateVersion7();
        scene.Actor.Granted = [Permissions.Helpdesk.ReadAll];
        scene.AfterRead = () => scene.Actor.Granted = [Permissions.Helpdesk.Request];
        Assert.Equal(ErrorType.Forbidden, (await scene.ReadAsync(All)).Error.Type);
        scene.Actor.Granted = [Permissions.Helpdesk.ReadAll];
        scene.AfterRead = () => scene.Actor.Enabled = false;
        Assert.Equal(HelpdeskRequestErrors.NotFound, (await scene.ReadAsync(All)).Error);
    }

    private static string Json(CapabilityData value) =>
        JsonSerializer.Serialize(value, value.GetType(), JsonSerializerOptions.Web) + JsonSerializer.Serialize(value.AssistantProjection!.Data,
            JsonSerializerOptions.Web);

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Own_questions_request_five_matches_per_page_with_or_without_the_unseen_filter(bool onlyUnseen)
    {
        using var scene = new Scene();
        var result = await scene.ReadAsync(Own, new { search = "planilla", onlyUnseen });
        Assert.True(result.IsSuccess);
        Assert.Equal(5, scene.Query!.Limit);
        Assert.Equal(onlyUnseen, scene.Query.OnlyUnseen);
    }

    [Fact]
    public async Task Only_my_requests_accept_the_unseen_filter()
    {
        using var scene = new Scene();
        var filter = new { onlyUnseen = true };
        var result = await scene.ReadAsync(Own, filter);
        Assert.True(result.IsSuccess);
        Assert.True(scene.Query!.OnlyUnseen);
        var all = scene.Source.Capabilities.Single(c => c.Key == All);
        Assert.False(CapabilityArguments.IsValid(JsonSerializer.SerializeToElement(filter), all.Parameters));
    }

    [Theory]
    [InlineData("my_helpdesk_messages", true, false)]
    [InlineData("org_helpdesk_request", false, true)]
    public void Conversation_reads_keep_technical_replies_out_of_personal_channels(string key, bool assistant, bool mcp)
    {
        using var scene = new Scene();
        var read = Assert.Single(scene.Source.Capabilities, c => c.Key == key);
        Assert.Equal(assistant, read.Exposure.Allows(CapabilityChannel.Assistant, read.Access));
        Assert.Equal(mcp, read.Exposure.Allows(CapabilityChannel.Mcp, read.Access));
        Assert.Equal(key == "my_helpdesk_messages", read.Exposure.Allows(CapabilityChannel.WhatsApp, read.Access));
        Assert.Equal(mcp ? Permissions.Helpdesk.ReadAll : Permissions.Helpdesk.Request, Assert.Single(read.Permissions));
        Assert.Equal("id", Assert.Single(read.Parameters).Name);
    }

    [Fact]
    public async Task By_whatsapp_all_requests_come_five_at_a_time_and_a_private_one_never_shows_its_title()
    {
        using var scene = new Scene();
        scene.Actor.Granted = [Permissions.Helpdesk.Request, Permissions.Helpdesk.ReadAll];
        Assert.Contains("confidencial", Json((await scene.ReadAsync(All)).Value));
        Assert.Equal(CapabilityLimits.PageRows, scene.Query!.Limit);

        scene.Channel = CapabilityChannel.WhatsApp;
        var page = Json((await scene.ReadAsync(All)).Value);
        Assert.Equal(5, scene.Query!.Limit);
        Assert.DoesNotContain("confidencial", page);
        Assert.Contains($"/org/soporte/{scene.Id:D}", page);
        // «Míos» conserva el título: es la respuesta privada a quien lo escribió.
        Assert.Contains("confidencial", Json((await scene.ReadAsync(Own)).Value));

        scene.Scope = scene.Scope with { Visibility = HelpdeskVisibility.Shared };
        Assert.Contains("confidencial", Json((await scene.ReadAsync(All)).Value));
        scene.Actor.Granted = [Permissions.Helpdesk.Request];
        Assert.Equal(ErrorType.Forbidden, (await scene.ReadAsync(All)).Error.Type);
    }

    private sealed class Scene : IDisposable
    {
        private readonly ServiceFixture<HelpdeskRequestQueryService> fixture = new(new HelpdeskRequestsQueryValidator());
        public HelpdeskAccessFixture Actor { get; } = new();
        public Guid Id { get; } = Guid.CreateVersion7();
        public HelpdeskRequestScope Scope { get; set; }
        public Action? AfterRead { get; set; }
        public HelpdeskRequestsQuery? Query { get; private set; }
        public bool Deleted { get; set; }
        public CapabilityChannel Channel { get; set; } = CapabilityChannel.Assistant;
        public int Count { get; set; } = 1;
        public int ClosedDays { get; set; } = 120;
        public DateTime NowUtc => fixture.TimeProvider.GetUtcNow().UtcDateTime;
        public HelpdeskReadSource Source { get; }

        public Scene()
        {
            Scope = new(Actor.TenantId, Actor.UserId, Actor.PeriodId, HelpdeskVisibility.Private, HelpdeskRequestStatus.Received);
            var now = fixture.TimeProvider.GetUtcNow().UtcDateTime;
            HelpdeskRequestListItemResponse Row() => new(Id, "SO-1", HelpdeskRequestType.Problem, "confidencial",
                Scope.Status, now, now, Scope.Visibility == HelpdeskVisibility.Private, null);
            var reader = InterfaceStub.Of<IHelpdeskRequestReader>(new()
            {
                [nameof(IHelpdeskRequestReader.FindScopeAsync)] = _ => Task.FromResult<HelpdeskRequestAccessRow?>(new(Scope)),
                [nameof(IHelpdeskRequestReader.FindSummaryAsync)] = _ => Read<HelpdeskRequestListItemResponse?>(Row()),
                [nameof(IHelpdeskRequestReader.ListAsync)] = args =>
                {
                    Query = (HelpdeskRequestsQuery)args[0]!;
                    return Read(new HelpdeskRequestPageRow(new([new(Row(), Scope)], Count > 1 ? "abc" : null, Count > 1), Count));
                },
            });
            var names = InterfaceStub.Of<IUserDisplayNameReader>(new()
            {
                [nameof(IUserDisplayNameReader.FindAsync)] = _ =>
                    Task.FromResult<IReadOnlyDictionary<Guid, string>>(Deleted
                        ? new Dictionary<Guid, string>() : new Dictionary<Guid, string> { [Scope.AuthorId!.Value] = "Lucia" }),
            });
            var settings = InterfaceStub.Of<IHelpdeskSettingsReader>(new()
            {
                [nameof(IHelpdeskSettingsReader.FindAsync)] = _ =>
                    Task.FromResult<HelpdeskSettingsResponse?>(new(4, 2, 1, ClosedDays, 500, 1)),
            });
            var queries = new HelpdeskRequestQueryService(Actor.Guard, reader, names, settings, fixture.Validator,
                fixture.TimeProvider, fixture.Logger, Options.Create(new HelpdeskOptions()));
            Source = new(queries, InterfaceStub.Of<IHelpdeskRequestService>(new()),
                new(Actor.Guard, InterfaceStub.Of<IHelpdeskMessageReader>(new()), InterfaceStub.Of<IHelpdeskReplyReader>(new())),
                InterfaceStub.Of<IExecutionActorContext>(new()
                {
                    ["get_Actor"] = _ => new ExecutionActor(Actor.UserId, Access.Business, Actor.TenantId, "es", "UTC") { Channel = Channel },
                }));
        }

        public Task<Result<CapabilityData>> ReadAsync(string key, object? arguments = null)
        {
            var read = Source.Capabilities.Single(entry => entry.Key == key);
            var json = JsonSerializer.SerializeToElement(arguments ?? (key == Detail ? new { id = Id } : new { }));
            Assert.True(CapabilityArguments.IsValid(json, read.Parameters));
            return Source.ExecuteAsync(read, new(json), TestContext.Current.CancellationToken);
        }

        private Task<T> Read<T>(T result)
        {
            AfterRead?.Invoke();
            return Task.FromResult(result);
        }

        public void Dispose() => fixture.Dispose();
    }
}
