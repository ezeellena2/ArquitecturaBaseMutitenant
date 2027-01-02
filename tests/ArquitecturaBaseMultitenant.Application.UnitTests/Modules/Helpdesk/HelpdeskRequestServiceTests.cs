using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Files;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Idempotency;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Identity;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Files;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Validation;
using ArquitecturaBaseMultitenant.Application.Services.Files;
using ArquitecturaBaseMultitenant.Application.Services.OrganizationUsers;
using ArquitecturaBaseMultitenant.Application.UnitTests.TestDoubles;
using ArquitecturaBaseMultitenant.Domain.Auditing;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using Microsoft.Extensions.Logging.Abstractions;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.Helpdesk;

/// <summary>El alta conserva un autor vigente, respeta el cupo y nunca admite contexto libre de la pantalla.</summary>
public sealed partial class HelpdeskRequestServiceTests
{
    private const string TraceId = "00-4bf92f3577b34da6a3ce929d0e0e4736-00f067aa0ba902b7-01";
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private static CreateHelpdeskRequest Request => new(HelpdeskRequestType.Problem, "  Tít\u200Bulo ", "  Detalle  ",
        HelpdeskVisibility.Private, TraceId);

    private static HelpdeskCapture Unopened(long bytes = 1) =>
        new("files[]", "prueba.png", "image/png", bytes, () => throw new InvalidOperationException("El archivo no debe abrirse."));

    [Fact]
    public async Task Limits_follow_current_settings_and_storage_availability()
    {
        using var fixture = new Fixture();
        var defaults = (await fixture.Service.GetLimitsAsync(Ct)).Value;
        Assert.Equal(10, defaults.RequestsPerHour);
        Assert.Equal(5, defaults.MaxCaptures);
        Assert.Equal(5, defaults.MaxCaptureMegabytes);
        Assert.Equal(["image/png", "image/jpeg"], defaults.CaptureTypes);
        Assert.True(defaults.StorageAvailable);
        Assert.Null(defaults.Video);
        fixture.VideoLimits = new(9_000_000, TimeSpan.FromSeconds(75), 4, TimeSpan.FromMinutes(15));
        var video = Assert.IsType<HelpdeskVideoLimitsResponse>((await fixture.Service.GetLimitsAsync(Ct)).Value.Video);
        Assert.Equal(9_000_000L, video.MaxBytes);
        Assert.Equal(75, video.MaxDurationSeconds);
        Assert.Equal(FileUploadGrant.BlockSize, video.BlockBytes);
        Assert.Equal(["video/mp4", "video/quicktime", "video/webm"], video.MediaTypes);
        fixture.Storage = false;

        fixture.Settings = new(2, 0, 3, 180, 365, 1);
        var updated = (await fixture.Service.GetLimitsAsync(Ct)).Value;
        Assert.Equal(2, updated.RequestsPerHour);
        Assert.Equal(0, updated.MaxCaptures);
        Assert.Equal(3, updated.MaxCaptureMegabytes);
        Assert.False(updated.StorageAvailable);
        Assert.Null(updated.Video);
        Assert.Equal(0, fixture.Unit.Transactions);
    }

    [Fact]
    public async Task Integration_limits_require_the_explicit_request_grant_before_and_after_reading()
    {
        using var fixture = new Fixture();
        fixture.Actor.CredentialId = Guid.CreateVersion7();
        fixture.Actor.Granted = [Permissions.Helpdesk.ReadAll];
        Assert.Equal(ErrorType.Forbidden, (await fixture.Service.GetLimitsAsync(Ct)).Error.Type);
        fixture.Actor.Granted = [Permissions.Helpdesk.Request];
        fixture.Settings = new(3, 2, 1, 180, 365, 1);
        fixture.VideoLimits = new(9_000_000, TimeSpan.FromSeconds(75), 4, TimeSpan.FromMinutes(15));
        var limits = (await fixture.Service.GetLimitsAsync(Ct)).Value;
        Assert.Equal(3, limits.RequestsPerHour);
        Assert.Null(limits.Video);
        fixture.OnSettingsRead = () => fixture.Actor.Granted = [];
        Assert.Equal(ErrorType.Forbidden, (await fixture.Service.GetLimitsAsync(Ct)).Error.Type);
        Assert.Equal(0, fixture.Unit.Transactions);
    }

