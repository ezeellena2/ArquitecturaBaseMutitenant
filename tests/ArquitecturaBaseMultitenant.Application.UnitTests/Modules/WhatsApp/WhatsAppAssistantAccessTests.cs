using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Conversations;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;
using ArquitecturaBaseMultitenant.Application.UnitTests.TestDoubles;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using Microsoft.Extensions.Time.Testing;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.WhatsApp;

public sealed class WhatsAppAssistantAccessTests
{
    private readonly FakeTimeProvider _clock = new();
    private readonly FakeTenantContext _tenant = new() { TenantKind = TenantKind.Business, TenantId = Guid.NewGuid() };
    private readonly Current _current = new();
    private readonly WhatsAppAssistantGrant _grant;
    private readonly WhatsAppAssistantAccessGuard _guard;
    private readonly IFeatureService _features;
    private bool _enabled = true;

    public WhatsAppAssistantAccessTests()
    {
        _grant = new(_tenant.RequiredTenantId, Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
            _clock.GetUtcNow().UtcDateTime);
        _current.Row = new(_grant, false, false);
        _features = InterfaceStub.Of<IFeatureService>(new()
        {
            ["IsEnabledAsync"] = args => Task.FromResult(_enabled && args[0] is "whatsapp"),
        });
        _guard = new(_tenant, _current, [_current], _features, _clock);
    }

    [Fact]
    public async Task Disabling_WhatsApp_before_delivery_denies_the_grant_before_loading_the_chat()
    {
        var original = Assert.IsType<WhatsAppAssistantAccessRow>(await CheckAsync());
        _enabled = false;
        Assert.Null(await CheckAsync(original.Grant));
        Assert.Equal(1, _current.Reads);
    }

    [Fact]
    public async Task An_unclassified_space_never_authorizes_a_read()
    {
        _tenant.TenantKind = null;
        Assert.Null(await CheckAsync());
        Assert.Equal(0, _current.Reads);
    }

    [Fact]
    public async Task Each_delivery_reads_the_current_permission_and_the_phone_mode_again()
    {
        var first = Assert.IsType<WhatsAppAssistantAccessRow>(await CheckAsync());
        Assert.False(first.Coexistence);
        _current.Row = first with { Coexistence = true };
        Assert.True((await CheckAsync(first.Grant))?.Coexistence);
        _current.CanUse = false;
        Assert.Null(await CheckAsync(first.Grant));
        _current.CanUse = true;
        _current.Row = first with { TakenOrRequested = true };
        Assert.Null(await CheckAsync(first.Grant));
        _current.Row = null;
        Assert.Null(await CheckAsync(first.Grant));
        Assert.Equal(_grant.UserId, _current.LastUser);
    }

    [Fact]
    public async Task A_new_grant_never_resumes_the_previous_attempt_even_for_the_same_user_and_number()
    {
        var original = Assert.IsType<WhatsAppAssistantAccessRow>(await CheckAsync());
        _clock.Advance(TimeSpan.FromMinutes(1));
        foreach (var changed in new[]
        {
            _grant with { TenantId = Guid.NewGuid() }, _grant with { ChatId = Guid.NewGuid() },
            _grant with { UserId = Guid.NewGuid() }, _grant with { PhoneId = Guid.NewGuid() },
            _grant with { PeriodId = Guid.NewGuid() }, _grant with { AllowedAtUtc = _clock.GetUtcNow().UtcDateTime },
        })
        {
            _current.Row = original with { Grant = changed };
            Assert.Null(await CheckAsync(original.Grant));
        }
        Assert.NotNull(await CheckAsync());
    }

    [Fact]
    public async Task The_contact_does_not_grant_access_to_a_different_actor_or_space_or_an_absent_module()
    {
        var ct = TestContext.Current.CancellationToken;
        Assert.NotNull(await CheckAsync());
        Assert.Null(await _guard.CheckAsync(_grant.ChatId, Guid.NewGuid(), null, ct));
        Assert.Null(await _guard.CheckAsync(Guid.NewGuid(), _grant.UserId, null, ct));
        var removed = new WhatsAppAssistantAccessGuard(_tenant, _current, [], _features, _clock);
        Assert.Null(await removed.CheckAsync(_grant.ChatId, _grant.UserId, null, ct));
        _tenant.TenantKind = TenantKind.Personal;
        Assert.Null(await CheckAsync());
        _tenant.TenantKind = TenantKind.Business;
        _tenant.TenantId = Guid.NewGuid();
        Assert.Null(await CheckAsync());
    }

    [Fact]
    public void Only_an_inbound_question_strictly_less_than_an_hour_old_can_resume()
    {
        var sent = _clock.GetUtcNow().UtcDateTime;
        Assert.Null(_guard.PendingQuestion(null));
        Assert.Null(_guard.PendingQuestion(sent.AddTicks(1)));
        Assert.Equal(sent, _guard.PendingQuestion(sent));
        _clock.Advance(TimeSpan.FromHours(1) - TimeSpan.FromTicks(1));
        Assert.Equal(sent, _guard.PendingQuestion(sent));
        _clock.Advance(TimeSpan.FromTicks(1));
        Assert.Null(_guard.PendingQuestion(sent));
    }

    private Task<WhatsAppAssistantAccessRow?> CheckAsync(WhatsAppAssistantGrant? expected = null) =>
        _guard.CheckAsync(_grant.ChatId, _grant.UserId, expected, TestContext.Current.CancellationToken);

    private sealed class Current : IWhatsAppAssistantAccessReader, IEmployeeAssistantAccess
    {
        internal WhatsAppAssistantAccessRow? Row { get; set; }
        internal bool CanUse { get; set; } = true;
        internal Guid? LastUser { get; private set; }
        internal int Reads { get; private set; }
        public Task<WhatsAppAssistantAccessRow?> FindAsync(Guid chatId, CancellationToken ct)
        {
            Reads++;
            return Task.FromResult(Row);
        }
        public Task<bool> CanUseAsync(Guid userId, CancellationToken ct)
        {
            LastUser = userId;
            return Task.FromResult(CanUse);
        }
    }
}
