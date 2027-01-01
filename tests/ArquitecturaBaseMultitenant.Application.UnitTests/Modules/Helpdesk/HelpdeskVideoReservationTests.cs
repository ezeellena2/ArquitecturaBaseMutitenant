using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Files;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Idempotency;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Identity;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Files;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Services;
using ArquitecturaBaseMultitenant.Application.UnitTests.TestDoubles;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.Helpdesk;

/// <summary>Dos instancias leen la misma reserva bajo el bloqueo de cuenta. El doble no acredita exclusión en PostgreSQL.</summary>
public sealed class HelpdeskVideoReservationTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private readonly HelpdeskAccessFixture actor = new();
    private readonly FakeTimeProvider clock = new();
    private readonly Dictionary<Guid, FileUploadGrant> rows = [];
    private readonly Dictionary<Guid, Guid> successors = [];
    private readonly List<Guid> receipts = [];
    private readonly HelpdeskVideoLimits limits = new(12, TimeSpan.FromMinutes(5), 2, TimeSpan.FromMinutes(1));
    private bool full;
    private Action? onLock;
    private Action? onRead;
    private Action? afterCommit;

    [Fact]
    public async Task Repeated_renewal_under_lock_binds_one_successor_and_replays_without_spending_the_last_slot()
    {
        var first = await Service().ReserveAsync(12, FileMediaTypes.VideoMp4, null, Ct);
        Assert.True(first.IsSuccess);
        var old = first.Value.Value.GrantId;
        clock.Advance(limits.Lifetime);
        var next = await Service().ReserveAsync(12, FileMediaTypes.VideoMp4, old, Ct);
        Assert.True(next.IsSuccess);
        var current = next.Value.Value.GrantId;
        Assert.NotEqual(old, current);
        full = true;
        var retry = await Service().ReserveAsync(12, FileMediaTypes.VideoMp4, old, Ct);
        Assert.True(retry.IsSuccess);
        Assert.Equal(next.Value, retry.Value);
        Assert.Equal([old, current, current], receipts);
        Assert.Equal(2, rows.Count);
        var replay = await Contributor().ReplayAsync(current, Ct);
        Assert.Equal(next.Value, replay.Value);
        Assert.Equal(3, receipts.Count);
        var denied = await Service().ReserveAsync(12, FileMediaTypes.VideoMp4, null, Ct);
        Assert.Equal(HelpdeskRequestErrors.HourlyLimitReachedCode, denied.Error.Code);
    }

    [Fact]
    public async Task A_complete_upload_survives_a_lost_response_but_not_a_new_membership()
    {
        var first = await Service().ReserveAsync(9, FileMediaTypes.VideoMp4, null, Ct);
        var id = first.Value.Value.GrantId;
        rows[id] = rows[id] with { CompletedFileId = Guid.CreateVersion7() };
        full = true;
        clock.Advance(limits.Lifetime);
        var recovered = await Service().ReserveAsync(9, FileMediaTypes.VideoMp4, id, Ct);
        Assert.True(recovered.Value.Value.Completed);
        Assert.Equal(id, recovered.Value.Value.GrantId);
        actor.PeriodId = Guid.CreateVersion7();
        Assert.True((await Service().ReserveAsync(9, FileMediaTypes.VideoMp4, id, Ct)).IsFailure);
        Assert.True((await Contributor().ReplayAsync(id, Ct)).IsFailure);
        Assert.Single(rows);
        Assert.Equal(2, receipts.Count);
    }

    [Fact]
    public async Task Invalid_size_type_reference_and_lost_permission_never_bind_a_receipt()
    {
        Assert.True((await Service().ReserveAsync(13, FileMediaTypes.VideoMp4, null, Ct)).IsFailure);
        Assert.True((await Service().ReserveAsync(0, FileMediaTypes.VideoMp4, null, Ct)).IsFailure);
        Assert.True((await Service().ReserveAsync(8, FileMediaTypes.Png, null, Ct)).IsFailure);
        Assert.True((await Service().ReserveAsync(8, FileMediaTypes.VideoMp4, Guid.CreateVersion7(), Ct)).IsFailure);
        onLock = () => actor.Granted = [Permissions.Helpdesk.ReadAll];
        Assert.True((await Service().ReserveAsync(8, FileMediaTypes.VideoMp4, null, Ct)).IsFailure);
        Assert.Empty(rows);
        Assert.Empty(receipts);
    }

    [Fact]
    public async Task Losing_permission_after_commit_or_during_recovery_hides_the_receipt()
    {
        afterCommit = () => actor.Granted = [];
        var result = await Service().ReserveAsync(8, FileMediaTypes.VideoMp4, null, Ct);
        Assert.True(result.IsFailure);
        var id = Assert.Single(receipts);
        actor.Granted = [Permissions.Helpdesk.Request];
        onRead = () => actor.PeriodId = Guid.CreateVersion7();
        Assert.True((await Contributor().ReplayAsync(id, Ct)).IsFailure);
        Assert.Single(rows);
    }

    [Fact]
    public async Task Two_renewals_entering_together_share_the_successor_after_the_first_commit()
    {
        var original = await Service().ReserveAsync(12, FileMediaTypes.VideoMp4, null, Ct);
        var id = original.Value.Value.GrantId;
        clock.Advance(limits.Lifetime);
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var committed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        afterCommit = () => committed.TrySetResult();
        var first = Service(() => entered.Task.WaitAsync(Ct)).ReserveAsync(12, FileMediaTypes.VideoMp4, id, Ct);
        var second = Service(() =>
        {
            entered.SetResult();
            return committed.Task.WaitAsync(Ct);
        }).ReserveAsync(12, FileMediaTypes.VideoMp4, id, Ct);
        var results = await Task.WhenAll(first, second);
        Assert.All(results, result => Assert.True(result.IsSuccess));
        Assert.Equal(results[0].Value, results[1].Value);
        Assert.Single(successors);
        Assert.Equal(2, rows.Count);
        Assert.Equal(3, receipts.Count);
    }

    private HelpdeskVideoIdempotencyContributor Contributor() =>
        new(actor.Guard, InterfaceStub.Of<IHelpdeskVideoRepository>(new()
        {
            [nameof(IHelpdeskVideoRepository.FindAsync)] = args =>
            {
                Assert.False((bool)args[1]!);
                onRead?.Invoke();
                return Task.FromResult(rows.GetValueOrDefault((Guid)args[0]!));
            },
        }));

    private HelpdeskVideoReservationService Service(Func<Task>? waitForLock = null)
    {
        var unit = new FakeUnitOfWork { OnCommit = afterCommit };
        var locked = false;
        var accounts = InterfaceStub.Of<ILoginMethodRepository>(new()
        {
            [nameof(ILoginMethodRepository.LockUserAsync)] = args =>
            {
                Assert.True(unit.InTransaction);
                Assert.Equal(actor.UserId, args[0]);
                locked = true;
                onLock?.Invoke();
                return waitForLock?.Invoke() ?? Task.CompletedTask;
            },
        });
        var users = InterfaceStub.Of<IUserStatusReader>(new()
        {
            [nameof(IUserStatusReader.LockDeletionStatesAsync)] = _ =>
                Task.FromResult(Result.Success<IReadOnlyList<UserDeletionStateRow>>([new(actor.UserId, false)])),
        });
        var guard = new HelpdeskSubmissionGuard(accounts, users, InterfaceStub.Of<IHelpdeskSettingsReader>([]),
            InterfaceStub.Of<IHelpdeskRequestRepository>([]), clock);
        var repository = InterfaceStub.Of<IHelpdeskVideoRepository>(new()
        {
            [nameof(IHelpdeskVideoRepository.LimitsAsync)] = _ => Task.FromResult(limits),
            [nameof(IHelpdeskVideoRepository.FindAsync)] = args =>
            {
                var id = (Guid)args[0]!;
                onRead?.Invoke();
                if ((bool)args[1]!)
                {
                    Assert.True(locked && unit.InTransaction);
                    id = successors.GetValueOrDefault(id, id);
                }
                return Task.FromResult(rows.GetValueOrDefault(id));
            },
            [nameof(IHelpdeskVideoRepository.FindLimitingGrantAsync)] = args =>
            {
                Assert.True(locked && unit.InTransaction);
                Assert.Equal(actor.UserId, args[0]);
                Assert.Equal(clock.GetUtcNow().UtcDateTime.AddHours(-1), args[1]);
                Assert.Equal(limits.GrantsPerHour, args[2]);
                return Task.FromResult<DateTime?>(full ? clock.GetUtcNow().UtcDateTime : null);
            },
            [nameof(IHelpdeskVideoRepository.Add)] = args =>
            {
                Assert.True(locked && unit.InTransaction);
                var grant = (FileUploadGrant)args[0]!;
                rows.Add(grant.GrantId, grant);
                if (args[1] is Guid previous) successors.Add(previous, grant.GrantId);
                return null;
            },
        });
        var durable = InterfaceStub.Of<IDurableIdempotencyWriter>(new()
        {
            [nameof(IDurableIdempotencyWriter.Bind)] = args =>
            {
                Assert.True(locked && unit.InTransaction);
                Assert.Equal(HelpdeskVideoIdempotencyContributor.ReferenceKind, args[0]);
                receipts.Add((Guid)args[1]!);
                return null;
            },
        });
        var destinations = InterfaceStub.Of<IFileUploadGrants>(new()
        {
            [nameof(IFileUploadGrants.Resolve)] = args => args[1] is FileUploadGrant existing
                && (existing.CompletedFileId.HasValue || existing.ExpiresAtUtc > clock.GetUtcNow().UtcDateTime) ? existing : args[0],
        });
        return new(actor.Guard, guard, repository, destinations, durable, unit, clock,
            NullLogger<HelpdeskVideoReservationService>.Instance);
    }
}
