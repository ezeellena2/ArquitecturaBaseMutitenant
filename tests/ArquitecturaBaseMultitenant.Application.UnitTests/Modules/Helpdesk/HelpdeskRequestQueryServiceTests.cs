using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Identity;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Configuration;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Validation;
using ArquitecturaBaseMultitenant.Application.UnitTests.TestDoubles;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Users;
using Microsoft.Extensions.Options;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.Helpdesk;

/// <summary>SP-02 a SP-04. Los permisos y el período deben seguir vigentes al entregar títulos, totales y recibos.</summary>
public sealed class HelpdeskRequestQueryServiceTests
{
    [Fact]
    public async Task Platform_preserves_flat_filter_errors_and_its_own_sort_validation()
    {
        var query = new PlatformHelpdeskQuery(null, null, "Open", null, null, "!", 0, null, null, "bad-sort");
        var result = await new PlatformHelpdeskQueryValidator().ValidateAsync(query, TestContext.Current.CancellationToken);

        Assert.Equal(["After", "Limit", "Sort"], result.Errors.Select(error => error.PropertyName).Order(StringComparer.Ordinal));
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private static HelpdeskRequestsQuery Query => new("privado", null, "Open", null, null, null, null);

    [Fact]
    public async Task Lists_are_independent_and_recheck_total_visibility()
    {
        using var scene = new Scene();
        var own = await scene.Service.ListOwnAsync(Query, Ct);
        Assert.Null(Assert.Single(own.Value.Items).RequestedBy);
        Assert.True(scene.Own);
        Assert.Equal(ErrorType.Forbidden, (await scene.Service.ListAsync(Query, Ct)).Error.Type);
        Assert.Equal(1, scene.Reads);

        scene.Access.Granted = [Permissions.Helpdesk.ReadAll];
        Assert.Equal(ErrorType.Forbidden, (await scene.Service.ListOwnAsync(Query, Ct)).Error.Type);
        var all = await scene.Service.ListAsync(Query, Ct);
        Assert.Equal("Lucía", Assert.Single(all.Value.Items).RequestedBy);
        Assert.False(scene.Own);
        Assert.Equal(1, scene.Names);
        scene.OnRead = () => scene.Access.Granted = [Permissions.Helpdesk.Request];
        Assert.Equal(ErrorType.Forbidden, (await scene.Service.ListAsync(Query, Ct)).Error.Type);
    }

    [Fact]
    public async Task No_details_or_receipt_for_another_tenant_or_old_private_request()
    {
        using var scene = new Scene();
        var own = scene.Scope;
        foreach (var scope in new[] { own with { TenantId = Guid.CreateVersion7() }, own with { AuthorPeriodId = Guid.CreateVersion7() } })
        {
            scene.Scope = scope;
            Assert.Equal(HelpdeskRequestErrors.NotFound, (await scene.Service.GetAsync(scene.Id, Ct)).Error);
            Assert.Equal(HelpdeskRequestErrors.NotFound, (await scene.Service.GetOwnReceiptAsync(scene.Id, Ct)).Error);
        }
        Assert.Equal(0, scene.Reads);
        scene.Access.Granted = [Permissions.Helpdesk.ReadAll, Permissions.Helpdesk.Request];
        Assert.True((await scene.Service.GetAsync(scene.Id, Ct)).IsSuccess);
        Assert.Equal(HelpdeskRequestErrors.NotFound, (await scene.Service.GetOwnReceiptAsync(scene.Id, Ct)).Error);
    }

    [Fact]
    public async Task A_delivery_that_writes_while_the_author_opens_the_request_does_not_hide_it()
    {
        using var scene = new Scene();
        scene.OnRead = () =>
        {
            if (scene.Reads <= 3) scene.Version++;
            if (scene.Reads == 2) scene.Scope = scene.Scope with { Status = HelpdeskRequestStatus.InProgress };
        };
        var opened = await scene.Service.GetAsync(scene.Id, Ct);
        Assert.Equal(3u, opened.Value.Version);
        Assert.Equal(4, scene.Reads);

        scene.OnRead = () => scene.Version++;
        Assert.Equal(HelpdeskRequestErrors.NotFound, (await scene.Service.GetAsync(scene.Id, Ct)).Error);
        Assert.Equal(9, scene.Reads);
    }

    [Fact]
    public async Task A_status_change_between_the_authorization_and_the_detail_is_read_again_with_a_limit()
    {
        using var scene = new Scene();
        var changes = 0;
        scene.OnScope = () =>
        {
            if (++changes == 1) scene.Scope = scene.Scope with { Status = HelpdeskRequestStatus.InProgress };
        };
        Assert.Equal(HelpdeskRequestStatus.InProgress, (await scene.Service.GetAsync(scene.Id, Ct)).Value.Request.Status);
        Assert.Equal(2, scene.Reads);

        scene.OnScope = () => scene.Scope = scene.Scope with
        {
            Status = scene.Scope.Status == HelpdeskRequestStatus.Received ? HelpdeskRequestStatus.InProgress : HelpdeskRequestStatus.Received,
        };
        Assert.Equal(HelpdeskRequestErrors.NotFound, (await scene.Service.GetAsync(scene.Id, Ct)).Error);
        Assert.Equal(7, scene.Reads);
    }

    [Fact]
    public async Task A_shared_request_closed_while_opening_is_no_longer_visible_to_a_colleague()
    {
        using var scene = new Scene();
        scene.Scope = scene.Scope with { Visibility = HelpdeskVisibility.Shared, AuthorId = Guid.CreateVersion7() };
        Assert.True((await scene.Service.GetAsync(scene.Id, Ct)).IsSuccess);
        scene.OnRead = () => scene.Scope = scene.Scope with { Status = HelpdeskRequestStatus.Resolved };
        Assert.Equal(HelpdeskRequestErrors.NotFound, (await scene.Service.GetAsync(scene.Id, Ct)).Error);
    }

    [Fact]
    public async Task A_revoked_read_all_permission_withholds_private_details_and_the_author_of_shared_requests()
    {
        using var scene = new Scene();
        scene.Scope = scene.Scope with { AuthorId = Guid.CreateVersion7() };
        scene.Access.Granted = [Permissions.Helpdesk.ReadAll];
        scene.OnRead = () => scene.Access.Granted = [Permissions.Helpdesk.Request];
        Assert.Equal(HelpdeskRequestErrors.NotFound, (await scene.Service.GetAsync(scene.Id, Ct)).Error);

        scene.Scope = scene.Scope with { Visibility = HelpdeskVisibility.Shared };
        scene.Access.Granted = [Permissions.Helpdesk.ReadAll];
        Assert.Null((await scene.Service.GetAsync(scene.Id, Ct)).Value.Request.RequestedBy);
    }

    [Fact]
    public async Task Returning_during_a_read_or_losing_the_account_blocks_delivery()
    {
        using var scene = new Scene();
        scene.Scope = scene.Scope with { Status = HelpdeskRequestStatus.Resolved };
        var receipt = await scene.Service.GetOwnReceiptAsync(scene.Id, Ct);
        Assert.Equal(new HelpdeskCreatedResponse(scene.Id, "Privado", HelpdeskRequestStatus.Received), receipt.Value);
        scene.OnRead = () => scene.Access.PeriodId = Guid.CreateVersion7();
        Assert.Equal(HelpdeskRequestErrors.NotFound, (await scene.Service.GetOwnReceiptAsync(scene.Id, Ct)).Error);
        scene.Scope = scene.Scope with { AuthorPeriodId = scene.Access.PeriodId };
        Assert.Equal(HelpdeskRequestErrors.NotFound, (await scene.Service.ListOwnAsync(Query, Ct)).Error);
        scene.Scope = scene.Scope with { AuthorPeriodId = scene.Access.PeriodId };
        scene.OnRead = () => scene.Access.Account = UserStatus.Suspended;
        Assert.Equal(ErrorType.Forbidden, (await scene.Service.ListOwnAsync(Query, Ct)).Error.Type);
        scene.Access.Enabled = false;
        Assert.Equal(HelpdeskRequestErrors.NotFound, (await scene.Service.ListOwnAsync(Query, Ct)).Error);
    }

    [Fact]
    public async Task Invalid_filters_never_run_a_query_or_print_the_search()
    {
        using var scene = new Scene();
        var now = scene.Fixture.TimeProvider.GetUtcNow().UtcDateTime;
        foreach (var query in new[]
        {
            Query with { Limit = 0 }, Query with { Limit = 777 }, Query with { After = "?" },
            Query with { Search = new string('x', PagedRequest.MaxSearchLength + 1) },
            Query with { Status = "0" }, Query with { Type = (HelpdeskRequestType)100 },
            Query with { CreatedFromUtc = now, CreatedToUtc = now },
            Query with { CreatedToUtc = DateTime.SpecifyKind(now, DateTimeKind.Unspecified) },
            Query with { RequestedByUserId = Guid.Empty },
        })
        {
            Assert.DoesNotContain("privado", query.ToString());
            Assert.IsType<ValidationError>((await scene.Service.ListOwnAsync(query, Ct)).Error);
        }
        Assert.Equal(0, scene.Reads);
    }

    [Fact]
    public async Task Unseen_requests_are_not_delivered_after_switching_identity_period_or_permissions()
    {
        using var scene = new Scene();
        var query = Query with { OnlyUnseen = true };
        scene.OnRead = () => scene.Access.Granted = [Permissions.Helpdesk.ReadAll];
        Assert.Equal(ErrorType.Forbidden, (await scene.Service.ListOwnAsync(query, Ct)).Error.Type);
        Assert.Equal(ErrorType.Forbidden, (await scene.Service.ListOwnAsync(query, Ct)).Error.Type);
        Assert.Equal(1, scene.Reads);

        scene.Access.Granted = [Permissions.Helpdesk.Request];
        scene.OnRead = () => scene.Access.CredentialId = Guid.CreateVersion7();
        Assert.Equal(ErrorType.Forbidden, (await scene.Service.ListOwnAsync(query, Ct)).Error.Type);
        scene.Access.CredentialId = null;
        scene.OnRead = () => scene.Access.PeriodId = Guid.CreateVersion7();
        Assert.Equal(HelpdeskRequestErrors.NotFound, (await scene.Service.ListOwnAsync(query, Ct)).Error);
        Assert.Equal(3, scene.Reads);
    }

    [Fact]
    public async Task Only_own_requests_can_filter_by_unseen_and_only_the_web_inbox_gets_flags_and_global_count()
    {
        using var scene = new Scene();
        var query = Query with { OnlyUnseen = true };
        var own = await scene.Service.ListOwnAsync(query, Ct);
        Assert.True(Assert.Single(own.Value.Items).Unseen);
        Assert.Equal(2, own.Value.Unseen);
        Assert.Equal(1, scene.Reads);

        var channel = await scene.Service.ListForChannelAsync(query, true, Ct);
        Assert.True(channel.IsSuccess);
        Assert.True(scene.Own);
        Assert.True(scene.OnlyUnseen);
        var item = Assert.Single(channel.Value.Page.Items);
        Assert.Equal(scene.Id, item.Id);
        Assert.False(item.Unseen);
        Assert.Equal(0, channel.Value.Page.Unseen);
        Assert.Null(item.RequestedBy);
        Assert.Null(channel.Value.Authors);
        Assert.Equal(2, scene.Reads);

        scene.Access.Granted = [Permissions.Helpdesk.ReadAll];
        Assert.Equal(RequestErrors.InvalidRequest, (await scene.Service.ListAsync(query, Ct)).Error);
        Assert.Equal(RequestErrors.InvalidRequest, (await scene.Service.ListForChannelAsync(query, false, Ct)).Error);
        Assert.Equal(2, scene.Reads);
        Assert.Equal(0, scene.Names);
    }

    private sealed class Scene : IDisposable
    {
        public ServiceFixture<HelpdeskRequestQueryService> Fixture { get; } = new(new HelpdeskRequestsQueryValidator());
        public HelpdeskAccessFixture Access { get; } = new();
        public Guid Id { get; } = Guid.CreateVersion7();
        public HelpdeskRequestScope Scope { get; set; }
        public Action? OnRead { get; set; }
        public Action? OnScope { get; set; }
        public uint Version { get; set; }
        public int Reads { get; private set; }
        public int Names { get; private set; }
        public bool Own { get; private set; }
        public bool OnlyUnseen { get; private set; }
        public HelpdeskRequestQueryService Service { get; }

        public Scene()
        {
            Scope = new(Access.TenantId, Access.UserId, Access.PeriodId, HelpdeskVisibility.Private, HelpdeskRequestStatus.Received);
            var now = Fixture.TimeProvider.GetUtcNow().UtcDateTime;
            var item = new HelpdeskRequestListItemResponse(Id, null, HelpdeskRequestType.Problem, "Privado",
                HelpdeskRequestStatus.Received, now, now, true, null);
            var reader = InterfaceStub.Of<IHelpdeskRequestReader>(new()
            {
                [nameof(IHelpdeskRequestReader.FindScopeAsync)] = _ =>
                {
                    var row = new HelpdeskRequestAccessRow(Scope);
                    OnScope?.Invoke();
                    return Task.FromResult<HelpdeskRequestAccessRow?>(row);
                },
                [nameof(IHelpdeskRequestReader.ListAsync)] = args =>
                {
                    Own = (bool)args[2]!;
                    OnlyUnseen = ((HelpdeskRequestsQuery)args[0]!).OnlyUnseen;
                    var row = new HelpdeskRequestRow(item with { Unseen = OnlyUnseen }, Scope);
                    return Read(new HelpdeskRequestPageRow(new([row], null, false), 1, OnlyUnseen ? 2 : 0));
                },
                [nameof(IHelpdeskRequestReader.FindDetailAsync)] = args => Read<HelpdeskRequestDetailResponse?>((HelpdeskRequestScope)args[1]! != Scope ? null
                    : new(item with { Status = Scope.Status }, "detalle", HelpdeskRequestOrigin.Web, null, [], new(false)) { Version = Version }),
                [nameof(IHelpdeskRequestReader.ConversationAsync)] = _ => Task.FromResult<HelpdeskConversationStateRow?>(
                    new(Scope, item.Type, Version, HelpdeskDeliveryState.Delivered, true, true, false, null, null, null)),
                [nameof(IHelpdeskRequestReader.FindTitleAsync)] = _ => Read<string?>(item.Title),
            });
            var names = InterfaceStub.Of<IUserDisplayNameReader>(new()
            {
                [nameof(IUserDisplayNameReader.FindAsync)] = _ =>
                {
                    Names++;
                    return Task.FromResult<IReadOnlyDictionary<Guid, string>>(new Dictionary<Guid, string> { [Scope.AuthorId!.Value] = "Lucía" });
                },
            });
            var settings = InterfaceStub.Of<IHelpdeskSettingsReader>(new()
            {
                [nameof(IHelpdeskSettingsReader.FindAsync)] = _ => Task.FromResult<HelpdeskSettingsResponse?>(null),
            });
            Service = new(Access.Guard, reader, names, settings,
                Fixture.Validator, Fixture.TimeProvider, Fixture.Logger, Options.Create(new HelpdeskOptions()));
        }

        private Task<T> Read<T>(T value)
        {
            Reads++;
            OnRead?.Invoke();
            return Task.FromResult(value);
        }

        public void Dispose() => Fixture.Dispose();
    }
}