    [Fact]
    public async Task Reject_invalid_input_before_opening_a_transaction()
    {
        using var fixture = new Fixture();
        var result = await fixture.Service.CreateAsync(new(HelpdeskRequestType.Problem, "\u200B", "Detalle",
            HelpdeskVisibility.Private, null), null, null, [], Ct);
        Assert.Equal(ErrorType.Validation, result.Error.Type);
        Assert.Equal(0, fixture.Unit.Transactions);
        Assert.Empty(fixture.Events);
    }

    [Theory]
    [InlineData("Usuarios", "/org/usuarios")]
    [InlineData("User", "/org/usuarios/{id}")]
    public async Task Save_the_clean_request_and_its_author_and_bind_the_receipt_in_the_same_transaction(string screen, string route)
    {
        using var fixture = new Fixture();
        var result = await fixture.Service.CreateAsync(Request, screen, route, [], Ct);
        var row = Assert.IsType<HelpdeskRequest>(fixture.Saved);
        Assert.Equal(fixture.Actor.UserId, row.AuthorId);
        Assert.Equal(fixture.Actor.PeriodId, row.AuthorPeriodId);
        Assert.Equal(fixture.NowUtc, row.CreatedAtUtc);
        Assert.Equal(HelpdeskRequestOrigin.Web, row.Origin);
        Assert.Equal(HelpdeskVisibility.Private, row.Visibility);
        Assert.Equal("Título", row.Title);
        Assert.Equal("Detalle", row.Description);
        Assert.Equal(TraceId, row.LastTraceId);
        Assert.Equal(screen, row.Screen);
        Assert.Equal(route, row.ScreenPath);
        Assert.NotNull(row.ApiVersion);
        var participant = Assert.IsType<HelpdeskParticipant>(fixture.Author);
        Assert.Equal(row.Id, participant.RequestId);
        Assert.Equal(row.AuthorId, participant.UserId);
        Assert.Equal(row.AuthorPeriodId, participant.PeriodId);
        Assert.Equal(new HelpdeskCreatedResponse(row.Id, row.Title, HelpdeskRequestStatus.Received), result.Value.Value);
        Assert.Equal(row.Id, result.Value.Reference.Id);
        Assert.Equal(202, result.Value.Reference.StatusCode);
        Assert.Equal(["account", "deletion", "quota", "write", "sync", "bind", "commit"], fixture.Events);
        Assert.Equal(1, fixture.Unit.Transactions);
    }

    [Theory]
    [InlineData("Usuarios", "/org/usuarios?correo=privado")]
    [InlineData("Usuarios", "/org/usuarios/{id}")]
    [InlineData("Usuario", "/org/usuarios/790bdd70-f138-4d9e-9447-262fa9154447")]
    [InlineData("Nombre privado", "/org/usuarios")]
    [InlineData("Usuarios", "https://example.org/org/usuarios")]
    public async Task Discard_unknown_names_or_routes_and_keep_the_request(string name, string route)
    {
        using var fixture = new Fixture();
        var result = await fixture.Service.CreateAsync(Request, name, route, [], Ct);
        Assert.True(result.IsSuccess);
        Assert.Null(fixture.Saved!.Screen);
        Assert.Null(fixture.Saved.ScreenPath);
    }

    [Fact]
    public async Task Do_not_disclose_a_receipt_if_the_permission_is_revoked_between_commit_and_delivery()
    {
        using var fixture = new Fixture();
        fixture.AfterCommit = () => fixture.Actor.Granted = [];
        var result = await fixture.Service.CreateAsync(Request, null, null, [], Ct);
        Assert.Equal(ErrorType.Forbidden, result.Error.Type);
        Assert.NotNull(fixture.Saved);
        Assert.Equal(1, fixture.Unit.Commits);
        Assert.Equal(["account", "deletion", "quota", "write", "sync", "bind", "commit"], fixture.Events);
    }

    [Fact]
    public async Task Do_not_deliver_limits_if_the_author_changed_period_during_the_read()
    {
        using var fixture = new Fixture();
        fixture.OnSettingsRead = () => fixture.Actor.PeriodId = Guid.CreateVersion7();
        var result = await fixture.Service.GetLimitsAsync(Ct);
        Assert.Equal(ErrorType.Forbidden, result.Error.Type);
    }

