using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Files;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Identity;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Files;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Services;
using ArquitecturaBaseMultitenant.Application.Services.Files;
using ArquitecturaBaseMultitenant.Application.UnitTests.TestDoubles;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Files;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.Helpdesk;

/// <summary>B24. El manifiesto solo cambia bajo bloqueo. Ensamblar bytes no alcanza para confirmar un video.</summary>
public sealed class HelpdeskVideoUploadTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private readonly HelpdeskAccessFixture actor = new();
    private readonly FakeTimeProvider clock = new();
    private readonly List<string> events = [];
    private readonly FakeUnitOfWork unit;
    private readonly HelpdeskVideoLimits limits = new(100, TimeSpan.FromMinutes(5), 10, TimeSpan.FromMinutes(1));
    private FileUploadGrant grant;
    private FileUploadBlock block;
    private Action? onLock;
    private Action? onReplace;
    private Action? onCommit;
    private Action? onFinish;

    public HelpdeskVideoUploadTests()
    {
        unit = new(events) { OnCommit = () => onCommit?.Invoke() };
        grant = new(Guid.CreateVersion7(), new(actor.TenantId, actor.UserId, actor.PeriodId, HelpdeskVideoUseContributor.Use),
            10, FileMediaTypes.VideoMp4, clock.GetUtcNow().UtcDateTime.AddMinutes(1));
        block = new(grant.GrantId, 0, 10, "original");
    }

    [Fact]
    public void Client_limits_match_the_grant_and_are_hidden_without_a_working_destination()
    {
        Assert.Null(HelpdeskVideoLimitsResponse.From(limits, available: false));
        Assert.Null(HelpdeskVideoLimitsResponse.From(null, available: true));
        Assert.Null(HelpdeskVideoLimitsResponse.From(limits with { GrantsPerHour = 0 }, available: true));
        var enabled = HelpdeskVideoLimitsResponse.From(limits, available: true);
        Assert.NotNull(enabled);
        Assert.Equal(limits.MaxBytes, enabled.MaxBytes);
        Assert.Equal(300, enabled.MaxDurationSeconds);
        Assert.Equal(FileMediaTypes.VideoMp4, Assert.Single(enabled.MediaTypes));
        var large = grant with { ByteLength = 4 * 1024 * 1024 + 1 };
        Assert.Equal(large.BlockLength(0), enabled.BlockBytes);
        Assert.Equal(1, large.BlockLength(1));
    }

    [Theory]
    [InlineData("expired")]
    [InlineData("period")]
    [InlineData("permission")]
    [InlineData("other")]
    [InlineData("active")]
    public async Task A_block_is_not_registered_if_the_grant_changes_while_waiting(string state)
    {
        onLock = () => Change(state);
        await using var stream = new MemoryStream(new byte[10]);
        var result = await Service().UploadAsync(grant.GrantId, 0, stream, Ct);
        Assert.Equal(state == "active", result.IsSuccess);
        Assert.Equal(state == "active" ? ["stage", "lock", "block", "commit"] : new[] { "stage", "lock" }, events);
    }

    [Theory]
    [InlineData("expired")]
    [InlineData("period")]
    [InlineData("permission")]
    public async Task Expiration_or_lost_access_during_the_manifest_read_rolls_back_the_replacement(string state)
    {
        onReplace = () => Change(state);
        await using var stream = new MemoryStream(new byte[10]);
        var result = await Service().UploadAsync(grant.GrantId, 0, stream, Ct);
        Assert.True(result.IsFailure);
        Assert.Equal(["stage", "lock", "block"], events);
        Assert.Equal(1, unit.Rollbacks);
        Assert.Equal(0, unit.Commits);
    }

    [Theory]
    [InlineData("expired")]
    [InlineData("period")]
    [InlineData("permission")]
    [InlineData("other")]
    [InlineData("replaced")]
    public async Task A_changed_part_or_lost_access_discards_the_private_output(string state)
    {
        onLock = () => Change(state);
        var result = await Service().CompleteAsync(grant.GrantId, Ct);
        Assert.True(result.IsFailure);
        Assert.Equal(["assemble", "lock", "discard"], events);
        Assert.Equal(1, unit.Rollbacks);
    }

    [Fact]
    public async Task Lost_acknowledgement_reuses_the_completed_file_without_assembling_twice()
    {
        var service = Service();
        var saved = await service.CompleteAsync(grant.GrantId, Ct);
        Assert.True(saved.IsSuccess && saved.Value.Completed);
        clock.Advance(TimeSpan.FromHours(1));
        var replay = await service.CompleteAsync(grant.GrantId, Ct);
        Assert.True(replay.IsSuccess);
        Assert.Equal(saved.Value, replay.Value);
        Assert.Equal(["assemble", "lock", "file", "link", "commit", "confirm"], events);
        actor.PeriodId = Guid.CreateVersion7();
        Assert.True((await service.CompleteAsync(grant.GrantId, Ct)).IsFailure);
        Assert.Single(events, e => e == "link");
    }

    [Fact]
    public async Task A_concurrent_completion_returns_the_winner_and_discards_the_unused_output()
    {
        onLock = () => grant = grant with { CompletedFileId = Guid.CreateVersion7() };
        var saved = await Service().CompleteAsync(grant.GrantId, Ct);
        Assert.True(saved.IsSuccess && saved.Value.Completed);
        Assert.Equal(["assemble", "lock", "commit", "discard"], events);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Revocation_after_commit_keeps_the_file_but_withholds_the_receipt(bool duringJournal)
    {
        if (duringJournal) onFinish = () => actor.Granted = [];
        else onCommit = () => actor.Granted = [];
        var saved = await Service().CompleteAsync(grant.GrantId, Ct);
        Assert.True(saved.IsFailure);
        Assert.Equal(["assemble", "lock", "file", "link", "commit", "confirm"], events);
    }

    [Fact]
    public async Task An_uncertain_commit_leaves_the_storage_journal_in_charge()
    {
        unit.CommitFailure = new InvalidOperationException("simulated");
        await Assert.ThrowsAsync<InvalidOperationException>(() => Service().CompleteAsync(grant.GrantId, Ct));
        Assert.Equal(["assemble", "lock", "file", "link", "commit"], events);
    }

    private void Change(string state)
    {
        switch (state)
        {
            case "period": actor.PeriodId = Guid.CreateVersion7(); break;
            case "expired": clock.Advance(limits.Lifetime); break;
            case "permission": actor.Granted = [Permissions.Helpdesk.ReadAll]; break;
            case "other": grant = grant with { Owner = grant.Owner with { TenantId = Guid.CreateVersion7() } }; break;
            case "replaced": block = block with { StorageKey = "other" }; break;
        }
    }

    private HelpdeskVideoUploadService Service()
    {
        var repo = InterfaceStub.Of<IHelpdeskVideoRepository>(new()
        {
            [nameof(IHelpdeskVideoRepository.FindAsync)] = _ => Task.FromResult(grant),
            [nameof(IHelpdeskVideoRepository.LimitsAsync)] = _ => Task.FromResult(limits),
            [nameof(IHelpdeskVideoRepository.BlocksAsync)] = _ =>
                Task.FromResult<IReadOnlyList<FileUploadBlock>>([block]),
        });
        var manifest = InterfaceStub.Of<IHelpdeskVideoManifestRepository>(new()
        {
            [nameof(IHelpdeskVideoManifestRepository.ReplaceAsync)] = args =>
            {
                Assert.True(unit.InTransaction);
                Assert.Equal(block with { StorageKey = "new" }, args[0]);
                events.Add("block");
                onReplace?.Invoke();
                return Task.CompletedTask;
            },
            [nameof(IHelpdeskVideoManifestRepository.Complete)] = args =>
            {
                Assert.True(unit.InTransaction);
                Assert.Equal(grant.GrantId, args[0]);
                grant = grant with { CompletedFileId = Assert.IsType<Guid>(args[1]) };
                events.Add("link");
                return null;
            },
        });
        var requests = InterfaceStub.Of<IHelpdeskRequestRepository>([]);
        var files = Files();
        var access = actor.Guard;
        var upload = new HelpdeskVideoUploadGuard(access, repo, Grants(), Assembler(), clock);
        return new(access, Submission(requests), repo, manifest, upload, files,
            new HelpdeskCaptureWriter(InterfaceStub.Of<IFileStorageStatus>([]), Intake(), files, requests, repo,
                InterfaceStub.Of<IHelpdeskVideoAttachmentRepository>([]),
                NullLogger<HelpdeskCaptureWriter>.Instance), unit, clock, NullLogger<HelpdeskVideoUploadService>.Instance);
    }

    private HelpdeskSubmissionGuard Submission(IHelpdeskRequestRepository requests)
    {
        var accounts = InterfaceStub.Of<ILoginMethodRepository>(new()
        {
            [nameof(ILoginMethodRepository.LockUserAsync)] = _ =>
            {
                Assert.True(unit.InTransaction);
                events.Add("lock");
                onLock?.Invoke();
                return Task.CompletedTask;
            },
        });
        var users = InterfaceStub.Of<IUserStatusReader>(new()
        {
            [nameof(IUserStatusReader.LockDeletionStatesAsync)] = _ =>
                Task.FromResult(Result.Success<IReadOnlyList<UserDeletionStateRow>>([new(actor.UserId, false)])),
        });
        return new(accounts, users, InterfaceStub.Of<IHelpdeskSettingsReader>([]), requests, clock);
    }

    private IFileUploadGrants Grants() => InterfaceStub.Of<IFileUploadGrants>(new()
    {
        [nameof(IFileUploadGrants.StageAsync)] = _ =>
        {
            Assert.False(unit.InTransaction);
            events.Add("stage");
            return Task.FromResult(block with { StorageKey = "new" });
        },
    });

    private IVideoAssembler Assembler() => InterfaceStub.Of<IVideoAssembler>(new()
    {
        [nameof(IVideoAssembler.PrepareAsync)] = _ =>
        {
            Assert.False(unit.InTransaction);
            events.Add("assemble");
            return Task.FromResult(new VerifiedFile(grant.Owner.Use, "sanitized", null, "video.mp4",
                grant.MediaType, 8, new string('a', 64), null, null, actor.TenantId));
        },
    });

    private IFileIntake Intake() => InterfaceStub.Of<IFileIntake>(new()
    {
        [nameof(IFileIntake.ConfirmAsync)] = _ => Finish("confirm"),
        [nameof(IFileIntake.DiscardAsync)] = _ => Finish("discard"),
    });

    private Task Finish(string operation)
    {
        Assert.False(unit.InTransaction);
        events.Add(operation);
        onFinish?.Invoke();
        return Task.CompletedTask;
    }

    private StoredFileWriter Files()
    {
        var repo = InterfaceStub.Of<IStoredFileRepository>(new()
        {
            [nameof(IStoredFileRepository.Add)] = args =>
            {
                Assert.True(unit.InTransaction);
                Assert.Equal("sanitized", Assert.IsType<StoredFile>(args[0]).StorageKey);
                events.Add("file");
                return null;
            },
        });
        return new(repo, new FakeTenantContext { TenantId = actor.TenantId, TenantKind = TenantKind.Business },
            clock, InterfaceStub.Of<IMessageQueue>([]));
    }
}
