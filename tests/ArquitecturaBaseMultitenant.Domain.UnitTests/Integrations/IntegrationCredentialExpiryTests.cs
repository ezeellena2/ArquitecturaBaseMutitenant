using ArquitecturaBaseMultitenant.Domain.Integrations;

namespace ArquitecturaBaseMultitenant.Domain.UnitTests.Integrations;

public sealed class IntegrationCredentialExpiryTests
{
    [Fact]
    public void Recording_a_notice_is_specific_to_the_credentials_expiry()
    {
        var expiresAtUtc = new DateTime(2027, 1, 15, 12, 0, 0, DateTimeKind.Utc);
        var secret = IntegrationCredentialSecret.Create(Guid.CreateVersion7(), Guid.CreateVersion7(), "prefix77",
            new byte[IntegrationCredentialSecret.HashLength], expiresAtUtc);

        Assert.True(secret.RecordExpiryNotice());
        Assert.False(secret.RecordExpiryNotice());
        Assert.Equal(expiresAtUtc, secret.ExpiryNoticeForUtc);

        secret.Rotate("prefix88", new byte[IntegrationCredentialSecret.HashLength], expiresAtUtc.AddDays(30));

        Assert.True(secret.RecordExpiryNotice());
        Assert.Equal(expiresAtUtc.AddDays(30), secret.ExpiryNoticeForUtc);
        Assert.False(secret.RecordExpiryNotice());
    }
}