    [Fact]
    public async Task Reject_unavailable_uploads_without_silently_creating_a_request()
    {
        using var fixture = new Fixture { Storage = false };
        var result = await fixture.Service.CreateAsync(Request, null, null, [Unopened()], Ct);
        Assert.Equal(HelpdeskRequestErrors.FilesUnavailableCode, result.Error.Code);
        Assert.Null(fixture.Saved);
        Assert.Equal(0, fixture.Unit.Commits);
    }

    [Fact]
    public async Task Enforce_current_hourly_limit_before_files_and_round_retry_up_to_the_next_second()
    {
        using var fixture = new Fixture { Settings = new(3, 1, 2, 90, 365, 1) };
        fixture.LimitingRequestUtc = fixture.NowUtc.AddHours(-1).AddSeconds(33).AddMilliseconds(1);
        var result = await fixture.Service.CreateAsync(Request, null, null, [Unopened()], Ct);
        Assert.Equal(ErrorType.TooManyRequests, result.Error.Type);
        Assert.Equal(HelpdeskRequestErrors.HourlyLimitReachedCode, result.Error.Code);
        Assert.Equal(34, result.Error.Metadata!["retryAfter"]);
        Assert.Equal(["preflight"], fixture.Events);
        Assert.Equal(0, fixture.Unit.Transactions);
    }

    [Fact]
    public async Task Read_all_alone_cannot_read_limits_or_request_help()
    {
        using var fixture = new Fixture();
        fixture.Actor.Granted = [Permissions.Helpdesk.ReadAll];
        Assert.Equal(ErrorType.Forbidden, (await fixture.Service.GetLimitsAsync(Ct)).Error.Type);
        var result = await fixture.Service.CreateAsync(Request, null, null, [], Ct);
        Assert.Equal(ErrorType.Forbidden, result.Error.Type);
        Assert.Equal(0, fixture.Unit.Transactions);
    }

    [Theory]
    [InlineData("period")]
    [InlineData("permission")]
    [InlineData("module")]
    [InlineData("deletion")]
    public async Task Reject_a_change_while_waiting_for_the_person_lock(string change)
    {
        using var fixture = new Fixture();
        fixture.OnLock = () =>
        {
            switch (change)
            {
                case "period": fixture.Actor.PeriodId = Guid.CreateVersion7(); break;
                case "permission": fixture.Actor.Granted = []; break;
                case "module": fixture.Actor.Enabled = false; break;
                case "deletion": fixture.Deleting = true; break;
            }
        };
        var result = await fixture.Service.CreateAsync(Request, null, null, [], Ct);
        Assert.True(result.IsFailure);
        Assert.Null(fixture.Saved);
        Assert.Equal(1, fixture.Unit.Rollbacks);
    }

    private static CreateHelpdeskRequest Shared => new(HelpdeskRequestType.Improvement, "Planilla", "Agregar una columna",
        HelpdeskVisibility.Shared, null);

    [Fact]
    public async Task A_credential_has_no_personal_grants_and_cannot_create_a_private_request()
    {
        using var fixture = new Fixture();
        Assert.True((await fixture.Service.CreateForIntegrationAsync(Shared, Ct)).IsFailure);
        fixture.Actor.CredentialId = Guid.CreateVersion7();
        Assert.True((await fixture.Service.CreateForIntegrationAsync(Request, Ct)).IsFailure);
        fixture.Actor.Granted = [Permissions.Helpdesk.ReadAll];
        Assert.Equal(ErrorType.Forbidden, (await fixture.Service.CreateForIntegrationAsync(Shared, Ct)).Error.Type);
        Assert.Equal(0, fixture.Unit.Transactions);
    }

    [Fact]
    public async Task Revocation_while_waiting_for_the_credential_lock_prevents_creation_and_hides_the_limit()
    {
        using var fixture = new Fixture();
        fixture.Actor.CredentialId = Guid.CreateVersion7();
        fixture.OnLock = () => fixture.Actor.Granted = [];
        fixture.LimitingRequestUtc = fixture.NowUtc;
        var result = await fixture.Service.CreateForIntegrationAsync(Shared, Ct);
        Assert.Equal(ErrorType.Forbidden, result.Error.Type);
        Assert.Null(fixture.Saved);
        Assert.DoesNotContain("audit", fixture.Events);
        Assert.DoesNotContain("bind", fixture.Events);
    }

