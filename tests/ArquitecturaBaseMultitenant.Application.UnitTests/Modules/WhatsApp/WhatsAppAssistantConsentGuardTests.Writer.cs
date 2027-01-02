using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Common.Validation;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Tenancy;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;
using ArquitecturaBaseMultitenant.Application.UnitTests.TestDoubles;
using ArquitecturaBaseMultitenant.Domain.Authentication;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.Users;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using Microsoft.Extensions.Logging.Abstractions;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.WhatsApp;

/// <summary>El permiso se concede desde una sesión vigente y puede cortarse aunque ya no pueda usarse.</summary>
public sealed partial class WhatsAppAssistantConsentGuardTests
{
    private readonly FakeUnitOfWork _work = new();
    private readonly Dictionary<Guid, WhatsAppMemberAssistantAccess> _grants = [];
    private WhatsAppAssistantConsentTarget? _target;
    private Action? _duringNotice;
    private int _notices;
    private int _accepted;
    private int _cuts;
    private bool _eligible = true;

    [Fact]
    public async Task Consent_writer_keeps_one_grant_per_verified_phone_and_cuts_only_the_lost_one()
    {
        var service = Service();
        var first = Target(Phone(_owner));
        _target = first;
        Assert.True((await service.SetPhoneAsync(first.PhoneId, true, "v1", Ct)).IsSuccess);
        var original = _grants[first.PhoneId];
        Assert.Equal(_period, original.PeriodId);
        Assert.Equal("0123", original.Ending);
        _clock.Advance(TimeSpan.FromMinutes(2));
        Assert.True((await service.SetPhoneAsync(first.PhoneId, true, "v1", Ct)).IsSuccess);
        Assert.Same(original, _grants[first.PhoneId]);
        var second = Target(Phone(_owner, "+5491155550124"));
        _target = second;
        Assert.True((await service.SetPhoneAsync(second.PhoneId, true, "v1", Ct)).IsSuccess);
        Assert.Equal(2, _grants.Count);

        _eligible = false;
        _target = first with { Phone = null };
        Assert.True((await service.SetPhoneAsync(first.PhoneId, false, null, Ct)).IsSuccess);
        Assert.True((await service.SetPhoneAsync(first.PhoneId, false, null, Ct)).IsSuccess);
        Assert.Equal(second.PhoneId, Assert.Single(_grants).Key);
        Assert.Equal(3, _notices);
        Assert.Equal(5, _work.Commits);
        Assert.Equal(CommitPolicy.OnSuccess, _work.LastPolicy);
    }

    [Fact]
    public async Task Consent_writer_uses_the_same_link_from_both_spaces_without_copying_messages()
    {
        var service = Service();
        var personal = Guid.NewGuid();
        var link = OwnedLink(personal);
        _target = Target(Phone(_owner), link);
        Assert.True((await service.SetPhoneAsync(_target.PhoneId, true, "v1", Ct)).IsSuccess);
        Assert.NotNull(link.AssistantAllowedAtUtc);
        Assert.Empty(_grants);
        _access = Access.Consumer;
        _tenant.TenantKind = TenantKind.Personal;
        _tenant.TenantId = personal;
        Assert.True((await service.SetLinkAsync(link.Id, false, null, Ct)).IsSuccess);
        Assert.Null(link.AssistantAllowedAtUtc);
        Assert.True((await service.SetLinkAsync(link.Id, true, "v1", Ct)).IsSuccess);
        Assert.NotNull(link.AssistantAllowedAtUtc);
        _access = Access.Business;
        _tenant.TenantKind = TenantKind.Business;
        _tenant.TenantId = _organization;
        Assert.True((await service.SetPhoneAsync(_target.PhoneId, false, null, Ct)).IsSuccess);
        Assert.Null(link.AssistantAllowedAtUtc);
        Assert.Equal(WhatsAppConversationLinkState.Linked, link.State);
        Assert.Equal(2, _notices);
        Assert.Empty(_grants);
    }

