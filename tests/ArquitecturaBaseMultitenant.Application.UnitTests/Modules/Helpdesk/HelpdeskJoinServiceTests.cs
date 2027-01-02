using System.Globalization;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Idempotency;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Configuration;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Resources;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Validation;
using ArquitecturaBaseMultitenant.Application.UnitTests.TestDoubles;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.Extensions.Options;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.Helpdesk;

/// <summary>La adhesión toma la revisión presente y solo autoriza al período que la pidió.</summary>
public sealed class HelpdeskJoinServiceTests : IDisposable
{
    private const uint Version = 42;
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private readonly ServiceFixture<HelpdeskJoinService> services = new(new HelpdeskJoinRequestValidator());
    private readonly HelpdeskAccessFixture actor = new();
    private readonly List<string> events = [];
    private readonly FakeUnitOfWork unit;
    private readonly HelpdeskJoinService service;
    private readonly HelpdeskOptions deployment = new() { JoinWritesEnabled = true };
    private readonly HelpdeskRequest row;
    private HelpdeskMessage? message;
    private HelpdeskParticipant? follower;
    private bool participates;
    private Action? onLock;
    private Action? onRead;
    private Action? onDelivery;

    public HelpdeskJoinServiceTests()
    {
        var now = services.TimeProvider.GetUtcNow().UtcDateTime;
        row = HelpdeskRequest.Create(actor.UserId, Guid.CreateVersion7(), HelpdeskRequestOrigin.Web,
            HelpdeskRequestType.Problem, "Prueba", "Descripción", HelpdeskVisibility.Shared, now.AddDays(-1)).Value;
        // Simula las dos columnas que EF carga de la fila bloqueada. El autor es la cuenta en un período anterior.
        typeof(HelpdeskRequest).GetProperty(nameof(HelpdeskRequest.TenantId))!.SetValue(row, actor.TenantId);
        typeof(HelpdeskRequest).GetProperty(nameof(HelpdeskRequest.Version))!.SetValue(row, Version);
        row.RecordFact(HelpdeskFactKind.Reply, "comment:1", now.AddHours(-1));
        unit = new FakeUnitOfWork(events);
        var requests = InterfaceStub.Of<IHelpdeskSyncRepository>(new()
        {
            [nameof(IHelpdeskSyncRepository.LockAsync)] = args =>
            {
                Assert.True(unit.InTransaction);
                Assert.Equal(row.Id, args[0]);
                events.Add("lock");
                onLock?.Invoke();
                return Task.FromResult<HelpdeskRequest?>(row);
            },
        });
        var reader = InterfaceStub.Of<IHelpdeskRequestReader>(new()
        {
            [nameof(IHelpdeskRequestReader.ConversationAsync)] = _ =>
            {
                Assert.True(unit.InTransaction);
                onRead?.Invoke();
                return Task.FromResult<HelpdeskConversationStateRow?>(new(row.GetScope(), row.Type, row.Version,
                    row.DeliveryState, row.JiraId is not null, participates, false, null, null, row.ClosedAtUtc));
            },
            [nameof(IHelpdeskRequestReader.FindScopeAsync)] = args =>
            {
                Assert.Equal(1, unit.Commits);
                Assert.Equal(actor.PeriodId, Assert.IsType<HelpdeskMemberAccess>(args[2]).PeriodId);
                onDelivery?.Invoke();
                return Task.FromResult<HelpdeskRequestAccessRow?>(new(row.GetScope(), follower is not null));
            },
        });
        var binding = InterfaceStub.Of<IDurableIdempotencyWriter>(new()
        {
            [nameof(IDurableIdempotencyWriter.Bind)] = args =>
            {
                Assert.True(unit.InTransaction);
                Assert.Equal(HelpdeskMessageIdempotencyContributor.ReferenceKind, args[0]);
                Assert.Equal(message!.Id, args[1]);
                events.Add("bind");
                return null;
            },
        });
        var turns = InterfaceStub.Of<IHelpdeskTurnWriter>(new()
        {
            [nameof(IHelpdeskTurnWriter.SendAsync)] = _ =>
            {
                Assert.True(unit.InTransaction);
                events.Add("turn");
                return Task.CompletedTask;
            },
        });
        service = new(actor.Guard, requests, reader, Messages(), turns, binding, services.Validator,
            unit, services.TimeProvider, services.Logger, Options.Create(deployment),
            new(InterfaceStub.Of<IExecutionActorContext>(new() { ["get_Actor"] = _ => null }), InterfaceStub.Of<IAuditLog>(new())));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_new_period_can_follow_without_inheriting_notices_and_the_entire_note_fits(bool includeNote)
    {
        var note = includeNote ? new string('a', 4000) : null;
        var previousActivity = row.LastChangedAtUtc;
        var result = await service.JoinAsync(row.Id, new(note, Version), Ct);
        Assert.True(result.IsSuccess);
        Assert.Equal(previousActivity, row.LastChangedAtUtc);
        Assert.Equal(["lock", "follow", "message", "bind", "turn", "commit"], events);
        Assert.Equal(actor.UserId, follower!.UserId);
        Assert.Equal(actor.PeriodId, follower.PeriodId);
        Assert.Equal(row.Id, follower.RequestId);
        Assert.Equal(row.ConversationRevision, follower.SeenRevision);
        Assert.Equal(row.Id, message!.RequestId);
        Assert.Equal(actor.UserId, message.AuthorId);
        Assert.Equal(actor.PeriodId, message.AuthorPeriodId);
        Assert.Equal(message.Id, result.Value.Id);
        Assert.Equal(HelpdeskDeliveryState.Pending, result.Value.DeliveryState);
        var prefix = HelpdeskTexts.Get("Helpdesk.Joined", CultureInfo.CurrentUICulture);
        Assert.False(string.IsNullOrWhiteSpace(prefix));
        Assert.Equal(includeNote ? $"{prefix}\n{note}" : prefix, message.Text);
        Assert.Equal(message.Text, result.Value.Text);
    }

    [Fact]
    public async Task A_reader_only_release_rejects_the_direct_call_without_binding_or_scheduling()
    {
        deployment.JoinWritesEnabled = false;
        Assert.Equal(RequestErrors.ConcurrencyConflict, (await JoinAsync()).Error);
        Assert.Equal(["lock"], events);
        Assert.Null(follower);
        Assert.Null(message);
        Assert.Equal(0, unit.Commits);
        Assert.Equal(1, unit.Rollbacks);
    }

    [Fact]
    public async Task Invalid_input_never_locks_the_request()
    {
        foreach (var invalid in new[] { new HelpdeskJoinRequest(null, null), new(new string('a', 4001), Version) })
            Assert.Equal(ErrorType.Validation, (await service.JoinAsync(row.Id, invalid, Ct)).Error.Type);
        Assert.Equal(0, unit.Transactions);
    }

    [Fact]
    public async Task Neither_read_all_on_its_own_nor_an_integration_can_speak_for_a_member()
    {
        actor.Granted = [Permissions.Helpdesk.ReadAll];
        Assert.Equal(ErrorType.Forbidden, (await JoinAsync()).Error.Type);
        actor.Granted = [Permissions.Helpdesk.Request];
        actor.CredentialId = Guid.CreateVersion7();
        Assert.Equal(ErrorType.Forbidden, (await JoinAsync()).Error.Type);
        Assert.Empty(events);
    }

    [Fact]
    public async Task Revocation_while_checking_participation_prevents_both_writes()
    {
        onRead = () => actor.Granted = [Permissions.Helpdesk.ReadAll];
        Assert.Equal(ErrorType.Forbidden, (await JoinAsync()).Error.Type);
        Assert.Equal(["lock"], events);
        Assert.Equal(1, unit.Rollbacks);
    }

    [Fact]
    public async Task Returning_in_another_period_cannot_reuse_the_previous_click()
    {
        onLock = () => actor.PeriodId = Guid.CreateVersion7();
        Assert.Equal(HelpdeskRequestErrors.NotFound, (await JoinAsync()).Error);
        Assert.Equal(["lock"], events);
    }

    [Fact]
    public async Task Revocation_while_rereading_after_commit_withholds_the_receipt()
    {
        onDelivery = () => actor.Granted = [Permissions.Helpdesk.ReadAll];
        Assert.True((await JoinAsync()).IsFailure);
        Assert.Equal(1, unit.Commits);
    }

    [Fact]
    public async Task A_second_click_a_stale_version_and_a_closure_leave_no_message()
    {
        participates = true;
        Assert.Equal(RequestErrors.ConcurrencyConflict, (await JoinAsync()).Error);
        participates = false;
        Assert.Equal(RequestErrors.ConcurrencyConflict, (await service.JoinAsync(row.Id, new(null, Version - 1), Ct)).Error);
        var now = services.TimeProvider.GetUtcNow().UtcDateTime;
        Assert.True(row.LinkTicket("42", "SOP-42", now));
        Assert.True(row.ApplyStatus(HelpdeskRequestStatus.Resolved, now));
        var closed = row.ClosedAtUtc;
        Assert.NotNull(closed);
        Assert.Equal(RequestErrors.ConcurrencyConflict, (await JoinAsync()).Error);
        Assert.Equal(closed, row.ClosedAtUtc);
        Assert.Equal(["lock", "lock", "lock"], events);
        Assert.Equal(3, unit.Rollbacks);
    }

    private Task<Result<HelpdeskMessageResponse>> JoinAsync() => service.JoinAsync(row.Id, new(null, Version), Ct);

    private IHelpdeskMessageRepository Messages() => InterfaceStub.Of<IHelpdeskMessageRepository>(new()
    {
        [nameof(IHelpdeskMessageRepository.AddParticipant)] = args =>
        {
            Assert.True(unit.InTransaction);
            follower = Assert.IsType<HelpdeskParticipant>(args[0]);
            events.Add("follow");
            return null;
        },
        [nameof(IHelpdeskMessageRepository.Add)] = args =>
        {
            Assert.True(unit.InTransaction);
            message = Assert.IsType<HelpdeskMessage>(args[0]);
            events.Add("message");
            return null;
        },
    });

    public void Dispose() => services.Dispose();
}
