using ArquitecturaBaseMultitenant.Domain.Invitations;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;

namespace ArquitecturaBaseMultitenant.Domain.UnitTests.Invitations;

/// <summary>Verifica vigencia, uso único y recuperación limitada de una invitación sin consumirla al consultar.</summary>
public sealed class InvitationTests
{
    private static readonly DateTime IssuedAtUtc = new(2026, 10, 1, 12, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void An_integration_issues_in_its_own_name_and_the_invitation_can_be_accepted()
    {
        var credentialId = Guid.CreateVersion7();
        var recipient = Email.Create("recipient@example.test").Value;
        var invitation = Invitation.Issue(Guid.CreateVersion7(), null, recipient, InvitationChannel.Email,
            "hash", IssuedAtUtc, TimeSpan.FromDays(7), inviterIntegrationCredentialId: credentialId);

        Assert.Null(invitation.InviterUserId);
        Assert.Equal(credentialId, invitation.InviterIntegrationCredentialId);
        Assert.True(invitation.AcceptVerifiedEmail(Guid.CreateVersion7(), recipient, IssuedAtUtc.AddMinutes(1)).IsSuccess);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Issuing_an_invitation_requires_exactly_one_actor(bool both)
    {
        var userId = both ? Guid.CreateVersion7() : (Guid?)null;
        var credentialId = both ? Guid.CreateVersion7() : (Guid?)null;
        var recipient = Email.Create("recipient@example.test").Value;

        Assert.Throws<ArgumentException>(() => Invitation.Issue(Guid.CreateVersion7(), userId, recipient,
            InvitationChannel.Email, "hash", IssuedAtUtc, TimeSpan.FromDays(7),
            inviterIntegrationCredentialId: credentialId));
    }

    [Fact]
    public void Preview_does_not_consume_and_acceptance_can_only_happen_once()
    {
        var invitation = Issue();
        var userId = Guid.CreateVersion7();

        Assert.True(invitation.CheckToken("hash", IssuedAtUtc).IsSuccess);
        Assert.True(invitation.CheckToken("hash", IssuedAtUtc.AddDays(1)).IsSuccess);
        Assert.Equal(InvitationStatus.Pending, invitation.Status);
        Assert.Null(invitation.AcceptedAtUtc);
        Assert.True(invitation.Accept(userId, "hash", IssuedAtUtc.AddDays(1)).IsSuccess);
        Assert.Equal(InvitationStatus.Accepted, invitation.Status);
        Assert.Equal(userId, invitation.AcceptedByUserId);
        Assert.Equal(InvitationErrors.AlreadyUsed,
            invitation.Accept(userId, "hash", IssuedAtUtc.AddDays(2)).Error);
    }

    [Fact]
    public void Wrong_hash_cannot_consume_or_disclose_an_expired_invitation()
    {
        var invitation = Issue();

        Assert.Equal(InvitationErrors.Invalid,
            invitation.CheckToken("wrong", IssuedAtUtc.AddDays(8)).Error);
        Assert.Equal(InvitationErrors.Invalid,
            invitation.Accept(Guid.CreateVersion7(), "wrong", IssuedAtUtc).Error);
        Assert.Equal(InvitationStatus.Pending, invitation.Status);
    }

    [Fact]
    public void Invitation_expires_at_the_exact_boundary()
    {
        var invitation = Issue();

        Assert.True(invitation.CheckToken("hash", IssuedAtUtc.AddDays(7).AddTicks(-1)).IsSuccess);
        Assert.Equal(InvitationErrors.Expired,
            invitation.CheckToken("hash", IssuedAtUtc.AddDays(7)).Error);
        Assert.Equal(InvitationErrors.Expired,
            invitation.Accept(Guid.CreateVersion7(), "hash", IssuedAtUtc.AddDays(7)).Error);
        Assert.Null(invitation.AcceptedAtUtc);
    }

    [Fact]
    public void Revocation_prevents_acceptance_and_preserves_its_first_instant()
    {
        var invitation = Issue();

        Assert.True(invitation.Revoke(IssuedAtUtc.AddHours(1)).IsSuccess);
        Assert.True(invitation.Revoke(IssuedAtUtc.AddHours(2)).IsSuccess);
        Assert.Equal(IssuedAtUtc.AddHours(1), invitation.RevokedAtUtc);
        Assert.Equal(InvitationErrors.Invalid,
            invitation.Accept(Guid.CreateVersion7(), "hash", IssuedAtUtc.AddHours(3)).Error);
    }

    [Fact]
    public void Bootstrap_requires_the_original_browser_and_expires_after_five_minutes()
    {
        var invitation = Issue();

        Assert.False(invitation.CanBootstrap("browser-hash", IssuedAtUtc));
        Assert.True(invitation.Accept(Guid.CreateVersion7(), "hash", IssuedAtUtc, "browser-hash").IsSuccess);
        Assert.True(invitation.CanBootstrap("browser-hash", IssuedAtUtc.AddMinutes(5).AddTicks(-1)));
        Assert.False(invitation.CanBootstrap("other-browser", IssuedAtUtc.AddMinutes(1)));
        Assert.False(invitation.CanBootstrap("browser-hash", IssuedAtUtc.AddMinutes(5)));
    }

    [Fact]
    public void Accepting_an_existing_account_does_not_grant_bootstrap()
    {
        var invitation = Issue();

        Assert.True(invitation.Accept(Guid.CreateVersion7(), "hash", IssuedAtUtc).IsSuccess);
        Assert.False(invitation.CanBootstrap("hash", IssuedAtUtc));
        Assert.Null(invitation.BootstrapNonceHash);
    }

    [Fact]
    public void Diagnostic_text_excludes_recipient_hash_and_browser_nonce()
    {
        var invitation = Issue();
        Assert.True(invitation.Accept(Guid.CreateVersion7(), "hash", IssuedAtUtc, "browser-hash").IsSuccess);

        var diagnostic = invitation.ToString();
        Assert.DoesNotContain("ana@example.test", diagnostic, StringComparison.Ordinal);
        Assert.DoesNotContain("hash", diagnostic, StringComparison.Ordinal);
        Assert.Equal(Guid.Empty, invitation.TenantId);
    }

    [Fact]
    public void Its_expiry_is_recorded_once_and_only_if_it_expired_while_pending()
    {
        var pending = Issue();
        Assert.False(pending.HasUnrecordedExpiry(IssuedAtUtc.AddDays(7).AddTicks(-1)));
        Assert.False(pending.RecordExpiry(IssuedAtUtc.AddDays(6)));
        Assert.True(pending.HasUnrecordedExpiry(IssuedAtUtc.AddDays(7)));
        Assert.True(pending.RecordExpiry(IssuedAtUtc.AddDays(8)));
        Assert.Equal(IssuedAtUtc.AddDays(8), pending.ExpiryRecordedAtUtc);
        Assert.False(pending.HasUnrecordedExpiry(IssuedAtUtc.AddDays(9)));
        Assert.False(pending.RecordExpiry(IssuedAtUtc.AddDays(9)));
        Assert.Equal(InvitationStatus.Pending, pending.Status);

        var accepted = Issue();
        Assert.True(accepted.Accept(Guid.CreateVersion7(), "hash", IssuedAtUtc.AddDays(1)).IsSuccess);
        Assert.False(accepted.RecordExpiry(IssuedAtUtc.AddDays(8)));

        var revokedInTime = Issue();
        Assert.True(revokedInTime.Revoke(IssuedAtUtc.AddDays(1)).IsSuccess);
        Assert.False(revokedInTime.RecordExpiry(IssuedAtUtc.AddDays(8)));

        // Reenviarla ya vencida la revoca: venció igual.
        var revokedExpired = Issue();
        Assert.True(revokedExpired.Revoke(IssuedAtUtc.AddDays(8)).IsSuccess);
        Assert.True(revokedExpired.RecordExpiry(IssuedAtUtc.AddDays(9)));
    }

    private static Invitation Issue() => Invitation.Issue(Guid.CreateVersion7(), Guid.CreateVersion7(),
        Email.Create("ANA@example.test").Value, InvitationChannel.Email, "hash", IssuedAtUtc, TimeSpan.FromDays(7));

    [Fact]
    public void A_phone_invitation_keeps_who_confirmed_the_whatsapp_consent_and_when()
    {
        var confirmedBy = Guid.CreateVersion7();
        var phone = InvitationIdentity.ForPhone(PhoneNumber.Create("+5491134567890").Value);

        var invitation = Invitation.Issue(Guid.CreateVersion7(), confirmedBy, phone, "whatsapp", "hash", IssuedAtUtc,
            TimeSpan.FromDays(7), new InvitationConsent(confirmedBy, IssuedAtUtc.AddSeconds(-1)));

        Assert.Equal((confirmedBy, IssuedAtUtc.AddSeconds(-1)), (invitation.ConsentConfirmedByUserId, invitation.ConsentConfirmedAtUtc));
        Assert.Null(Issue().ConsentConfirmedByUserId);
        Assert.Null(Issue().ConsentConfirmedAtUtc);
    }

    [Fact]
    public void A_consent_without_who_or_with_a_local_instant_is_a_bug()
    {
        Assert.Throws<ArgumentException>(() => new InvitationConsent(Guid.Empty, IssuedAtUtc));
        Assert.Throws<ArgumentException>(() => new InvitationConsent(Guid.CreateVersion7(),
            DateTime.SpecifyKind(IssuedAtUtc, DateTimeKind.Local)));
    }

    [Fact]
    public void Verified_email_acceptance_requires_the_destination_and_does_not_grant_link_bootstrap()
    {
        var invitation = Issue();
        var userId = Guid.CreateVersion7();
        Assert.Equal(InvitationErrors.WrongAccount, invitation.AcceptVerifiedEmail(userId,
            Email.Create("other@example.test").Value, IssuedAtUtc).Error);
        Assert.Equal(InvitationStatus.Pending, invitation.Status);
        Assert.True(invitation.AcceptVerifiedEmail(userId, invitation.Destination.Email!, IssuedAtUtc).IsSuccess);
        Assert.Equal(userId, invitation.AcceptedByUserId);
        Assert.Null(invitation.BootstrapNonceHash);
        Assert.Equal(InvitationErrors.AlreadyUsed, invitation.AcceptVerifiedEmail(userId, invitation.Destination.Email!, IssuedAtUtc).Error);
    }

    /// <summary>B6: la invitación nueva anota una sola vez el mensaje de la cola que la lleva; reenviar emite otra.</summary>
    [Fact]
    public void A_new_pending_invitation_takes_its_outbox_message_once()
    {
        var invitation = Issue();
        Assert.Null(invitation.OutboxMessageId);
        Assert.Throws<ArgumentException>(() => invitation.AttachOutboxMessage(Guid.Empty));
        var outboxMessageId = Guid.CreateVersion7();

        invitation.AttachOutboxMessage(outboxMessageId);

        Assert.Equal(outboxMessageId, invitation.OutboxMessageId);
        Assert.Throws<InvalidOperationException>(() => invitation.AttachOutboxMessage(Guid.CreateVersion7()));
        Assert.Equal(outboxMessageId, invitation.OutboxMessageId);
        var revoked = Issue();
        Assert.True(revoked.Revoke(IssuedAtUtc).IsSuccess);
        Assert.Throws<InvalidOperationException>(() => revoked.AttachOutboxMessage(outboxMessageId));
        Assert.Null(revoked.OutboxMessageId);
    }

    [Fact]
    public void Verified_email_does_not_accept_an_expired_or_revoked_invitation()
    {
        var expired = Issue();
        Assert.Equal(InvitationErrors.Expired, expired.AcceptVerifiedEmail(Guid.CreateVersion7(),
            expired.Destination.Email!, expired.ExpiresAtUtc).Error);
        var revoked = Issue();
        Assert.True(revoked.Revoke(IssuedAtUtc).IsSuccess);
        Assert.Equal(InvitationErrors.Invalid, revoked.AcceptVerifiedEmail(Guid.CreateVersion7(), revoked.Destination.Email!, IssuedAtUtc).Error);
    }
}