    [Fact]
    public async Task Consent_writer_rejects_foreign_stale_or_unaccepted_decisions_before_storage()
    {
        var service = Service();
        var target = Target(Phone(_owner));
        foreach (var invalid in new[]
        {
            target with { OrganizationId = Guid.NewGuid() }, target with { UserId = _other.UserId },
            target with { PeriodId = Guid.NewGuid() }, target with { Phone = Phone(_other.UserId) },
            target with { Phone = null }, target with { PhoneId = Guid.NewGuid() },
            target with { HasPersonalSpace = true },
        })
        {
            _target = invalid;
            Assert.True((await service.SetPhoneAsync(target.PhoneId, true, "v1", Ct)).IsFailure);
        }
        _target = target;
        Assert.True((await service.SetPhoneAsync(target.PhoneId, true, null, Ct)).IsFailure);
        Assert.True((await service.SetPhoneAsync(target.PhoneId, true, "previous", Ct)).IsFailure);
        _eligible = false;
        Assert.True((await service.SetPhoneAsync(target.PhoneId, true, "v1", Ct)).IsFailure);
        _eligible = true;
        _duringNotice = () => _active = false;
        Assert.True((await service.SetPhoneAsync(target.PhoneId, true, "v1", Ct)).IsFailure);
        Assert.Empty(_grants);
        Assert.Equal(0, _accepted);
        Assert.Equal(0, _work.Commits);
    }

    [Fact]
    public async Task Consent_writer_cuts_the_other_member_only_while_the_manager_still_has_permission()
    {
        var service = Service();
        _manage = true;
        _eligible = false;
        Assert.True((await service.RevokeMemberAsync(_other.MemberId, Ct)).IsSuccess);
        _manage = false;
        Assert.True((await service.RevokeMemberAsync(_other.MemberId, Ct)).IsFailure);
        _manage = true;
        Assert.True((await service.RevokeMemberAsync(Guid.NewGuid(), Ct)).IsFailure);
        Assert.Equal(1, _cuts);
        Assert.Equal(0, _notices);
        Assert.Equal(1, _work.Commits);
        Assert.Equal(2, _work.Rollbacks);
    }

