using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Capabilities;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Messaging;
using ArquitecturaBaseMultitenant.Application.Models.Tenancy;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Services;
using ArquitecturaBaseMultitenant.Application.UnitTests.TestDoubles;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using Microsoft.Extensions.Time.Testing;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.Helpdesk;

/// <summary>La lista central propone organizaciones. Solo el permiso actual y el período local habilitan cada opción.</summary>
public sealed partial class HelpdeskChatRouteResolverTests
{
    private readonly HelpdeskAccessFixture _member = new();
    private readonly FakeTimeProvider _clock = new();
    private readonly Guid _channel = Guid.NewGuid(), _chat = Guid.NewGuid(), _method = Guid.NewGuid();
    private readonly List<Guid> _visited = [];
    private ServiceRequestContactRow Original => new(_chat,
        new(_channel, _member.UserId, _method, _clock.GetUtcNow().UtcDateTime), null);
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Only_the_active_requester_period_survives_and_is_rechecked_on_every_read()
    {
        var reader = Reader(() => Original);
        var account = (await reader.ReadAsync(_channel, _chat, Ct))!.Account;
        Assert.Equal((_member.UserId, _method, Original.Contact.VerifiedAtUtc!.Value, 2),
            (account.UserId, account.MethodId, account.VerifiedAtUtc, account.MaxPhotos));
        Assert.Equal(new HelpdeskChatOrganization(_member.TenantId, _member.PeriodId, "Grupo Delta"),
            Assert.Single(account.Organizations));
        Assert.Equal(_member.TenantId, Assert.Single(_visited));

        _member.PeriodId = Guid.NewGuid();
        var renewed = (await reader.ReadAsync(_channel, _chat, Ct))!.Account;
        Assert.Equal(_member.PeriodId, Assert.Single(renewed.Organizations).PeriodId);
        Assert.DoesNotContain(account.Organizations[0], renewed.Organizations);
        _member.Granted = [Permissions.Helpdesk.ReadAll];
        Assert.Empty((await reader.ReadAsync(_channel, _chat, Ct))!.Account.Organizations);
        _member.Granted = [Permissions.Helpdesk.Request];
        _member.Membership = MemberStatus.Removed;
        Assert.Empty((await reader.ReadAsync(_channel, _chat, Ct))!.Account.Organizations);
        _member.Membership = MemberStatus.Active;
        _member.Enabled = false;
        Assert.Empty((await reader.ReadAsync(_channel, _chat, Ct))!.Account.Organizations);
    }

    [Fact]
    public async Task A_managed_phone_cannot_offer_another_organization()
    {
        var managed = Original with { ManagedByTenantId = Guid.NewGuid() };
        var reader = Reader(() => managed);
        Assert.Empty((await reader.ReadAsync(_channel, _chat, Ct))!.Account.Organizations);
        Assert.Empty(_visited);
    }

    [Fact]
    public async Task Rejects_an_unverified_sender_or_a_route_for_another_chat_before_entering_any_scope()
    {
        var owner = Original.Contact;
        ServiceRequestContactRow?[] invalid = [null, Original with { ChatId = Guid.NewGuid() },
            Original with { Contact = owner with { ChannelId = Guid.NewGuid() } },
            Original with { Contact = owner with { MethodId = null } },
            Original with { Contact = owner with { VerifiedAtUtc = _clock.GetUtcNow().UtcDateTime.AddMinutes(1) } }];
        foreach (var row in invalid)
            Assert.Null(await Reader(() => row).ReadAsync(_channel, _chat, Ct));
        Assert.Empty(_visited);
    }

    [Fact]
    public async Task A_reassigned_or_revoked_contact_cannot_receive_the_previous_owners_list()
    {
        var row = Original;
        ServiceRequestContactRow?[] changed = [null, row with { Contact = row.Contact with { UserId = Guid.NewGuid() } },
            row with { Contact = row.Contact with { MethodId = Guid.NewGuid() } },
            row with { Contact = row.Contact with { VerifiedAtUtc = _clock.GetUtcNow().UtcDateTime.AddDays(-1) } }];
        foreach (var replacement in changed)
        {
            var reads = 0;
            Assert.Null(await Reader(() => ++reads == 1 ? row : replacement).ReadAsync(_channel, _chat, Ct));
            Assert.Equal(2, reads);
        }
    }

    private HelpdeskChatRouteResolver Reader(Func<ServiceRequestContactRow?> read)
    {
        var active = new UserTenantAccessRow(_member.TenantId, TenantKind.Business, "Grupo Delta", null,
            TenantStatus.Active, MemberStatus.Active, null);
        var contact = InterfaceStub.Of<IServiceRequestContactReader>(new()
        {
            ["ReadAsync"] = _ => Task.FromResult(read()),
        });
        var accesses = InterfaceStub.Of<IUserTenantAccessReader>(new()
        {
            ["ListForUserAsync"] = args =>
            {
                Assert.Equal(_member.UserId, args[0]);
                return Task.FromResult<IReadOnlyList<UserTenantAccessRow>>([active,
                    active with { TenantId = Guid.NewGuid(), Kind = TenantKind.Personal },
                    active with { TenantId = Guid.NewGuid(), TenantStatus = TenantStatus.Suspended },
                    active with { TenantId = Guid.NewGuid(), MemberStatus = MemberStatus.Invited }]);
            },
        });
        var settings = InterfaceStub.Of<IHelpdeskSettingsReader>(new()
        {
            ["FindAsync"] = _ => Task.FromResult(new HelpdeskSettingsResponse(5, 2, 5, 90, 90, 1)),
        });
        var linked = InterfaceStub.Of<ILinkedAccountScope>(new()
        {
            ["RunForLinkedAccountAsync"] = args =>
            {
                Assert.Equal(_member.UserId, args[0]);
                var check = (Func<HelpdeskAccessGuard, CancellationToken, Task<Result<Guid>>>)args[1]!;
                return check(_member.Guard, (CancellationToken)args[2]!);
            },
        });
        var scope = InterfaceStub.Of<IHelpdeskChatScope>(new()
        {
            ["ReadPeriodAsync"] = args =>
            {
                _visited.Add((Guid)args[0]!);
                var work = (Func<ILinkedAccountScope, CancellationToken, Task<Result<Guid>>>)args[1]!;
                return work(linked, (CancellationToken)args[2]!);
            },
        });
        return new([contact], accesses, scope, settings, _clock);
    }
}
