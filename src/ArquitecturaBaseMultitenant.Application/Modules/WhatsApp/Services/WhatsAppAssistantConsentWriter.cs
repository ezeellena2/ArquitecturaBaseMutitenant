using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Authentication;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.Users;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

/// <summary>Resuelve bajo bloqueo el único permiso del teléfono y revalida la sesión antes de escribir.</summary>
internal sealed class WhatsAppAssistantConsentWriter(WhatsAppAssistantConsentGuard guard, IWhatsAppAssistantConsentRepository targets,
    IWhatsAppAssistantAccessRepository access, IWhatsAppAssistantConsentPolicy policy,
    ITenantContext tenant, ICurrentUser user, IMessageQueue queue, TimeProvider clock)
{
    internal async Task<Result> SetPhoneAsync(Guid phoneId, bool allowed, string? noticeVersion, CancellationToken ct)
    {
        var session = Session;
        var target = await targets.LockPhoneAsync(phoneId, ct);
        if (target is null || target.OrganizationId != tenant.TenantId || target.PhoneId != phoneId
            || !Matches(target) || !await guard.OwnsMembershipAsync(target.OrganizationId, target.UserId, target.PeriodId, ct)
            || session != Session)
            return Result.Failure(WhatsAppErrors.LinkNotFound);

        if (allowed)
            return await AllowAsync(target, noticeVersion, session, ct);

        target.Link?.RevokeAssistant();
        foreach (var other in target.OtherLinks) other.RevokeAssistant();
        if (target.Grant is { } grant) targets.Remove(grant);
        return Result.Success();
    }

    internal async Task<Result> SetLinkAsync(Guid linkId, bool allowed, string? noticeVersion, CancellationToken ct)
    {
        var session = Session;
        if (!allowed)
        {
            // Cortar desde Personal sigue siendo posible sin método de ingreso ni acceso al Asistente. El permiso es del teléfono: alcanza a
            // todos los números de esa organización.
            var owned = await targets.LockPhoneLinksAsync(linkId, ct);
            if (owned is not [var link, ..] || link.Id != linkId || !await guard.OwnsLinkAsync(link, false, ct) || session != Session)
                return Result.Failure(WhatsAppErrors.LinkNotFound);
            foreach (var other in owned) other.RevokeAssistant();
            return Result.Success();
        }

        var target = await targets.LockLinkAsync(linkId, ct);
        if (target?.Link is not { } current || current.Id != linkId || !Matches(target)
            || !await guard.OwnsLinkAsync(current, true, ct) || session != Session)
            return Result.Failure(WhatsAppErrors.LinkNotFound);
        return await AllowAsync(target, noticeVersion, session, ct);
    }

    internal async Task<Result> RevokeMemberAsync(Guid memberId, CancellationToken ct)
    {
        var session = Session;
        var member = await targets.LockMemberAsync(memberId, ct);
        if (member is null || member.MemberId != memberId || !await guard.CanRevokeMemberAsync(member, ct) || session != Session)
            return Result.Failure(MemberErrors.NotFound);
        await access.RevokeAsync(member.UserId, member.PeriodId, ct);
        ct.ThrowIfCancellationRequested();
        return session == Session ? Result.Success() : Result.Failure(MemberErrors.NotFound);
    }

    private async Task<Result> AllowAsync(WhatsAppAssistantConsentTarget target, string? noticeVersion,
        (Guid? Space, TenantKind? Kind, Guid? Owner, DateTime? StartedUtc) session, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(noticeVersion) || noticeVersion.Length > TextLimits.ShortName
            || target.HasPersonalSpace != (target.Link is not null)
            || target.Link is not null && target.Grant is not null
            || target.Phone is not { Type: LoginMethodType.Phone, VerifiedAtUtc: { Kind: DateTimeKind.Utc } verified } phone
            || phone.Id != target.PhoneId || phone.UserId != target.UserId || verified > clock.GetUtcNow().UtcDateTime)
            return Result.Failure(AccessErrors.Wrong);

        var eligibility = await policy.CheckAsync(target.OrganizationId, target.UserId, target.PeriodId, target.PhoneId, noticeVersion, ct);
        ct.ThrowIfCancellationRequested();
        if (eligibility.IsFailure) return eligibility;

        var owns = session.Kind == TenantKind.Personal
            ? target.Link is { } personal && await guard.OwnsLinkAsync(personal, true, ct)
            : await guard.OwnsPhoneAsync(target.PeriodId, target.PhoneId, phone, ct);
        if (!owns || session != Session || phone.VerifiedAtUtc != verified || !Matches(target))
            return Result.Failure(AccessErrors.Wrong);

        await policy.AcceptNoticeAsync(target.UserId, session.Kind == TenantKind.Personal ? Access.Consumer : Access.Business, noticeVersion, ct);
        // También al repetirlo: si la señal anterior se perdió, tocar otra vez alcanza.
        foreach (var chatId in target.OtherLinks.Select(other => (Guid?)other.ChatId).Append(target.ChatId).OfType<Guid>())
            await queue.SendAsync(new ResumeWhatsAppPersonQuestion(target.OrganizationId, chatId), ct);
        var now = clock.GetUtcNow().UtcDateTime;
        if (target.Link is { } link) return AllowLinks(target, link, verified, now);
        if (target.Grant is { } previous)
        {
            if (previous.NoticeVersion == noticeVersion && previous.AllowedAtUtc >= verified) return Result.Success();
            targets.Remove(previous);
        }
        targets.Add(WhatsAppMemberAssistantAccess.Allow(target.UserId, target.PeriodId, phone, noticeVersion, now));
        return Result.Success();
    }

    private static Result AllowLinks(WhatsAppAssistantConsentTarget target, WhatsAppConversationLink link, DateTime verifiedAtUtc, DateTime nowUtc)
    {
        if (link.State != WhatsAppConversationLinkState.Linked) return Result.Failure(AccessErrors.Wrong);
        foreach (var chat in target.OtherLinks.Where(other => other.State == WhatsAppConversationLinkState.Linked).Append(link))
        {
            if (chat.AssistantAllowedAtUtc < verifiedAtUtc) chat.RevokeAssistant();
            chat.AllowAssistant(nowUtc);
        }
        return Result.Success();
    }

    private (Guid? Space, TenantKind? Kind, Guid? Owner, DateTime? StartedUtc) Session =>
        (tenant.TenantId, tenant.TenantKind, user.UserId, user.SessionStartedAtUtc);

    private static bool Matches(WhatsAppAssistantConsentTarget target) =>
        target.OrganizationId != Guid.Empty && target.UserId != Guid.Empty && target.PeriodId != Guid.Empty && target.PhoneId != Guid.Empty
        && (target.Grant is not { } grant || grant.TenantId == target.OrganizationId && grant.UserId == target.UserId
            && grant.PeriodId == target.PeriodId && grant.PhoneId == target.PhoneId)
        && (target.Link is not { } link || link.BusinessTenantId == target.OrganizationId && link.AccountId == target.UserId
            && link.ChatId == target.ChatId && link.ConsumerTenantId != Guid.Empty);
}
