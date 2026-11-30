using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using ArquitecturaBaseMultitenant.Infrastructure.Identity.OpenIddict;
using Microsoft.Extensions.Configuration;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Identity;

/// <summary>
/// KAN-37: protege los bytes del PFX decodificado en <see cref="CertificateLoader"/> limpiando el buffer de memoria al
/// cargar el certificado o al fallar la contraseña, sin filtrar secretos en los errores.
/// </summary>
public sealed class CertificateLoaderTests
{
    [Fact]
    public void Load_loads_ephemeral_pfx_from_base64_and_zeroes_memory()
    {
        const string Password = "ephemeral-pfx-password-test";
        var pfxBytes = CreateEphemeralPfx(Password, "CN=openiddict-loader-valid");
        var pfxCopy = (byte[])pfxBytes.Clone();
        var base64 = Convert.ToBase64String(pfxBytes);

        try
        {
            var configuration = BuildConfiguration("Signing", base64, Password);
            using var loaded = CertificateLoader.Load(configuration, "Signing");

            Assert.True(loaded.HasPrivateKey);
            Assert.Equal("CN=openiddict-loader-valid", loaded.Subject);

            using var clearedLoaded = CertificateLoader.LoadPkcs12AndClear(pfxCopy, Password);
            Assert.True(clearedLoaded.HasPrivateKey);
            Assert.All(pfxCopy, value => Assert.Equal(0, value));
        }
        finally
        {
            CryptographicOperations.ZeroMemory(pfxBytes);
        }
    }

    [Fact]
    public void Load_with_wrong_password_throws_without_leaking_secrets_and_zeroes_memory()
    {
        const string CorrectPassword = "correct-pfx-password-secret";
        const string WrongPassword = "wrong-pfx-password-secret";
        var pfxBytes = CreateEphemeralPfx(CorrectPassword, "CN=openiddict-loader-wrong-pwd");
        var pfxCopy = (byte[])pfxBytes.Clone();
        var base64 = Convert.ToBase64String(pfxBytes);

        try
        {
            var configuration = BuildConfiguration("Encryption", base64, WrongPassword);

            var loadError = Assert.ThrowsAny<CryptographicException>(
                () => CertificateLoader.Load(configuration, "Encryption"));
            AssertDoesNotContainSecrets(loadError, base64, WrongPassword, CorrectPassword);

            var clearError = Assert.ThrowsAny<CryptographicException>(
                () => CertificateLoader.LoadPkcs12AndClear(pfxCopy, WrongPassword));
            AssertDoesNotContainSecrets(clearError, base64, WrongPassword, CorrectPassword);
            Assert.All(pfxCopy, value => Assert.Equal(0, value));
        }
        finally
        {
            CryptographicOperations.ZeroMemory(pfxBytes);
        }
    }

    [Fact]
    public void Load_with_invalid_base64_throws_without_leaking_input()
    {
        const string InvalidBase64 = "not-valid-base64-secret-material!!!";
        const string Password = "unused-pfx-password-secret";
        var configuration = BuildConfiguration("Signing", InvalidBase64, Password);

        var error = Assert.Throws<InvalidOperationException>(
            () => CertificateLoader.Load(configuration, "Signing"));

        Assert.Contains("Authentication:Certificates:Signing:Base64", error.Message, StringComparison.Ordinal);
        AssertDoesNotContainSecrets(error, InvalidBase64, Password);
    }

    private static IConfiguration BuildConfiguration(string purpose, string base64, string password) =>
        new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                [$"{CertificateLoader.CertificatesSection}:{purpose}:Base64"] = base64,
                [$"{CertificateLoader.CertificatesSection}:{purpose}:Password"] = password,
            })
            .Build();

    private static byte[] CreateEphemeralPfx(string password, string subject)
    {
        using var rsa = RSA.Create(2048);
        var request = new CertificateRequest(subject, rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        var now = TimeProvider.System.GetUtcNow();
        using var certificate = request.CreateSelfSigned(now.AddMinutes(-5), now.AddDays(1));
        return certificate.Export(X509ContentType.Pkcs12, password);
    }

    private static void AssertDoesNotContainSecrets(Exception error, params string[] secrets)
    {
        var details = error.ToString();
        foreach (var secret in secrets)
        {
            Assert.DoesNotContain(secret, details, StringComparison.Ordinal);
        }
    }
}
