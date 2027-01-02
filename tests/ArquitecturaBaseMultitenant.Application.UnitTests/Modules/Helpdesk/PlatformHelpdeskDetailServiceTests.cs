using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Identity;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Files;
using ArquitecturaBaseMultitenant.Application.Models.Tenancy;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Services;
using ArquitecturaBaseMultitenant.Application.Services.Platform;
using ArquitecturaBaseMultitenant.Application.UnitTests.TestDoubles;
using ArquitecturaBaseMultitenant.Domain.Auditing;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.Users;
using Microsoft.Extensions.Logging.Abstractions;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.Helpdesk;

/// <summary>SP-08. El evento precede a cada lectura y una revocación retiene también el archivo ya abierto.</summary>
public sealed class PlatformHelpdeskDetailServiceTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_private_request_and_two_captures_commit_three_events_without_private_text()
    {
        using var scene = new Scene();
        var detail = (await scene.Service.GetAsync(scene.Id, Ct)).Value;
        Assert.Equal("Delta", detail.OrganizationName);
        Assert.Equal("Lucía", detail.Request.RequestedBy);
        Assert.Equal("Texto reservado", detail.Description);
        Assert.Equal(scene.Ticket!.JiraLink, detail.JiraLink);
        Assert.Null(scene.Active);
        foreach (var capture in detail.Captures)
        {
            var result = await scene.Service.CaptureAsync(scene.Id, capture.FileId, StoredFileVariant.Thumbnail, Ct);
            await using var content = result.Value.Content;
            Assert.True(content.CanRead);
            Assert.Equal(new StoredFileReadTarget(capture.FileId, scene.Id, scene.Organization), scene.Target);
            Assert.Equal(StoredFileVariant.Thumbnail, scene.Variant);
            Assert.Null(scene.Active);
        }

        Assert.Equal(3, scene.Transaction.Commits);
        Assert.Collection(scene.Events, entry => Check(entry, null),
            entry => Check(entry, scene.First), entry => Check(entry, scene.Second));

        void Check(SecurityEvent entry, Guid? capture)
        {
            Assert.Equal(SecurityEventType.PlatformTenantEntered, entry.Type);
            Assert.Equal(scene.UserId, entry.ActorId);
            Assert.Equal(scene.Organization, entry.TargetTenantId);
            Assert.DoesNotContain("reservado", entry.Reason + entry.Changes);
            Assert.DoesNotContain("Lucía", entry.Reason + entry.Changes);
            using var evidence = JsonDocument.Parse(entry.Changes);
            var fields = evidence.RootElement;
            Assert.Equal(scene.Id, fields.GetProperty("helpdeskRequest").GetProperty("id").GetGuid());
            Assert.True(fields.GetProperty("helpdeskPrivate").GetProperty("after").GetBoolean());
            Assert.Equal(capture.HasValue, fields.TryGetProperty("helpdeskCapture", out var file));
            if (capture.HasValue) Assert.Equal(capture.Value, file.GetProperty("id").GetGuid());
        }
    }

    [Fact]
    public async Task Permission_and_access_are_checked_before_looking_up_even_a_missing_request()
    {
        using var scene = new Scene { Allowed = false };
        Assert.Equal(ErrorType.Forbidden, (await scene.Service.GetAsync(scene.Id, Ct)).Error.Type);
        Assert.Equal(ErrorType.Forbidden, (await scene.CaptureAsync()).Error.Type);
        scene.Allowed = true;
        scene.Access = Access.Business;
        Assert.Equal(ErrorType.Forbidden, (await scene.Service.GetAsync(scene.Id, Ct)).Error.Type);
        scene.Access = Access.Platform;
        scene.IntegrationCredentialId = Guid.CreateVersion7();
        Assert.Equal(ErrorType.Forbidden, (await scene.CaptureAsync()).Error.Type);
        Assert.Equal(0, scene.Lookups);
        Assert.Empty(scene.Events);
    }

    [Fact]
    public async Task An_unavailable_module_hides_the_projection_even_for_an_operator()
    {
        using var scene = new Scene(installed: false);
        Assert.Equal(HelpdeskRequestErrors.NotFound, (await scene.Service.GetAsync(scene.Id, Ct)).Error);
        Assert.Equal(HelpdeskRequestErrors.NotFound, (await scene.CaptureAsync()).Error);
        Assert.Equal(0, scene.Lookups);
        Assert.Empty(scene.Events);
    }

    [Fact]
    public async Task A_missing_ticket_or_uncommitted_audit_never_opens_private_data()
    {
        using var scene = new Scene();
        Assert.Equal(HelpdeskRequestErrors.NotFound, (await scene.Service.GetAsync(Guid.CreateVersion7(), Ct)).Error);
        Assert.Equal(HelpdeskRequestErrors.NotFound,
            (await scene.Service.CaptureAsync(scene.Id, Guid.Empty, StoredFileVariant.Content, Ct)).Error);
        Assert.Empty(scene.Events);
        scene.Transaction.CommitFailure = new InvalidOperationException();
        await Assert.ThrowsAsync<InvalidOperationException>(() => scene.CaptureAsync());
        Assert.Equal(0, scene.ScopeReads);
        Assert.Null(scene.Active);
    }

    [Fact]
    public async Task A_mismatched_organization_or_visibility_stops_before_content()
    {
        using var scene = new Scene();
        scene.Scope = scene.Scope with { TenantId = Guid.CreateVersion7() };
        Assert.Equal(HelpdeskRequestErrors.NotFound, (await scene.Service.GetAsync(scene.Id, Ct)).Error);
        scene.Scope = scene.Scope with { TenantId = scene.Organization, Visibility = HelpdeskVisibility.Shared };
        Assert.Equal(HelpdeskRequestErrors.NotFound, (await scene.CaptureAsync()).Error);
        Assert.Null(scene.Active);
        Assert.Null(scene.Stream);
        Assert.Equal(0, scene.Details);
    }

    [Fact]
    public async Task A_foreign_file_never_opens_and_a_link_removed_in_flight_closes_the_stream()
    {
        using var scene = new Scene();
        var foreign = await scene.Service.CaptureAsync(scene.Id, Guid.CreateVersion7(), StoredFileVariant.Content, Ct);
        Assert.Equal(HelpdeskRequestErrors.NotFound, foreign.Error);
        Assert.Null(scene.Stream);
        scene.OnRead = () => scene.Linked = false;
        Assert.Equal(HelpdeskRequestErrors.NotFound, (await scene.CaptureAsync()).Error);
        Assert.False(scene.Stream!.CanRead);
        Assert.Null(scene.Active);
    }

    [Fact]
    public async Task Permission_loss_or_removing_the_author_while_reading_withholds_the_detail()
    {
        using var scene = new Scene();
        scene.OnRead = () => scene.Allowed = false;
        Assert.Equal(ErrorType.Forbidden, (await scene.Service.GetAsync(scene.Id, Ct)).Error.Type);
        Assert.Null(scene.Active);
        scene.Allowed = true;
        scene.OnRead = () => scene.Scope = scene.Scope with { AuthorId = null, AuthorPeriodId = null };
        Assert.Equal(HelpdeskRequestErrors.NotFound, (await scene.Service.GetAsync(scene.Id, Ct)).Error);
        scene.OnRead = null;
        Assert.Null((await scene.Service.GetAsync(scene.Id, Ct)).Value.Request.RequestedBy);
        Assert.Null(scene.Active);
    }

    [Fact]
    public async Task A_delivery_that_advances_while_the_operator_reads_does_not_hide_the_request()
    {
        using var scene = new Scene();
        scene.Ticket = scene.Ticket! with { DeliveryState = HelpdeskDeliveryState.Pending, JiraLink = null };
        scene.OnRead = () =>
        {
            scene.Ticket = scene.Ticket! with { DeliveryState = HelpdeskDeliveryState.Delivered, Status = HelpdeskRequestStatus.InProgress };
            scene.Scope = scene.Scope with { Status = HelpdeskRequestStatus.InProgress };
        };
        Assert.Equal("Texto reservado", (await scene.Service.GetAsync(scene.Id, Ct)).Value.Description);
        scene.Ticket = scene.Ticket! with { DeliveryState = HelpdeskDeliveryState.Uncertain };
        await using var capture = (await scene.CaptureAsync()).Value.Content;
        Assert.True(capture.CanRead);
        scene.OnRead = () => scene.Ticket = scene.Ticket! with { IsPrivate = false };
        Assert.Equal(HelpdeskRequestErrors.NotFound, (await scene.Service.GetAsync(scene.Id, Ct)).Error);
        Assert.Null(scene.Active);
    }

    [Fact]
    public async Task A_status_change_between_both_reads_is_read_again_under_the_same_audited_entry()
    {
        using var scene = new Scene();
        scene.OnScope = () =>
        {
            if (scene.ScopeReads == 1) scene.Scope = scene.Scope with { Status = HelpdeskRequestStatus.InProgress };
        };
        Assert.Equal(HelpdeskRequestStatus.InProgress, (await scene.Service.GetAsync(scene.Id, Ct)).Value.Request.Status);
        Assert.Equal(2, scene.Details);
        Assert.Single(scene.Events);
        Assert.Null(scene.Active);

        scene.OnScope = () => scene.Scope = scene.Scope with
        {
            Status = scene.Scope.Status == HelpdeskRequestStatus.Received ? HelpdeskRequestStatus.InProgress : HelpdeskRequestStatus.Received,
        };
        Assert.Equal(HelpdeskRequestErrors.NotFound, (await scene.Service.GetAsync(scene.Id, Ct)).Error);
        Assert.Equal(7, scene.Details);
        Assert.Equal(2, scene.Events.Count);
        Assert.Null(scene.Active);
    }

    [Fact]
    public async Task A_permission_removed_before_reading_again_withholds_the_detail()
    {
        using var scene = new Scene();
        scene.OnScope = () =>
        {
            scene.Allowed = false;
            if (scene.ScopeReads == 1) scene.Scope = scene.Scope with { Status = HelpdeskRequestStatus.InProgress };
        };
        Assert.Equal(ErrorType.Forbidden, (await scene.Service.GetAsync(scene.Id, Ct)).Error.Type);
        Assert.Equal(1, scene.Details);
        Assert.Null(scene.Active);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_revocation_or_ticket_removal_disposes_the_stream_before_delivery(bool revoke)
    {
        using var scene = new Scene();
        scene.OnRead = () =>
        {
            if (revoke) scene.Allowed = false;
            else scene.Ticket = null;
        };
        var result = await scene.CaptureAsync();
        Assert.Equal(revoke ? ErrorType.Forbidden : ErrorType.NotFound, result.Error.Type);
        Assert.False(scene.Stream!.CanRead);
        Assert.Null(scene.Active);
    }

    private sealed class Scene : IDisposable, ICurrentUser, IPlatformPermissionService, ISecurityEventRepository,
        ITenantScope, IRequestInfo, IStoredFileService
    {
        private readonly ServiceFixture<PlatformHelpdeskDetailService> fixture = new();
        public Guid Id { get; } = Guid.CreateVersion7();
        public Guid First { get; } = Guid.CreateVersion7();
        public Guid Second { get; } = Guid.CreateVersion7();
        public Guid Organization { get; } = Guid.CreateVersion7();
        public Guid? UserId { get; } = Guid.CreateVersion7();
        public Guid? IntegrationCredentialId { get; set; }
        public Access? Access { get; set; } = Domain.Users.Access.Platform;
        public string? IpAddress => "192.0.2.1";
        public string? UserAgent => null;
        public bool Allowed { get; set; } = true;
        public bool Linked { get; set; } = true;
        public Guid? Active { get; private set; }
        public List<SecurityEvent> Events { get; } = [];
        public FakeUnitOfWork Transaction { get; } = new();
        public PlatformHelpdeskRequestResponse? Ticket { get; set; }
        public HelpdeskRequestScope Scope { get; set; }
        public int Lookups { get; private set; }
        public int ScopeReads { get; private set; }
        public int Details { get; private set; }
        public Action? OnRead { get; set; }
        public Action? OnScope { get; set; }
        public MemoryStream? Stream { get; private set; }
        public StoredFileReadTarget Target { get; private set; }
        public StoredFileVariant Variant { get; private set; }
        public PlatformHelpdeskDetailService Service { get; }

        public Scene(bool installed = true)
        {
            var now = fixture.TimeProvider.GetUtcNow().UtcDateTime;
            Scope = new(Organization, Guid.CreateVersion7(), Guid.CreateVersion7(), HelpdeskVisibility.Private, HelpdeskRequestStatus.Received);
            Ticket = new(Id, Organization, "Delta", "Título reservado", HelpdeskRequestType.Problem, Scope.Status,
                "SOP-1", now, true, HelpdeskDeliveryState.Delivered, "https://soporte.example.test/browse/SOP-1");
            var access = new PlatformScopeAccessService(this, this, this, Transaction, fixture.TimeProvider,
                this, NullLogger<PlatformScopeAccessService>.Instance);
            var tenants = InterfaceStub.Of<ITenantReader>(new()
            {
                [nameof(ITenantReader.FindByIdAsync)] = _ =>
                    Task.FromResult<TenantRow?>(new(Organization, TenantKind.Business, TenantStatus.Active, "Delta")),
            });
            var tickets = InterfaceStub.Of<IPlatformHelpdeskReader>(new()
            {
                [nameof(IPlatformHelpdeskReader.FindAsync)] = args =>
                {
                    Lookups++;
                    return Task.FromResult((Guid)args[0]! == Id ? Ticket : null);
                },
            });
            var reader = InterfaceStub.Of<IHelpdeskRequestReader>(new()
            {
                [nameof(IHelpdeskRequestReader.FindScopeAsync)] = args => FindScope((Guid)args[0]!, null),
                [nameof(IHelpdeskRequestReader.FindCaptureScopeAsync)] = args => FindScope((Guid)args[0]!, (Guid)args[1]!),
                [nameof(IHelpdeskRequestReader.FindDetailAsync)] = args =>
                {
                    Details++;
                    // Como la consulta real: el detalle solo sale con el estado y la visibilidad que se autorizaron.
                    if ((HelpdeskRequestScope)args[1]! != Scope) return Task.FromResult<HelpdeskRequestDetailResponse?>(null);
                    var item = new HelpdeskRequestListItemResponse(Id, "SOP-1", HelpdeskRequestType.Problem, "Título reservado",
                        Scope.Status, now, now, true, null);
                    OnRead?.Invoke();
                    return Task.FromResult<HelpdeskRequestDetailResponse?>(new(item, "Texto reservado",
                        HelpdeskRequestOrigin.Web, null, [new(First, 1), new(Second, 2)], new(true)));
                },
            });
            var names = InterfaceStub.Of<IUserDisplayNameReader>(new()
            {
                [nameof(IUserDisplayNameReader.FindAsync)] = args =>
                    Task.FromResult<IReadOnlyDictionary<Guid, string>>(new Dictionary<Guid, string>
                    { [Assert.Single((IReadOnlyCollection<Guid>)args[0]!)] = "Lucía" }),
            });
            Service = new(new PlatformHelpdeskAccessGuard(this, this, new(installed, false)), new PlatformActionGuard(access, this, tenants),
                tickets, reader, names, this, fixture.TimeProvider, fixture.Logger);
        }

        public Task<Result<StoredFileResponse>> CaptureAsync() => Service.CaptureAsync(Id, First, StoredFileVariant.Content, Ct);

        private Task<HelpdeskRequestAccessRow?> FindScope(Guid id, Guid? fileId)
        {
            Assert.Equal(Organization, Active);
            Assert.Equal(Id, id);
            ScopeReads++;
            var matches = fileId is null || (Linked && (fileId == First || fileId == Second));
            var row = matches ? new HelpdeskRequestAccessRow(Scope) : null;
            OnScope?.Invoke();
            return Task.FromResult(row);
        }

        public Task<Result<StoredFileResponse>> OpenAsync(string use, StoredFileReadTarget target, StoredFileVariant variant, CancellationToken ct)
        {
            Assert.Equal(Organization, Active);
            Assert.Equal(HelpdeskCapture.Use, use);
            Target = target;
            Variant = variant;
            Stream = new MemoryStream([1, 2]);
            OnRead?.Invoke();
            return Task.FromResult(Result.Success(new StoredFileResponse(Stream, "image/png", "foto.png", StoredFileDelivery.Inline)));
        }

        public Task<bool> HasPermissionAsync(Guid userId, string permission, CancellationToken cancellationToken) =>
            Task.FromResult(userId == UserId && permission == PlatformPermissions.Helpdesk.Read && Allowed);

        public Task<IReadOnlyList<string>> GetPermissionsAsync(Guid userId, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public void Add(SecurityEvent securityEvent) => Events.Add(securityEvent);

        public IDisposable Enter(Guid tenantId)
        {
            Assert.False(Transaction.InTransaction);
            Assert.Equal(Events.Count, Transaction.Commits);
            Assert.Equal(Organization, tenantId);
            Assert.Null(Active);
            Active = tenantId;
            return new Exit(this);
        }

        public IDisposable Enter(Guid tenantId, TenantKind kind) => Enter(tenantId);
        private sealed class Exit(Scene scene) : IDisposable
        {
            public void Dispose() => scene.Active = null;
        }

        public void Dispose()
        {
            Stream?.Dispose();
            fixture.Dispose();
        }
    }
}
