using System.Globalization;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Capabilities;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Validation;
using ArquitecturaBaseMultitenant.Application.UnitTests.TestDoubles;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.Helpdesk;

/// <summary>SP-13. La bandeja del operador no abre fichas ni revela títulos privados al modelo.</summary>
public sealed class PlatformHelpdeskReadSourceTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public void Only_the_two_inbox_reads_are_available_to_the_operator_in_the_app()
    {
        using var scene = new Scene();
        Assert.Equal(["platform_helpdesk_requests", "platform_helpdesk_summary"], scene.Source.Capabilities.Select(x => x.Key));
        Assert.All(scene.Source.Capabilities, read =>
        {
            Assert.Equal(1, read.Version);
            Assert.Equal(Access.Platform, read.Access);
            Assert.Equal([PlatformPermissions.Helpdesk.Read], read.Permissions);
            Assert.Equal(["GET api/platform/helpdesk/requests"], read.Routes);
            Assert.True(read.Exposure.Allows(CapabilityChannel.Assistant, Access.Platform));
            Assert.False(read.Exposure.Allows(CapabilityChannel.WhatsApp, Access.Platform));
            Assert.False(read.Exposure.Allows(CapabilityChannel.Mcp, Access.Platform));
            Assert.False(CapabilityArguments.IsValid(JsonSerializer.SerializeToElement(new { sort = "title" }), read.Parameters));
        });
    }

    [Theory]
    [InlineData("es-AR", "Pedido privado")]
    [InlineData("en", "Private request")]
    public async Task Record_reloads_only_the_identified_inbox_row_without_opening_its_detail(string culture, string label)
    {
        using var scene = new Scene();
        var row = scene.Row;
        var previous = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(culture);
            var data = (await scene.ReadAsync(PlatformHelpdeskReadSource.Requests, new { requestId = row.Id })).Value;
            Assert.Equal(row.Id, scene.Query!.RequestId);
            var projection = data.AssistantProjection!;
            var item = Assert.Single(JsonSerializer.SerializeToElement(projection.Data).GetProperty("Items").EnumerateArray());
            Assert.Equal(label, item.GetProperty("Title").GetString());
            Assert.Equal(row.Id, item.GetProperty("Id").GetGuid());
            Assert.Equal(row.StatusChangedAtUtc, item.GetProperty("StatusChangedAtUtc").GetDateTime());
            Assert.Contains(row.Id.ToString(), item.GetProperty("Url").GetString()!, StringComparison.Ordinal);
            Assert.DoesNotContain(row.Title, JsonSerializer.Serialize(data, data.GetType()), StringComparison.Ordinal);
            Assert.DoesNotContain(row.Title, item.GetRawText(), StringComparison.Ordinal);
            Assert.Empty(projection.Subjects);
            scene.Page = scene.Page with { Requests = new([], null, false, 0, false) };
            var missing = await scene.ReadAsync(PlatformHelpdeskReadSource.Requests, new { requestId = row.Id });
            Assert.Equal(HelpdeskRequestErrors.NotFound, missing.Error);
        }
        finally
        {
            CultureInfo.CurrentUICulture = previous;
        }
    }

    [Fact]
    public async Task Search_applies_visibility_and_filters_before_counting_and_rechecks_the_page()
    {
        using var scene = new Scene();
        var row = scene.Row with { IsPrivate = false };
        scene.Page = scene.Page with { Requests = new([row], "next", true, 1000, true) };
        var filters = new
        {
            organizationId = row.OrganizationId,
            search = "incidente",
            type = "Problem",
            status = "Open",
            fromUtc = "2026-10-01T00:00:00Z",
            toUtc = "2026-11-01T00:00:00Z",
            deliveryState = "Pending",
        };
        var data = (await scene.ReadAsync(PlatformHelpdeskReadSource.Requests, filters)).Value;
        Assert.True(scene.Query!.HidePrivateTitles);
        Assert.Equal(row.OrganizationId, scene.Query.OrganizationId);
        Assert.Equal("incidente", scene.Query.Filters.Search);
        Assert.Equal("Open", scene.Query.Filters.Status);
        Assert.Equal(HelpdeskRequestType.Problem, scene.Query.Filters.Type);
        Assert.Equal(HelpdeskDeliveryState.Pending, scene.Query.DeliveryState);
        Assert.Equal(new DateTime(2026, 10, 1, 0, 0, 0, DateTimeKind.Utc), scene.Query.Filters.CreatedFromUtc);
        Assert.Equal(new DateTime(2026, 11, 1, 0, 0, 0, DateTimeKind.Utc), scene.Query.Filters.CreatedToUtc);
        var projection = data.AssistantProjection!;
        var response = JsonSerializer.SerializeToElement(projection.Data);
        Assert.True(response.GetProperty("TotalCapped").GetBoolean());
        Assert.Equal("next", response.GetProperty("NextCursor").GetString());
        Assert.Equal(row.Title, response.GetProperty("Items")[0].GetProperty("Title").GetString());
        var check = projection.Recheck!;
        var again = await check.ReloadAsync([scene.Source], new(check.Arguments), Ct);
        Assert.True(check.Matches(again.Value));
        scene.Page = scene.Page with { Requests = scene.Page.Requests with { Items = [scene.Row] } };
        var hidden = await check.ReloadAsync([scene.Source], new(check.Arguments), Ct);
        Assert.False(check.Matches(hidden.Value));
    }

    [Fact]
    public async Task Summary_preserves_capped_counters_and_organizations_without_any_request_data()
    {
        using var scene = new Scene();
        var row = scene.Row;
        var other = row with { Id = Guid.CreateVersion7(), OrganizationId = Guid.CreateVersion7(), OrganizationName = "Bosque" };
        scene.Page = new(new([row, other], "next", true, 1000, true), 1000, 2, true, false);
        var data = (await scene.ReadAsync(PlatformHelpdeskReadSource.Summary, new { })).Value;
        var json = JsonSerializer.SerializeToElement(data.AssistantProjection!.Data);
        Assert.Equal(1000, json.GetProperty("TotalCount").GetInt32());
        Assert.Equal(1000, json.GetProperty("OpenCount").GetInt32());
        Assert.True(json.GetProperty("TotalCapped").GetBoolean());
        Assert.True(json.GetProperty("OpenCapped").GetBoolean());
        Assert.False(json.GetProperty("PendingDeliveryCapped").GetBoolean());
        Assert.Equal(2, json.GetProperty("PendingDeliveryCount").GetInt32());
        Assert.True(json.GetProperty("Partial").GetBoolean());
        Assert.Equal(2, json.GetProperty("OrganizationsInPage").GetArrayLength());
        foreach (var hidden in new[] { row.Title, row.Id.ToString(), row.Number!, "Title", "RequestedBy" })
        {
            Assert.DoesNotContain(hidden, json.GetRawText(), StringComparison.Ordinal);
            Assert.DoesNotContain(hidden, JsonSerializer.Serialize(data, data.GetType()), StringComparison.Ordinal);
        }
        var check = data.AssistantProjection.Recheck!;
        scene.Page = scene.Page with { PendingDeliveryCount = 1 };
        var changed = await check.ReloadAsync([scene.Source], new(check.Arguments), Ct);
        Assert.False(check.Matches(changed.Value));
    }

    [Theory]
    [InlineData("platform_helpdesk_requests")]
    [InlineData("platform_helpdesk_summary")]
    public async Task Revocation_hides_even_totals_and_refuses_subsequent_reads(string key)
    {
        using var scene = new Scene { RevokeDuringRead = true };
        Assert.Equal(ErrorType.Forbidden, (await scene.ReadAsync(key, new { })).Error.Type);
        Assert.Equal(ErrorType.Forbidden, (await scene.ReadAsync(key, new { })).Error.Type);
        Assert.Equal(1, scene.Lookups);
    }

    private sealed class Scene : IDisposable, ICurrentUser, IPlatformPermissionService
    {
        private readonly ServiceFixture<PlatformHelpdeskService> fixture = new(new PlatformHelpdeskQueryValidator());
        private bool allowed = true;
        public Guid? UserId { get; } = Guid.CreateVersion7();
        public Access? Access => Domain.Users.Access.Platform;
        public bool RevokeDuringRead { get; init; }
        public int Lookups { get; private set; }
        public PlatformHelpdeskReadSource Source { get; }
        public PlatformHelpdeskQuery? Query { get; private set; }
        public PlatformHelpdeskPageResponse Page { get; set; }
        public PlatformHelpdeskRequestResponse Row { get; }

        public Scene()
        {
            var now = fixture.TimeProvider.GetUtcNow().UtcDateTime;
            Row = new(Guid.CreateVersion7(), Guid.CreateVersion7(), "Delta", "TextoReservado", HelpdeskRequestType.Problem,
                HelpdeskRequestStatus.Received, "SOP-17", now, true, HelpdeskDeliveryState.Pending, null)
            {
                StatusChangedAtUtc = now,
            };
            Page = new(new([Row], null, false, 1, false), 1, 1, false, false);
            var reader = InterfaceStub.Of<IPlatformHelpdeskReader>(new()
            {
                [nameof(IPlatformHelpdeskReader.ListAsync)] = args =>
                {
                    Query = (PlatformHelpdeskQuery)args[0]!;
                    Lookups++;
                    if (RevokeDuringRead) allowed = false;
                    return Task.FromResult(Page);
                },
            });
            Source = new(new PlatformHelpdeskService(new(this, this, new(true, false)), reader, fixture.Validator,
                fixture.TimeProvider, fixture.Logger));
        }

        public Task<Result<CapabilityData>> ReadAsync(string key, object filters)
        {
            var capability = Source.Capabilities.Single(read => read.Key == key);
            var json = JsonSerializer.SerializeToElement(filters);
            Assert.True(CapabilityArguments.IsValid(json, capability.Parameters));
            return Source.ExecuteAsync(capability, new(json), Ct);
        }

        public Task<bool> HasPermissionAsync(Guid userId, string permission, CancellationToken cancellationToken) =>
            Task.FromResult(allowed && userId == UserId && permission == PlatformPermissions.Helpdesk.Read);

        public Task<IReadOnlyList<string>> GetPermissionsAsync(Guid userId, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public void Dispose() => fixture.Dispose();
    }
}
