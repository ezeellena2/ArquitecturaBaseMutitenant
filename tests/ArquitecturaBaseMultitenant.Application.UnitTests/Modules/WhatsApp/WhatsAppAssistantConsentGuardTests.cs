using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Caching;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Request;
using ArquitecturaBaseMultitenant.Application.Models.Roles;
using ArquitecturaBaseMultitenant.Application.Models.Tenancy;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;
using ArquitecturaBaseMultitenant.Application.UnitTests.TestDoubles;
using ArquitecturaBaseMultitenant.Domain.Authentication;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.Users;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using Microsoft.Extensions.Time.Testing;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.WhatsApp;

/// <summary>La sesión de la app decide quién puede gestionar el permiso sin aceptar una identidad del canal.</summary>
public sealed partial class WhatsAppAssistantConsentGuardTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private readonly FakeTimeProvider _clock = new();
    private readonly FakeTenantContext _tenant = new() { TenantId = Guid.NewGuid(), TenantKind = TenantKind.Business };
    private readonly Guid _owner = Guid.NewGuid();
    private readonly Guid _period = Guid.NewGuid();
    private readonly WhatsAppAssistantConsentGuard _guard;
    private readonly MemberPeriodRow _other = new(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), MemberStatus.Active);
    private readonly Guid _organization;
    private readonly ICurrentUser _user;
    private Access _access = Access.Business;
    private Guid? _credential;
    private ExecutionActor? _actor;
    private ExecutionActor? _captured;
    private DateTime? _started;
    private MemberRow _member;
    private bool _active = true;
    private bool _manage;
    private bool? _requestGrant;
    private Action? _duringPermission;
    private Action? _duringSession;
    private Action? _duringMember;

    public WhatsAppAssistantConsentGuardTests()
    {
        _organization = _tenant.RequiredTenantId;
        _started = _clock.GetUtcNow().UtcDateTime;
        _member = new(_organization, _owner, MemberStatus.Active, UserStatus.Active, null, _period);
        _user = InterfaceStub.Of<ICurrentUser>(new()
        {
            ["get_UserId"] = _ => _owner,
            ["get_Access"] = _ => _access,
            ["get_IntegrationCredentialId"] = _ => _credential,
            ["get_SessionStartedAtUtc"] = _ => _started,
        });
        var identity = InterfaceStub.Of<IExecutionActorFactory>(new()
        {
            ["CaptureAsync"] = _ =>
            {
                var signed = _captured ?? new ExecutionActor(_owner, _access, _tenant.TenantId, "es-AR", "UTC")
                {
                    TenantKind = _tenant.TenantKind,
                    SessionStartedAtUtc = _started,
                };
                _duringSession?.Invoke();
                return Task.FromResult(_active ? Result.Success(signed) : Result.Failure<ExecutionActor>(AccessErrors.Wrong));
            },
        });
        var members = InterfaceStub.Of<IMemberReader>(new()
        {
            ["FindByUserIdAsync"] = args =>
            {
                _duringMember?.Invoke();
                return Task.FromResult((Guid)args[0]! == _owner ? _member : null);
            },
            ["ListByPeriodIdsAsync"] = args =>
            {
                _duringMember?.Invoke();
                return Task.FromResult<IReadOnlyList<MemberPeriodRow>>(
                    ((IReadOnlyCollection<Guid>)args[0]!).Contains(_other.PeriodId) ? [_other] : []);
            },
        });
        var permissions = InterfaceStub.Of<IPermissionService>(new()
        {
            ["GetBusinessPermissionsAsync"] = args =>
            {
                Assert.Equal(_owner, args[0]);
                _duringPermission?.Invoke();
                var granted = _requestGrant ??= _manage;
                return Task.FromResult(new BusinessPermissions(granted ? [Permissions.Users.Manage] : [],
                    new Dictionary<Guid, IReadOnlyList<string>>(), [])
                { TenantId = _organization });
            },
        });
        var generations = InterfaceStub.Of<IRequestCacheGenerations>(new()
        {
            [nameof(IRequestCacheGenerations.RefreshOnNextRead)] = _ => _requestGrant = null,
        });
        _guard = new(_user, _tenant, InterfaceStub.Of<IExecutionActorContext>(new() { ["get_Actor"] = _ => _actor }),
            identity, members, permissions, generations, _clock);
    }

    [Fact]
    public async Task Each_verified_phone_is_its_own_choice_and_a_cut_does_not_require_the_lost_device()
    {
        var first = Phone(_owner);
        var second = Phone(_owner, "+5491155550124");
        Assert.True(await _guard.OwnsPhoneAsync(_period, first.Id, first, Ct));
        Assert.True(await _guard.OwnsPhoneAsync(_period, second.Id, second, Ct));
        Assert.False(await _guard.OwnsPhoneAsync(_period, first.Id, second, Ct));
        var reassigned = Phone(_other.UserId);
        _manage = true;
        Assert.False(await _guard.OwnsPhoneAsync(_period, reassigned.Id, reassigned, Ct));
        var unverified = LoginMethod.CreatePhone(_owner, PhoneNumber.Create("+5491155550125").Value);
        Assert.False(await _guard.OwnsPhoneAsync(_period, unverified.Id, unverified, Ct));
        Assert.True(await _guard.OwnsMembershipAsync(_organization, _owner, _period, Ct));
        Assert.False(await _guard.OwnsMembershipAsync(_organization, _other.UserId, _period, Ct));
        Assert.False(await _guard.OwnsMembershipAsync(Guid.NewGuid(), _owner, _period, Ct));
    }

    [Theory]
    [InlineData("session")]
    [InlineData("changed")]
    [InlineData("organization")]
    [InlineData("member")]
    [InlineData("reentry")]
    [InlineData("inactive")]
    [InlineData("credential")]
    [InlineData("platform")]
    [InlineData("worker")]
    [InlineData("missing")]
    public async Task Neither_a_phone_nor_an_old_grant_replace_the_current_session_and_period(string loss)
    {
        var phone = Phone(_owner);
        switch (loss)
        {
            case "session": _active = false; break;
            case "changed": _duringMember = () => _started = _started!.Value.AddSeconds(-1); break;
            case "organization": _duringSession = () => _tenant.TenantId = Guid.NewGuid(); break;
            case "member": _member = _member with { UserId = _other.UserId }; break;
            case "reentry": _member = _member with { PeriodId = Guid.NewGuid() }; break;
            case "inactive": _member = _member with { Status = MemberStatus.Inactive }; break;
            case "credential": _credential = Guid.NewGuid(); break;
            case "platform": _access = Access.Platform; break;
            case "worker": _actor = new(_owner, Access.Business, _organization, "es-AR", "UTC"); break;
            case "missing": _started = null; break;
        }
        Assert.False(await _guard.OwnsPhoneAsync(_period, phone.Id, phone, Ct));
        Assert.False(await _guard.OwnsMembershipAsync(_organization, _owner, _period, Ct));
    }

    [Theory]
    [InlineData("other-account")]
    [InlineData("different-session")]
    [InlineData("different-space")]
    public async Task The_captured_identity_must_match_the_app_before_self_service_or_an_administrative_cut(string change)
    {
        var original = new ExecutionActor(_owner, _access, _organization, "es-AR", "UTC")
        {
            TenantKind = TenantKind.Business,
            SessionStartedAtUtc = _started,
        };
        _manage = true;
        _captured = change switch
        {
            "other-account" => original with { OwnerUserId = _other.UserId },
            "different-session" => original with { SessionStartedAtUtc = _started!.Value.AddMinutes(-1) },
            _ => original with { TenantId = Guid.NewGuid() },
        };

        Assert.False(await _guard.OwnsMembershipAsync(_organization, _owner, _period, Ct));
        Assert.False(await _guard.CanRevokeMemberAsync(_other, Ct));
    }

    [Fact]
    public async Task Only_the_personal_owner_may_change_their_link_and_an_unlinked_chat_can_only_be_cut()
    {
        var personal = Guid.NewGuid();
        var link = Link(personal, _owner);
        Assert.False(await _guard.OwnsLinkAsync(link, true, Ct));
        _access = Access.Consumer;
        _tenant.TenantKind = TenantKind.Personal;
        _tenant.TenantId = personal;
        Assert.True(await _guard.OwnsLinkAsync(link, true, Ct));
        Assert.False(await _guard.OwnsLinkAsync(Link(personal, _other.UserId), false, Ct));
        Assert.False(await _guard.OwnsLinkAsync(Link(Guid.NewGuid(), _owner), true, Ct));
        link.Unlink();
        Assert.False(await _guard.OwnsLinkAsync(link, true, Ct));
        Assert.True(await _guard.OwnsLinkAsync(link, false, Ct));
        _duringSession = () => _credential = Guid.NewGuid();
        Assert.False(await _guard.OwnsLinkAsync(link, false, Ct));
    }

    [Fact]
    public async Task An_administrator_can_only_cut_the_current_other_member_in_their_organization()
    {
        Assert.False(await _guard.CanRevokeMemberAsync(_other, Ct));
        _manage = true;
        Assert.True(await _guard.CanRevokeMemberAsync(_other, Ct));
        Assert.False(await _guard.CanRevokeMemberAsync(_other with { PeriodId = Guid.NewGuid() }, Ct));
        Assert.False(await _guard.CanRevokeMemberAsync(_other with { MemberId = Guid.NewGuid() }, Ct));
        Assert.False(await _guard.CanRevokeMemberAsync(_other with { UserId = _owner }, Ct));
        _duringPermission = () => _tenant.TenantId = Guid.NewGuid();
        Assert.False(await _guard.CanRevokeMemberAsync(_other, Ct));
        _duringPermission = null;
        Assert.False(await _guard.CanRevokeMemberAsync(_other, Ct));
    }

    [Fact]
    public async Task A_second_instance_can_revoke_manage_inside_the_same_request_without_changing_the_session()
    {
        var session = _started;
        _manage = true;
        Assert.True(await _guard.CanRevokeMemberAsync(_other, Ct));
        Assert.True(_requestGrant);

        // Otra copia confirmó la baja. La petición conserva la generación que leyó antes.
        _manage = false;
        Assert.True(_requestGrant);
        Assert.False(await _guard.CanRevokeMemberAsync(_other, Ct));
        Assert.Equal(session, _started);
        Assert.False(_requestGrant);
    }

    [Fact]
    public async Task The_last_check_discards_even_a_generation_read_while_waiting_for_the_member()
    {
        _manage = true;
        _duringMember = () =>
        {
            _requestGrant = _manage;
            _manage = false;
        };
        Assert.False(await _guard.CanRevokeMemberAsync(_other, Ct));
        Assert.False(_requestGrant);
    }

    [Fact]
    public async Task A_still_authorized_administrator_can_repeat_the_check_in_the_same_request()
    {
        _manage = true;
        Assert.True(await _guard.CanRevokeMemberAsync(_other, Ct));
        Assert.True(await _guard.CanRevokeMemberAsync(_other, Ct));
    }

    [Fact]
    public async Task A_cancelled_permission_check_never_approves_the_cut()
    {
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        _manage = true;
        _duringPermission = stop.Cancel;
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => _guard.CanRevokeMemberAsync(_other, stop.Token));
    }

    private WhatsAppConversationLink Link(Guid personal, Guid owner) =>
        WhatsAppConversationLink.Create(personal, Guid.NewGuid(), owner, null, "Prueba", "+5491155550456", _clock.GetUtcNow().UtcDateTime);

    private LoginMethod Phone(Guid userId, string number = "+5491155550123")
    {
        var phone = LoginMethod.CreatePhone(userId, PhoneNumber.Create(number).Value);
        phone.Verify(_clock.GetUtcNow().UtcDateTime);
        return phone;
    }
}
