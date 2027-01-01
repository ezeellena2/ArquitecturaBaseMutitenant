using ArquitecturaBaseMultitenant.Application.Models.Features;
using ArquitecturaBaseMultitenant.Application.Services.Features;
using ArquitecturaBaseMultitenant.Application.UnitTests.TestDoubles;
using ArquitecturaBaseMultitenant.Domain.Features;
using ArquitecturaBaseMultitenant.Domain.Settings;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using Microsoft.Extensions.Time.Testing;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Features;

/// <summary>Reloj controlado, derechos de una organización ficticia y entregas de avisos sin ningún envío.</summary>
public sealed class ModuleDataRetentionPolicyTests
{
    private readonly ModuleDataCycle _cycle = new(Guid.NewGuid(), "widgets", Guid.NewGuid());
    private readonly FeatureDefinition _module = new("widgets", FeatureScope.Business, false);
    private readonly FakeTimeProvider _clock = new();
    private readonly TenantFeatureRow[] _ended;
    private readonly ModuleDataRetentionPolicy _policy;

    public ModuleDataRetentionPolicyTests()
    {
        _policy = new(_clock, new FakeTenantContext { TenantId = _cycle.TenantId, TenantKind = TenantKind.Business });
        _ended = [new("widgets", false, TenantFeatureSource.Manual, null, 1, EndedAtUtc: _clock.GetUtcNow().UtcDateTime)];
    }

    [Theory]
    [InlineData(30, 1, true)]
    [InlineData(365, 30, true)]
    [InlineData(29, 7, false)]
    [InlineData(366, 7, false)]
    [InlineData(90, 0, false)]
    [InlineData(90, 31, false)]
    public void Only_valid_settings_can_begin_a_cycle(int days, int notice, bool valid)
    {
        var state = _policy.Begin(_cycle, _module, _ended, new(days, notice));
        Assert.Equal(valid, state is not null);
        if (state is not null)
            Assert.Equal(state.LostAtUtc.AddDays(days - notice), state.NoticeDueAtUtc);
    }

    [Fact]
    public void Outage_another_active_grant_and_unknown_loss_never_start_retention()
    {
        var settings = ModuleRetentionPeriods.Default;
        var now = _clock.GetUtcNow().UtcDateTime;
        var live = new TenantFeatureRow("widgets", true, TenantFeatureSource.Approved, now.AddDays(1), 1);
        Assert.Null(_policy.Begin(_cycle with { TenantId = Guid.NewGuid() }, _module, _ended, settings));
        Assert.Null(_policy.Begin(_cycle, _module, [live], settings));
        Assert.Null(_policy.Begin(_cycle, _module, [.. _ended, live], settings));
        Assert.Null(_policy.Begin(_cycle, _module, [], settings));
        Assert.Null(_policy.Begin(_cycle, _module, [_ended[0] with { EndedAtUtc = null }], settings));
        _clock.Advance(TimeSpan.FromDays(3));
        var state = _policy.Begin(_cycle, _module, [.. _ended, live], settings);
        Assert.Equal(now.AddDays(1), state!.LostAtUtc);
        Assert.Equal(now.AddDays(84), state.NoticeDueAtUtc);
    }

    [Fact]
    public void Missing_acceptance_blocks_and_late_notice_extends_the_original_deadline()
    {
        var state = _policy.Begin(_cycle, _module, _ended, ModuleRetentionPeriods.Default)!;
        Assert.Equal(new ModuleRetentionPeriods(90, 7), state.Periods);
        _clock.Advance(TimeSpan.FromDays(82));
        Assert.Equal(ModuleDataStep.Wait, _policy.Next(state, _cycle, _ended));
        _clock.Advance(TimeSpan.FromDays(1));
        Assert.Equal(ModuleDataStep.Notify, _policy.Next(state, _cycle, _ended));
        _clock.Advance(TimeSpan.FromDays(10));
        Assert.Null(state.PurgeAtUtc);
        Assert.Equal(ModuleDataStep.AlertPlatform, _policy.Next(state with { NoticeImpossible = true }, _cycle, _ended));
        var accepted = state with { NoticeAcceptedAtUtc = _clock.GetUtcNow().UtcDateTime };
        Assert.Equal(state.LostAtUtc.AddDays(100), accepted.PurgeAtUtc);
        _clock.Advance(TimeSpan.FromDays(7) - TimeSpan.FromTicks(1));
        Assert.Equal(ModuleDataStep.Wait, _policy.Next(accepted, _cycle, _ended));
        _clock.Advance(TimeSpan.FromTicks(1));
        Assert.Equal(ModuleDataStep.StartBatch, _policy.Next(accepted, _cycle, _ended));
    }

    [Fact]
    public void Reactivation_cancels_only_before_first_batch_and_another_cycle_cannot_replay_it()
    {
        var state = _policy.Begin(_cycle, _module, _ended, new(30, 30))!;
        Assert.Equal(ModuleDataStep.Notify, _policy.Next(state, _cycle, _ended));
        state = state with { NoticeAcceptedAtUtc = state.LostAtUtc };
        _clock.Advance(TimeSpan.FromDays(30));
        var live = _ended[0] with { Enabled = true, EndedAtUtc = null };
        Assert.Equal(ModuleDataStep.Cancel, _policy.Next(state, _cycle, [live]));
        Assert.Equal(ModuleDataStep.Ignore, _policy.Next(state with { Cancelled = true }, _cycle, _ended));
        Assert.Equal(ModuleDataStep.Ignore, _policy.Next(state, _cycle with { TenantId = Guid.NewGuid() }, _ended));
        Assert.Equal(ModuleDataStep.Ignore, _policy.Next(state, _cycle with { Key = "other" }, _ended));
        Assert.Equal(ModuleDataStep.Ignore, _policy.Next(state, _cycle with { CycleId = Guid.NewGuid() }, _ended));
        Assert.Equal(ModuleDataStep.Ignore, _policy.Next(state, _cycle, [_ended[0] with { EndedAtUtc = _clock.GetUtcNow().UtcDateTime }]));
        Assert.Equal(ModuleDataStep.ContinueBatch, _policy.Next(state with { FirstBatchCommitted = true }, _cycle, _ended));
    }
}