    [Fact]
    public async Task Only_the_same_still_authorized_integration_receives_the_receipt_after_commit_or_recovery()
    {
        using var fixture = new Fixture();
        var credential = Guid.CreateVersion7();
        fixture.Actor.CredentialId = credential;
        fixture.AfterCommit = () => fixture.Actor.Granted = [];
        var result = await fixture.Service.CreateForIntegrationAsync(Shared, Ct);
        Assert.Equal(ErrorType.Forbidden, result.Error.Type);
        var row = Assert.IsType<HelpdeskRequest>(fixture.Saved);
        Assert.Equal(credential, row.CredentialId);
        Assert.Null(fixture.Author);
        Assert.Null(row.AuthorId);
        Assert.Equal(["credential", "quota", "write", "sync", "audit", "bind", "commit"], fixture.Events);

        var receipts = new HelpdeskIntegrationIdempotencyContributor(fixture.Actor.Guard, fixture);
        Assert.Equal(ErrorType.Forbidden, (await receipts.ReplayAsync(row.Id, Ct)).Error.Type);
        fixture.Actor.Granted = [Permissions.Helpdesk.Request];
        fixture.Actor.CredentialId = Guid.CreateVersion7();
        Assert.Equal(HelpdeskRequestErrors.NotFound, (await receipts.ReplayAsync(row.Id, Ct)).Error);
        fixture.Actor.CredentialId = credential;
        fixture.OnReceiptRead = () => fixture.Actor.Enabled = false;
        Assert.Equal(HelpdeskRequestErrors.NotFound, (await receipts.ReplayAsync(row.Id, Ct)).Error);
        fixture.OnReceiptRead = null;
        fixture.Actor.Enabled = true;
        Assert.Equal(row.Id, (await receipts.ReplayAsync(row.Id, Ct)).Value.Reference.Id);
        Assert.Equal(1, fixture.Unit.Transactions);
    }

    [Fact]
    public async Task All_lengths_and_count_are_checked_before_opening_the_first_capture()
    {
        using var fixture = new Fixture { Settings = new(10, 5, 5, 90, 365, 1) };
        var tooMany = await fixture.Service.CreateAsync(Request, null, null, [.. Enumerable.Repeat(Unopened(), 6)], Ct);
        Assert.Equal(HelpdeskRequestErrors.TooManyFilesCode, tooMany.Error.Code);
        var large = await fixture.Service.CreateAsync(Request, null, null, [Unopened(), Unopened(6 * 1024 * 1024)], Ct);
        Assert.Equal(HelpdeskRequestErrors.FileTooLargeCode, large.Error.Code);
        Assert.Equal(ErrorType.PayloadTooLarge, large.Error.Type);
        Assert.Equal(0, fixture.Unit.Transactions);
    }

    [Theory]
    [InlineData("quota")]
    [InlineData("size")]
    [InlineData("period")]
    public async Task Reject_and_discard_the_staged_upload_if_conditions_change_before_the_lock(string change)
    {
        using var fixture = new Fixture { Settings = new(10, 5, 5, 90, 365, 1) };
        fixture.OnLock = () =>
        {
            if (change == "quota") fixture.LimitingRequestUtc = fixture.NowUtc;
            if (change == "size") fixture.Settings = fixture.Settings! with { MaxCaptureMegabytes = 1 };
            if (change == "period") fixture.Actor.PeriodId = Guid.CreateVersion7();
        };
        var image = new HelpdeskCapture("files[]", "prueba.png", "image/png", 2 * 1024 * 1024, () => Stream.Null);
        var result = await fixture.Service.CreateAsync(Request, null, null, [image], Ct);
        Assert.True(result.IsFailure);
        Assert.Equal(["preflight", "intake", "account", "deletion", "quota", "discard"], fixture.Events);
        Assert.Null(fixture.Saved);
        Assert.Equal(1, fixture.Unit.Rollbacks);
    }

