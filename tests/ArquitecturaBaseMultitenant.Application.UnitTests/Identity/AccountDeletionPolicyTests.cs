using ArquitecturaBaseMultitenant.Application.Models.Identity;
using ArquitecturaBaseMultitenant.Application.Services.Legal;
using ArquitecturaBaseMultitenant.Domain.Authentication;
using ArquitecturaBaseMultitenant.Domain.Legal;
using ArquitecturaBaseMultitenant.Domain.Users;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using ArquitecturaBaseMultitenant.Infrastructure.Identity;
using Microsoft.Extensions.Time.Testing;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Identity;

/// <summary>
/// Comprueba solicitud, cancelación y vencimiento de la baja. Exige reservar métodos durante la gracia y
/// conservar el identificador al anonimizar.
/// </summary>
public sealed class AccountDeletionPolicyTests
{
    private static DateTime NowUtc => new FakeTimeProvider(new DateTimeOffset(2026, 9, 30, 15, 0, 0, TimeSpan.Zero))
        .GetUtcNow().UtcDateTime;

    [Fact]
    public void Request_keeps_methods_reserved_and_cancel_clears_all_deletion_metadata()
    {
        var user = ApplicationUser.Create("Ana", "es-AR", "America/Argentina/Buenos_Aires").Value;
        user.Email = "ana@example.test";
        Assert.True(user.RequestDeletion("Ya no la uso", NowUtc, 30).IsSuccess);
        Assert.Equal(UserStatus.PendingDeletion, user.Status);
        Assert.Equal(NowUtc.AddDays(30), user.DeletionScheduledForUtc);
        Assert.Equal("ana@example.test", user.Email);
        Assert.Equal(AccountDeletionErrors.AlreadyPending.Code,
            user.RequestDeletion("Otra vez", NowUtc, 30).Error.Code);
        Assert.True(user.CancelDeletion(NowUtc.AddDays(29)).IsSuccess);
        Assert.Equal(UserStatus.Active, user.Status);
        Assert.Null(user.DeletionRequestedAtUtc);
        Assert.Null(user.DeletionScheduledForUtc);
        Assert.Null(user.DeletionReason);
        Assert.Null(user.DeletionRequestedByOperatorId);
    }

    [Fact]
    public void Expiration_cannot_be_cancelled_and_anonymization_keeps_identity_id()
    {
        var user = ApplicationUser.Create("Ana", "en-US", "America/New_York").Value;
        var id = user.Id;
        user.Email = "ana@example.test";
        user.PhoneNumber = "+5491112345678";
        user.RememberBusinessTenant(Guid.CreateVersion7());
        Assert.True(user.RequestDeletion("Motivo personal", NowUtc, 30).IsSuccess);
        Assert.Equal(AccountDeletionErrors.GraceExpired.Code, user.CancelDeletion(NowUtc.AddDays(30)).Error.Code);
        Assert.True(user.CompleteDeletion(NowUtc.AddDays(30)).IsSuccess);
        Assert.Equal(id, user.Id);
        Assert.Equal(UserStatus.Deleted, user.Status);
        Assert.Null(user.DisplayName);
        Assert.Null(user.Email);
        Assert.Null(user.PhoneNumber);
        Assert.Null(user.LastBusinessTenantId);
        Assert.Null(user.DeletionReason);
        Assert.Empty(user.Culture);
        Assert.Empty(user.TimeZoneId);
    }

    [Fact]
    public void Suspended_deletion_cannot_cancel_and_reactivation_returns_to_pending()
    {
        var user = ApplicationUser.Create(null, "es-AR", "America/Argentina/Buenos_Aires").Value;
        user.Suspend();
        Assert.True(user.RequestDeletion("Pedido de plataforma", NowUtc, 30, Guid.CreateVersion7()).IsSuccess);
        Assert.Equal(UserStatus.Suspended, user.Status);
        Assert.Equal(AccountErrors.Suspended.Code, user.CancelDeletion(NowUtc.AddDays(1)).Error.Code);
        user.Reactivate();
        Assert.Equal(UserStatus.PendingDeletion, user.Status);
        Assert.True(user.CancelDeletion(NowUtc.AddDays(1)).IsSuccess);
    }

    [Theory]
    [InlineData(true, UserStatus.Active, "Legal.AccountDeletion.PlatformOperator")]
    [InlineData(false, UserStatus.PendingDeletion, "Legal.AccountDeletion.AlreadyPending")]
    [InlineData(false, UserStatus.Suspended, "Identity.Account.Suspended")]
    public void Self_deletion_policy_rejects_protected_states(bool platformOperator, UserStatus status, string code)
    {
        var row = new UserAccountRow(Guid.CreateVersion7(), null, "es-AR", "America/Argentina/Buenos_Aires",
            status, platformOperator, null, null);
        Assert.Equal(code, AccountDeletionPolicy.CheckRequest(row)!.Code);
    }

    [Fact]
    public void Only_verified_destinations_say_who_invited_the_account_and_each_one_counts_once()
    {
        var contact = Email.Create("ana@example.test").Value;
        LoginMethodRow Method(LoginMethodType type, string value, bool verified = true, Email? contactEmail = null) =>
            new(Guid.CreateVersion7(), type, value, IsPrimary: false, verified ? NowUtc : null, null, contactEmail);

        var destinations = AccountDeletionPolicy.VerifiedDestinations(
        [
            Method(LoginMethodType.Phone, "+5491112345678"),
            Method(LoginMethodType.Email, "ana@example.test"),
            Method(LoginMethodType.Google, "google-subject", contactEmail: contact),
            Method(LoginMethodType.Google, "google-without-contact"),
            Method(LoginMethodType.Email, "sin-probar@example.test", verified: false),
            Method(LoginMethodType.Phone, "+5491187654321", verified: false),
        ]);

        Assert.Equal(["+5491112345678", "ana@example.test"], destinations.Select(destination => destination.Value));
    }
}
