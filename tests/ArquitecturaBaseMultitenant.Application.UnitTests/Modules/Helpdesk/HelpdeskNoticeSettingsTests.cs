using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Validation;
using ArquitecturaBaseMultitenant.Application.UnitTests.TestDoubles;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Domain.Tenancy;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.Helpdesk;

/// <summary>Las preferencias y el silencio se editan con versiones independientes en la organización activa.</summary>
public sealed class HelpdeskNoticeSettingsTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Another_tab_cannot_replace_the_first_save_or_the_mute()
    {
        using var s = new Scene();
        var initial = await s.Service.GetAsync(null, Ct);
        Assert.Equal(0u, initial.Value.Version);
        Assert.Null(initial.Value.MuteVersion);
        var saved = await s.Service.UpdateAsync(new(true, false, true, 0), Ct);
        Assert.True(saved.Value.Reopening);
        Assert.Equal(1u, saved.Value.Version);
        var stale = await s.Service.UpdateAsync(new(false, true, false, 0), Ct);
        Assert.Equal(RequestErrors.ConcurrencyConflictCode, stale.Error.Code);

        var until = s.Now.AddHours(2);
        Assert.True((await s.Service.MuteAsync(s.Id, new(until, 4), Ct)).IsSuccess);
        Assert.Equal(until, (await s.Service.GetAsync(s.Id, Ct)).Value.MutedUntilUtc);
        Assert.True((await s.Service.MuteAsync(s.Id, new(null, 4), Ct)).IsFailure);
        Assert.True((await s.Service.MuteAsync(s.Id, new(null, 5), Ct)).IsSuccess);
        Assert.Null((await s.Service.GetAsync(s.Id, Ct)).Value.MutedUntilUtc);
        Assert.Equal(3, s.Unit.Commits);
    }

    [Theory]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public async Task No_new_opt_in_but_opt_out_still_works(bool phone, bool connected)
    {
        using var s = new Scene();
        s.Row = s.Row with { PhoneVerified = phone, WhatsappAvailable = connected, Reply = true };
        Assert.True((await s.Service.UpdateAsync(new(false, true, false, 0), Ct)).IsFailure);
        Assert.True((await s.Service.UpdateAsync(new(false, false, false, 0), Ct)).IsSuccess);
        Assert.Equal(1, s.Unit.Commits);
    }

    [Theory]
    [InlineData("permission")]
    [InlineData("period")]
    [InlineData("module")]
    [InlineData("suspended")]
    public async Task Losing_access_during_a_read_or_while_waiting_for_the_lock_discloses_nothing(string loss)
    {
        foreach (var operation in new[] { "read", "mute", "choices" })
        {
            using var s = new Scene();
            s.AfterRead = () =>
            {
                if (loss == "permission") s.Actor.Granted = [];
                if (loss == "period") s.Actor.PeriodId = Guid.NewGuid();
                if (loss == "module") s.Actor.Enabled = false;
                if (loss == "suspended") s.Actor.Membership = MemberStatus.Inactive;
            };
            var denied = operation switch
            {
                "read" => (await s.Service.GetAsync(s.Id, Ct)).IsFailure,
                "mute" => (await s.Service.MuteAsync(s.Id, new(null, 4), Ct)).IsFailure,
                _ => (await s.Service.UpdateAsync(new(true, true, true, 0), Ct)).IsFailure
            };
            Assert.True(denied);
            Assert.Equal(0, s.Unit.Commits);
            Assert.Equal(0u, s.Row.Version);
            Assert.Equal(4u, s.Row.MuteVersion);
        }
    }

    [Fact]
    public async Task Nonparticipant_cannot_probe_the_version_and_invalid_changes_do_not_commit()
    {
        using var s = new Scene();
        var foreign = Guid.NewGuid();
        Assert.Equal(HelpdeskRequestErrors.NotFoundCode, (await s.Service.GetAsync(foreign, Ct)).Error.Code);
        Assert.Equal(HelpdeskRequestErrors.NotFoundCode, (await s.Service.MuteAsync(foreign, new(null, 99), Ct)).Error.Code);
        Assert.True((await s.Service.MuteAsync(s.Id, new(s.Now, 4), Ct)).IsFailure);
        Assert.True((await s.Service.MuteAsync(s.Id, new(DateTime.SpecifyKind(s.Now.AddDays(1), DateTimeKind.Unspecified), 4), Ct)).IsFailure);
        Assert.True((await s.Service.UpdateAsync(new(null, false, true, 0), Ct)).IsFailure);
        Assert.Equal(0, s.Unit.Commits);
    }

    private sealed class Scene : IHelpdeskNoticeSettingsRepository, IDisposable
    {
        private readonly ServiceFixture<HelpdeskNoticeSettingsService> fixture =
            new(new UpdateHelpdeskNoticePreferencesRequestValidator(), new MuteHelpdeskRequestValidator());
        public Guid Id { get; } = Guid.NewGuid();
        public FakeUnitOfWork Unit { get; } = new();
        public HelpdeskAccessFixture Actor { get; } = new();
        public DateTime Now => fixture.TimeProvider.GetUtcNow().UtcDateTime;
        public HelpdeskNoticePreferencesResponse Row { get; set; } =
            new(false, false, false, 0, true, true, false, true, null, 4);
        public Action? AfterRead { get; set; }
        public HelpdeskNoticeSettingsService Service =>
            new(Actor.Guard, this, Unit, fixture.Validator, fixture.TimeProvider, fixture.Logger);

        public Task<HelpdeskNoticePreferencesResponse?> ReadAsync(HelpdeskMemberAccess actor, Guid? requestId,
            bool forUpdate, CancellationToken ct)
        {
            Assert.Equal(Actor.UserId, actor.UserId);
            Assert.Equal(Actor.TenantId, actor.TenantId);
            Assert.Equal(Actor.PeriodId, actor.PeriodId);
            Assert.Equal(forUpdate, Unit.InTransaction);
            AfterRead?.Invoke();
            return Task.FromResult<HelpdeskNoticePreferencesResponse?>(requestId is null
                ? Row with { MutedUntilUtc = null, MuteVersion = null } : requestId == Id ? Row : null);
        }

        public IVersioned SetChoices(HelpdeskMemberAccess actor, HelpdeskNoticeChoices choices)
        {
            Assert.True(Unit.InTransaction);
            Row = Row with { Reply = choices.Reply, Resolution = choices.Resolution, Reopening = choices.Reopening, Version = Row.Version + 1 };
            return new Saved(Row.Version);
        }

        public void SetMute(HelpdeskMemberAccess actor, Guid requestId, DateTime? untilUtc)
        {
            Assert.True(Unit.InTransaction);
            Assert.Equal(Id, requestId);
            Row = Row with { MutedUntilUtc = untilUtc, MuteVersion = Row.MuteVersion + 1 };
        }

        private sealed record Saved(uint Version) : IVersioned;
        public void Dispose() => fixture.Dispose();
    }
}