    [Fact]
    public async Task Consume_one_video_after_the_account_lock_and_link_it_after_images_in_the_same_commit()
    {
        using var fixture = new Fixture();
        var image = new HelpdeskCapture("files[]", "prueba.png", "image/png", 50, () => Stream.Null);
        var result = await fixture.Service.CreateAsync(WithVideo(fixture.GrantId), null, null, [image], Ct);

        Assert.True(result.IsSuccess);
        Assert.Equal(["preflight", "intake", "account", "deletion", "quota", "consume", "write",
            "store", "link", "link", "sync", "bind", "commit", "confirm"], fixture.Events);
        Assert.All(fixture.Links, link => Assert.Equal(result.Value.Reference.Id, link.RequestId));
        Assert.Equal([0, 1], fixture.Links.Select(link => link.Position));
        Assert.Equal(fixture.VideoId, fixture.Links[1].FileId);
        Assert.NotEqual(fixture.VideoId, fixture.Links[0].FileId);
        Assert.Equal(1, fixture.Unit.Transactions);
    }

    [Theory]
    [InlineData("unavailable")]
    [InlineData("revoked")]
    [InlineData("period")]
    public async Task Do_not_create_or_queue_a_request_if_the_grant_or_its_owner_is_no_longer_valid(string change)
    {
        using var fixture = new Fixture();
        var grant = change == "unavailable" ? Guid.CreateVersion7() : fixture.GrantId;
        if (change == "revoked") fixture.OnConsume = () => fixture.Actor.Granted = [];
        if (change == "period") fixture.OnConsume = () => fixture.Actor.PeriodId = Guid.CreateVersion7();
        var result = await fixture.Service.CreateAsync(WithVideo(grant), null, null, [], Ct);

        Assert.Equal(change == "unavailable" ? ErrorType.NotFound : ErrorType.Forbidden, result.Error.Type);
        Assert.Equal(["account", "deletion", "quota", "consume"], fixture.Events);
        Assert.Null(fixture.Saved);
        Assert.Empty(fixture.Links);
        Assert.Equal(1, fixture.Unit.Rollbacks);
    }

    [Fact]
    public async Task Reject_empty_grants_and_never_accept_video_from_an_integration()
    {
        using var fixture = new Fixture();
        var invalid = await fixture.Service.CreateAsync(WithVideo(Guid.Empty), null, null, [], Ct);
        Assert.Equal(ErrorType.Validation, invalid.Error.Type);
        fixture.Actor.CredentialId = Guid.CreateVersion7();
        var integration = await fixture.Service.CreateForIntegrationAsync(WithVideo(fixture.GrantId), Ct);
        Assert.True(integration.IsFailure);
        Assert.Equal(0, fixture.Unit.Transactions);
        Assert.Empty(fixture.Events);
    }

    [Fact]
    public async Task Reject_repeated_video_fields_before_processing_any_attachment()
    {
        using var fixture = new Fixture();
        var request = new CreateHelpdeskRequest(Shared.Type, Shared.Title, Shared.Description, Shared.Visibility,
            null, fixture.GrantId, videoGrantCount: 2);
        var result = await fixture.Service.CreateAsync(request, null, null, [Unopened()], Ct);
        Assert.Equal(ErrorType.Validation, result.Error.Type);
        Assert.Equal(0, fixture.Unit.Transactions);
        Assert.Empty(fixture.Events);
    }

    private static CreateHelpdeskRequest WithVideo(Guid grant) =>
        new(Shared.Type, Shared.Title, Shared.Description, Shared.Visibility, null, grant);

    private sealed class Fixture : IHelpdeskRequestRepository, IHelpdeskSettingsReader, IHelpdeskVideoAttachmentRepository, IDisposable
    {
        private readonly ServiceFixture<HelpdeskRequestService> services = new(new CreateHelpdeskRequestValidator());
        public HelpdeskAccessFixture Actor { get; } = new();
        public List<string> Events { get; } = [];
        public FakeUnitOfWork Unit { get; }
        public HelpdeskRequestService Service { get; }
        public DateTime NowUtc => services.TimeProvider.GetUtcNow().UtcDateTime;
        public HelpdeskSettingsResponse? Settings { get; set; }
        public DateTime? LimitingRequestUtc { get; set; }
        public HelpdeskRequest? Saved { get; private set; }
        public HelpdeskParticipant? Author { get; private set; }
        public Action? OnLock { get; set; }
        public Action? OnSettingsRead { get; set; }
        public Action? AfterCommit { get; set; }
        public Action? OnReceiptRead { get; set; }
        public bool Deleting { get; set; }
        public string? ExpectedDigest { get; set; }
        public string? DeclaredDigest { get; private set; }
        public int LinkedPhotos { get; private set; }
        public bool Storage { get; set; } = true;
        public HelpdeskVideoLimits? VideoLimits { get; set; }
        public Guid GrantId { get; } = Guid.CreateVersion7();
        public Guid VideoId { get; } = Guid.CreateVersion7();
        public List<HelpdeskRequestFile> Links { get; } = [];
        public Action? OnConsume { get; set; }