    [Fact]
    public async Task Consent_writer_requires_the_same_session_and_an_uncancelled_decision_after_the_notice()
    {
        var service = Service();
        _target = Target(Phone(_owner));
        var initial = _started;
        _duringNotice = () => _started = _started!.Value.AddMinutes(-1);
        Assert.True((await service.SetPhoneAsync(_target.PhoneId, true, "v1", Ct)).IsFailure);
        _started = initial;
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        _duringNotice = stop.Cancel;
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            service.SetPhoneAsync(_target.PhoneId, true, "v1", stop.Token));
        Assert.Empty(_grants);
        Assert.Equal(2, _work.Rollbacks);
    }

    [Fact]
    public async Task Consent_writer_rechecks_the_exact_chat_and_verified_method_from_personal()
    {
        var service = Service();
        var personal = Guid.NewGuid();
        var link = OwnedLink(personal);
        var target = Target(Phone(_owner), link);
        _access = Access.Consumer;
        _tenant.TenantKind = TenantKind.Personal;
        _tenant.TenantId = personal;
        foreach (var invalid in new[]
        {
            target with { OrganizationId = Guid.NewGuid() }, target with { ChatId = Guid.NewGuid() },
            target with { PhoneId = Guid.NewGuid() }, target with { UserId = _other.UserId },
            target with { Phone = null }, target with { HasPersonalSpace = false },
        })
        {
            _target = invalid;
            Assert.True((await service.SetLinkAsync(link.Id, true, "v1", Ct)).IsFailure);
        }
        _target = target;
        Assert.True((await service.SetLinkAsync(Guid.NewGuid(), false, null, Ct)).IsFailure);
        _duringNotice = link.Unlink;
        Assert.True((await service.SetLinkAsync(link.Id, true, "v1", Ct)).IsFailure);
        Assert.Null(link.AssistantAllowedAtUtc);
        Assert.Equal(0, _work.Commits);
        Assert.Equal(1, _notices);
    }

    [Fact]
    public async Task Consent_writer_never_reuses_another_periods_permission_even_for_the_same_phone()
    {
        var service = Service();
        var phone = Phone(_owner);
        _target = Target(phone);
        Assert.True((await service.SetPhoneAsync(phone.Id, true, "v1", Ct)).IsSuccess);
        var prior = _grants[phone.Id];
        var next = Guid.NewGuid();
        _member = new(_organization, _owner, MemberStatus.Active, UserStatus.Active, null, next);
        _target = _target with { PeriodId = next };
        Assert.True((await service.SetPhoneAsync(phone.Id, true, "v1", Ct)).IsFailure);
        Assert.True((await service.SetPhoneAsync(phone.Id, false, null, Ct)).IsFailure);
        Assert.Same(prior, _grants[phone.Id]);
        Assert.Equal(1, _work.Commits);
    }

    private WhatsAppAssistantConsentTarget Target(LoginMethod phone, WhatsAppConversationLink? link = null) =>
        new(_organization, _owner, _period, phone.Id, phone, link?.ChatId, link, null, link is not null);

    private WhatsAppConversationLink OwnedLink(Guid personal)
    {
        var link = Link(personal, _owner);
        typeof(WhatsAppConversationLink).GetProperty(nameof(WhatsAppConversationLink.BusinessTenantId))!.SetValue(link, _organization);
        return link;
    }

    private WhatsAppAssistantConsentService Service()
    {
        var targets = InterfaceStub.Of<IWhatsAppAssistantConsentRepository>(new()
        {
            ["LockPhoneAsync"] = _ =>
            {
                Assert.True(_work.InTransaction);
                return Task.FromResult(_target is null ? null : _target with { Grant = _grants.GetValueOrDefault(_target.PhoneId) });
            },
            ["LockLinkAsync"] = _ => Task.FromResult(_target),
            ["LockMemberAsync"] = _ => Task.FromResult<MemberPeriodRow?>(_other),
            ["Add"] = args =>
            {
                Assert.True(_work.InTransaction);
                var grant = (WhatsAppMemberAssistantAccess)args[0]!;
                typeof(WhatsAppMemberAssistantAccess).GetProperty(nameof(grant.TenantId))!.SetValue(grant, _organization);
                _grants.Add(grant.PhoneId, grant);
                return null;
            },
            ["Remove"] = args =>
            {
                Assert.True(_work.InTransaction);
                Assert.True(_grants.Remove(((WhatsAppMemberAssistantAccess)args[0]!).PhoneId));
                return null;
            },
        });
        var policy = InterfaceStub.Of<IWhatsAppAssistantConsentPolicy>(new()
        {
            ["CheckAsync"] = args =>
            {
                Assert.True(_work.InTransaction);
                Assert.Equal(_organization, args[0]);
                Assert.Equal(_owner, args[1]);
                Assert.Equal(_period, args[2]);
                Assert.Equal(_target!.PhoneId, args[3]);
                _notices++;
                _duringNotice?.Invoke();
                return Task.FromResult(_eligible && (string?)args[4] == "v1" ? Result.Success() : Result.Failure(AccessErrors.Wrong));
            },
            ["AcceptNoticeAsync"] = args =>
            {
                Assert.True(_work.InTransaction);
                Assert.Equal(_owner, args[0]);
                Assert.Equal(_access, args[1]);
                _accepted++;
                return Task.CompletedTask;
            },
        });
        var access = InterfaceStub.Of<IWhatsAppAssistantAccessRepository>(new()
        {
            ["RevokeAsync"] = args =>
            {
                Assert.True(_work.InTransaction);
                Assert.Equal(_other.UserId, args[0]);
                Assert.Equal(_other.PeriodId, args[1]);
                _cuts++;
                return Task.CompletedTask;
            },
        });
        var links = InterfaceStub.Of<IWhatsAppConversationLinkRepository>(new()
        {
            ["GetAsync"] = _ => Task.FromResult(_target?.Link),
        });
        var writer = new WhatsAppAssistantConsentWriter(_guard, targets, access, links, policy, _tenant, _user, new Queue(), _clock);
        return new(_work, writer, InterfaceStub.Of<IRequestValidator>([]), _clock, NullLogger<WhatsAppAssistantConsentService>.Instance);
    }

    /// <summary>La pregunta que espera se retoma en la misma transacción que guarda el permiso.</summary>
    private sealed class Queue : IMessageQueue
    {
        public Task SendAsync<TMessage>(TMessage message, CancellationToken cancellationToken) where TMessage : class, IQueuedMessage =>
            SendAsync(message, TimeSpan.Zero, cancellationToken);

        public Task SendAsync<TMessage>(TMessage message, TimeSpan delay, CancellationToken cancellationToken) where TMessage : class, IQueuedMessage
        {
            Assert.IsType<ResumeWhatsAppPersonQuestion>(message);
            return Task.CompletedTask;
        }
    }
}
