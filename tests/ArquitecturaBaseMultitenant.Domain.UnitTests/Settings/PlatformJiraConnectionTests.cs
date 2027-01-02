using ArquitecturaBaseMultitenant.Domain.Settings;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;

namespace ArquitecturaBaseMultitenant.Domain.UnitTests.Settings;

/// <summary>La cuenta técnica solo se utiliza en el sitio que se comprobó. Una renovación no cambia su identidad.</summary>
public sealed class PlatformJiraConnectionTests
{
    private static readonly DateTime Now = new(2026, 12, 30, 14, 0, 0, DateTimeKind.Utc);
    private const string Site = "https://equipo.atlassian.net";
    private static readonly Email Address = Email.Create("servicio@example.test").Value;

    [Theory]
    [InlineData("http://equipo.atlassian.net")]
    [InlineData("https://equipo.atlassian.net.example.test")]
    [InlineData("https://usuario@equipo.atlassian.net")]
    [InlineData("https://equipo.atlassian.net:8443")]
    [InlineData("https://equipo.atlassian.net/ruta/..")]
    [InlineData("https://equipo.atlassian.net/?datos=1")]
    [InlineData("https://equipo.atlassian.net/#fin")]
    [InlineData("https://127.0.0.1")]
    [InlineData("https://atlassian.net")]
    public void Rejects_an_invalid_site_before_attempting_to_use_the_account(string value) =>
        Assert.Null(PlatformJiraConnection.NormalizeSite(value));

    [Theory]
    [InlineData("ATSTT-ficticia", "persona@example.test", true)]
    [InlineData("ATSTT-ficticia", "persona@serviceaccount.atlassian.com.example.test", true)]
    [InlineData("ATSTT-ficticia", "soporte@ServiceAccount.atlassian.com", false)]
    [InlineData("ATATT-ficticia", "persona@example.test", false)]
    [InlineData("otra-ATSTT", "persona@example.test", false)]
    public void Only_a_service_account_key_requires_the_email_of_that_account(string key, string email, bool expected) =>
        Assert.Equal(expected, PlatformJiraConnection.NeedsServiceAccount(key, Email.Create(email).Value));

    [Fact]
    public void Only_a_successful_test_for_the_same_account_can_replace_the_protected_key()
    {
        var row = PlatformJiraConnection.Create();
        var user = Guid.CreateVersion7();
        Assert.True(row.Activate(Site + "/", Address, "technical", "protected-one", user, Now, Now).IsSuccess);
        Assert.Equal(Site, row.Site);
        Assert.True(row.Activate(Site, Address, "another", "protected-two", user, Now, Now).IsFailure);
        Assert.True(row.Activate("https://otro.atlassian.net", Address, "technical", "protected-two", user, Now, Now).IsFailure);
        Assert.True(row.Activate(Site, Address, "technical", "protected-two", user, Now, Now.AddHours(1)).IsFailure);
        row.RecordCheck(false, Now.AddMinutes(1));
        Assert.False(row.LastTestSucceeded);
        Assert.Equal("protected-one", row.ProtectedKey);
        Assert.Equal(Now, row.ChangedAtUtc);

        var later = Now.AddMinutes(2);
        Assert.True(row.Activate(Site, Address, "technical", "protected-two", user, later, later).IsSuccess);
        Assert.True(row.LastTestSucceeded);
        Assert.Equal("protected-two", row.ProtectedKey);
        Assert.Equal(later, row.ChangedAtUtc);
        Assert.DoesNotContain("protected-two", row.ToString(), StringComparison.Ordinal);
    }
}