        public Fixture()
        {
            Unit = new FakeUnitOfWork(Events) { OnCommit = () => AfterCommit?.Invoke() };
            var accounts = InterfaceStub.Of<ILoginMethodRepository>(new()
            {
                [nameof(ILoginMethodRepository.LockUserAsync)] = args =>
                {
                    Assert.True(Unit.InTransaction);
                    Assert.Equal(Actor.UserId, args[0]);
                    Events.Add("account");
                    OnLock?.Invoke();
                    return Task.CompletedTask;
                },
            });
            var users = InterfaceStub.Of<IUserStatusReader>(new()
            {
                [nameof(IUserStatusReader.LockDeletionStatesAsync)] = args =>
                {
                    Assert.Equal(Actor.UserId, Assert.Single((IReadOnlyCollection<Guid>)args[0]!));
                    Events.Add("deletion");
                    return Task.FromResult(Result.Success<IReadOnlyList<UserDeletionStateRow>>([new(Actor.UserId, Deleting)]));
                },
            });
            var idempotency = InterfaceStub.Of<IDurableIdempotencyWriter>(new()
            {
                [nameof(IDurableIdempotencyWriter.Bind)] = args =>
                {
                    Assert.True(Unit.InTransaction);
                    Assert.Equal(Actor.CredentialId is null ? HelpdeskRequestIdempotencyContributor.ReferenceKind
                        : HelpdeskIntegrationIdempotencyContributor.ReferenceKind, args[0]);
                    Assert.Equal(Saved!.Id, args[1]);
                    Events.Add("bind");
                    return null;
                },
            });
            var audit = InterfaceStub.Of<IAuditLog>(new()
            {
                [nameof(IAuditLog.Record)] = args =>
                {
                    Assert.True(Unit.InTransaction);
                    Assert.NotNull(Actor.CredentialId);
                    Assert.Equal(AuditAction.Created, args[0]);
                    Assert.Equal(nameof(HelpdeskRequest), args[1]);
                    Assert.Equal(Saved!.Id, args[2]);
                    Assert.Empty((IReadOnlyDictionary<string, object?>)args[3]!);
                    Events.Add("audit");
                    return null;
                },
            });
            var sync = InterfaceStub.Of<IHelpdeskTurnWriter>(new()
            {
                [nameof(IHelpdeskTurnWriter.SendAsync)] = _ =>
                {
                    Assert.True(Unit.InTransaction);
                    Events.Add("sync");
                    return Task.CompletedTask;
                },
            });
            var guard = new HelpdeskSubmissionGuard(accounts, users, this, this, services.TimeProvider);
            Service = new(Actor.Guard, guard, this, Uploads(), sync, idempotency, [new OrganizationUserScreenSource()],
                Unit, services.Validator, services.TimeProvider, services.Logger, audit);
        }

