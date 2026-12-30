using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Notifications;
using ArquitecturaBaseMultitenant.Application.Models.Notifications;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Services;
using ArquitecturaBaseMultitenant.Application.UnitTests.TestDoubles;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Infrastructure.Security;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Logging.Abstractions;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.Helpdesk;

/// <summary>H5. Cada pestaña confirma solo lo que recibió. El acuse no cambia el pedido ni el estado de otro participante.</summary>
public sealed class HelpdeskSeenServiceTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Two_tabs_in_reverse_order_do_not_undo_a_read_or_signal_it_twice()
    {
        var fixture = new Fixture();
        var first = fixture.Issue(1);
        var second = fixture.Issue(2);
        Assert.True((await fixture.MarkAsync(2, second)).IsSuccess);
        Assert.True((await fixture.MarkAsync(1, first)).IsSuccess);
        Assert.True((await fixture.MarkAsync(2, second)).IsSuccess);
        Assert.Equal(2, fixture.Participant.SeenRevision);
        Assert.Equal(3, fixture.Unit.Commits);
        Assert.Equal(1, fixture.Signals);
    }

    [Fact]
    public async Task A_missing_second_page_cannot_be_acknowledged_with_the_first_receipt()
    {
        var fixture = new Fixture();
        var first = fixture.Issue(1);
        Assert.Equal(ErrorType.Conflict, (await fixture.MarkAsync(2, first)).Error.Type);
        Assert.Equal(ErrorType.Conflict, (await fixture.MarkAsync(3, fixture.Issue(3))).Error.Type);
        Assert.Equal(0, fixture.Participant.SeenRevision);
        Assert.Equal(0, fixture.Signals);
        Assert.True((await fixture.MarkAsync(1, first)).IsSuccess);
        Assert.Equal(1, fixture.Participant.SeenRevision);
    }

    [Theory]
    [InlineData("other")]
    [InlineData("absent")]
    [InlineData("rejoined")]
    [InlineData("noPermission")]
    [InlineData("disabled")]
    public async Task A_foreign_receipt_or_revocation_while_waiting_never_marks_seen(string loss)
    {
        var fixture = new Fixture();
        var receipt = loss == "other" ? fixture.Service.IssueReceipt(fixture.Id, Guid.CreateVersion7(), fixture.Actor.PeriodId, 1)
            : fixture.Issue(1);
        fixture.Absent = loss == "absent";
        fixture.AfterLock = () =>
        {
            if (loss == "rejoined") fixture.Actor.PeriodId = Guid.CreateVersion7();
            if (loss == "noPermission") fixture.Actor.Granted = [Permissions.Helpdesk.ReadAll];
            if (loss == "disabled") fixture.Actor.Enabled = false;
        };
        var result = await fixture.MarkAsync(1, receipt);
        Assert.Equal(HelpdeskRequestErrors.NotFoundCode, result.Error.Code);
        Assert.Equal(0, fixture.Participant.SeenRevision);
        Assert.Equal(0, fixture.Signals);
        Assert.Equal(0, fixture.Unit.Commits);
    }

    private sealed class Fixture : IHelpdeskNoticeRepository, ILiveNoticeOutbox
    {
        public HelpdeskAccessFixture Actor { get; } = new();
        public FakeUnitOfWork Unit { get; } = new();
        public HelpdeskParticipant Participant { get; }
        public Guid Id => Participant.RequestId;
        public HelpdeskSeenService Service { get; }
        public Action? AfterLock { get; set; }
        public bool Absent { get; set; }
        public int Signals { get; private set; }

        public Fixture()
        {
            var request = HelpdeskRequest.Create(Actor.UserId, Actor.PeriodId, HelpdeskRequestOrigin.Web,
                HelpdeskRequestType.Problem, "Prueba", "Detalle", HelpdeskVisibility.Private, DateTime.UnixEpoch).Value;
            Participant = HelpdeskParticipant.ForAuthor(request);
            var tenant = new FakeTenantContext { TenantId = Actor.TenantId, TenantKind = TenantKind.Business };
            var receipts = new HelpdeskSeenReceiptPolicy(new PayloadProtector(new EphemeralDataProtectionProvider()));
            Service = new(Actor.Guard, tenant, receipts, this, this, Unit, TimeProvider.System,
                NullLogger<HelpdeskSeenService>.Instance);
        }

        public string Issue(long revision) => Service.IssueReceipt(Id, Actor.UserId, Actor.PeriodId, revision);

        public Task<Result> MarkAsync(long revision, string receipt) => Service.MarkAsync(Id, revision, receipt, Ct);

        public Task<HelpdeskSeenRow?> LockAsync(HelpdeskMemberAccess member, Guid requestId, CancellationToken ct)
        {
            Assert.True(Unit.InTransaction);
            Assert.Equal(Id, requestId);
            Assert.Equal(Actor.PeriodId, member.PeriodId);
            AfterLock?.Invoke();
            return Task.FromResult<HelpdeskSeenRow?>(Absent ? null : new(Participant, 2));
        }

        public void Add(LiveNoticeAddress address, LiveNotice notice)
        {
            Assert.True(Unit.InTransaction);
            Assert.Equal(LiveNoticeAddress.User(Actor.UserId), address);
            Assert.Equal(new LiveNotice(LiveNoticeKind.Helpdesk, Id), notice);
            Signals++;
        }
    }
}