        private HelpdeskCaptureWriter Uploads()
        {
            var storage = InterfaceStub.Of<IFileStorageStatus>(new() { ["get_IsConfigured"] = _ => Storage });
            var intake = InterfaceStub.Of<IFileIntake>(new()
            {
                [nameof(IFileIntake.IntakeAsync)] = args =>
                {
                    Assert.False(Unit.InTransaction);
                    Events.Add("intake");
                    DeclaredDigest = ((DeclaredFile)args[2]!).Sha256;
                    if (ExpectedDigest is not null && ExpectedDigest != DeclaredDigest)
                        return Task.FromResult(FileIntakeResult.Rejected(FileIntakeRejection.HashMismatch));
                    return Task.FromResult(FileIntakeResult.Accepted(new VerifiedFile((string)args[0]!, "key", "preview",
                        "prueba.png", "image/png", 50, ExpectedDigest ?? new string('a', 64), 20, 20, Actor.TenantId)));
                },
                [nameof(IFileIntake.DiscardAsync)] = _ =>
                {
                    Assert.False(Unit.InTransaction);
                    Events.Add("discard");
                    return Task.CompletedTask;
                },
                [nameof(IFileIntake.ConfirmAsync)] = _ =>
                {
                    Assert.False(Unit.InTransaction);
                    Events.Add("confirm");
                    return Task.CompletedTask;
                },
            });
            var files = new StoredFileWriter(InterfaceStub.Of<IStoredFileRepository>(new()
            {
                [nameof(IStoredFileRepository.Add)] = _ =>
                {
                    Assert.True(Unit.InTransaction);
                    Events.Add("store");
                    return null;
                },
            }),
                new FakeTenantContext { TenantId = Actor.TenantId, TenantKind = TenantKind.Business },
                services.TimeProvider, InterfaceStub.Of<IMessageQueue>(new()));
            var videos = InterfaceStub.Of<IHelpdeskVideoRepository>(new()
            {
                [nameof(IHelpdeskVideoRepository.LimitsAsync)] = _ => Task.FromResult(VideoLimits),
            });
            return new(storage, intake, files, this, videos, this, NullLogger<HelpdeskCaptureWriter>.Instance);
        }

        public Task<Guid?> ConsumeAsync(Guid grantId, FileUploadOwner owner, CancellationToken ct)
        {
            Assert.True(Unit.InTransaction);
            Assert.Equal(new FileUploadOwner(Actor.TenantId, Actor.UserId, Actor.PeriodId, HelpdeskVideoGrant.Use), owner);
            Events.Add("consume");
            OnConsume?.Invoke();
            return Task.FromResult<Guid?>(grantId == GrantId ? VideoId : null);
        }

        public void AddCapture(HelpdeskRequestFile link)
        {
            Assert.True(Unit.InTransaction);
            Events.Add("link");
            if (ExpectedDigest is not null) LinkedPhotos++;
            Links.Add(link);
        }

        public VideoToolStatus VideoTools => VideoToolStatus.Ready;

        public Task<HelpdeskSettingsResponse?> FindAsync(CancellationToken ct)
        {
            OnSettingsRead?.Invoke();
            return Task.FromResult(Settings);
        }

        public Task<DateTime?> FindLimitingRequestAsync(Guid authorId, DateTime afterUtc, int limit, CancellationToken ct)
        {
            Assert.Equal(Actor.UserId, authorId);
            Assert.Equal(NowUtc.AddHours(-1), afterUtc);
            Assert.Equal(Settings?.RequestsPerHour ?? 10, limit);
            Events.Add(Unit.InTransaction ? "quota" : "preflight");
            return Task.FromResult(LimitingRequestUtc);
        }

        public Task LockCredentialAsync(Guid credentialId, CancellationToken ct)
        {
            Assert.True(Unit.InTransaction);
            Assert.Equal(Actor.CredentialId, credentialId);
            Events.Add("credential");
            OnLock?.Invoke();
            return Task.CompletedTask;
        }

        public Task<DateTime?> FindCredentialLimitAsync(Guid credentialId, DateTime afterUtc, int limit, CancellationToken ct)
        {
            Assert.True(Unit.InTransaction);
            Assert.Equal(Actor.CredentialId, credentialId);
            Assert.Equal(NowUtc.AddHours(-1), afterUtc);
            Assert.Equal(Settings?.RequestsPerHour ?? 10, limit);
            Events.Add("quota");
            return Task.FromResult(LimitingRequestUtc);
        }

        public Task<bool> HasReceiptAsync(Guid id, Guid credentialId, CancellationToken ct)
        {
            OnReceiptRead?.Invoke();
            return Task.FromResult(Saved?.Id == id && Saved.CredentialId == credentialId);
        }

        public void Add(HelpdeskRequest request, HelpdeskParticipant? author)
        {
            Assert.True(Unit.InTransaction);
            Events.Add("write");
            Saved = request;
            Author = author;
        }

        public void Dispose() => services.Dispose();
    }
}
