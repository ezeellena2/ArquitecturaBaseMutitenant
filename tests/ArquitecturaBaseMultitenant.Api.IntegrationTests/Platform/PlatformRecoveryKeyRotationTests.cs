using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Authentication;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Platform;

/// <summary>
/// KAN-53 (ADR 0060): los códigos de recuperación de operadores usan la clave HMAC dedicada
/// <c>Authentication:PlatformRecovery:HashKey</c> al emitir, aceptan claves anteriores vía <c>PreviousKeys</c> durante
/// la rotación y conservan el respaldo transitorio de <c>Authentication:LoginCode:HashKey</c> durante un despliegue.
/// </summary>
[Collection(ApiTestGroup.Name)]
public sealed class PlatformRecoveryKeyRotationTests(ApiFactory factory)
{
    private const string PlatformReturn = "/connect/authorize?access=platform";
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task New_recovery_codes_are_hashed_with_platform_recovery_key_and_not_login_code_key()
    {
        var recoveryKey = NewKey();
        var loginCodeKey = NewKey();
        await using var host = HostWithKeys(recoveryKey, loginCodeKey);
        using var client = Client(host);

        var (userId, email) = await CreateOperatorAsync(host);
        var codes = await CompleteSetupAndCaptureRecoveryCodesAsync(host, client, email);
        Assert.Equal(8, codes.Length);

        await using var scope = host.Services.CreateAsyncScope();
        var storedHashes = await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().PlatformRecoveryCodes
            .AsNoTracking()
            .Where(code => code.UserId == userId)
            .Select(code => code.CodeHash)
            .ToArrayAsync(Ct);

        Assert.Equal(8, storedHashes.Length);
        var expectedFirst = ComputeHash(recoveryKey, userId, codes[0]);
        var wrongLoginCodeHash = ComputeHash(loginCodeKey, userId, codes[0]);
        Assert.Contains(expectedFirst, storedHashes);
        Assert.DoesNotContain(wrongLoginCodeHash, storedHashes);
    }

    [Fact]
    public async Task Rotated_recovery_key_accepts_existing_codes_via_previous_keys_and_marks_them_used_once()
    {
        var keyV1 = NewKey();
        var keyV2 = NewKey();
        var loginKey1 = NewKey();
        var loginKey2 = NewKey();

        string[] codes;
        Guid userId;
        string email;
        await using (var hostV1 = HostWithKeys(keyV1, loginKey1))
        {
            using var setupClient = Client(hostV1);
            (userId, email) = await CreateOperatorAsync(hostV1);
            codes = await CompleteSetupAndCaptureRecoveryCodesAsync(hostV1, setupClient, email);
        }

        // Sin keyV1 en PreviousKeys ni en LoginCode:HashKey, el código emitido antes no verifica y queda sin consumir.
        await using (var hostWithoutPrevious = HostWithKeys(keyV2, loginKey2))
        {
            using var rejectedClient = Client(hostWithoutPrevious);
            using (var first = await FirstFactorAsync(hostWithoutPrevious, rejectedClient, email))
                Assert.Equal(HttpStatusCode.OK, first.StatusCode);
            using var rejected = await PlatformFactorJourney.PostAsync(hostWithoutPrevious.Services, rejectedClient,
                PlatformFactorJourney.Path + "/verify", new { method = "recoveryCode", code = codes[0] }, Ct);
            Assert.Equal(HttpStatusCode.BadRequest, rejected.StatusCode);
            Assert.Equal(TwoFactorErrors.RecoveryInvalidCode, (await JsonAsync(rejected)).GetProperty("code").GetString());
        }

        // Con keyV2 como activa y keyV1 en PreviousKeys, el código previo entra una sola vez.
        await using var hostV2 = HostWithKeys(keyV2, loginKey2, previousKeys: [keyV1]);
        using (var rotatedClient = Client(hostV2))
        {
            using (var first = await FirstFactorAsync(hostV2, rotatedClient, email))
                Assert.Equal(HttpStatusCode.OK, first.StatusCode);
            using var verified = await PlatformFactorJourney.PostAsync(hostV2.Services, rotatedClient,
                PlatformFactorJourney.Path + "/verify", new { method = "recoveryCode", code = codes[0] }, Ct);
            Assert.Equal(HttpStatusCode.OK, verified.StatusCode);
            Assert.Equal("authorize", (await JsonAsync(verified)).GetProperty("next").GetString());
        }

        await using (var scope = hostV2.Services.CreateAsyncScope())
        {
            var expectedHash = ComputeHash(keyV1, userId, codes[0]);
            var row = await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().PlatformRecoveryCodes
                .AsNoTracking()
                .SingleAsync(code => code.UserId == userId && code.CodeHash == expectedHash, Ct);
            Assert.NotNull(row.UsedAtUtc);
        }

        // Reusar el mismo código ya consumido vuelve a rechazarse.
        using (var replayClient = Client(hostV2))
        {
            using (var first = await FirstFactorAsync(hostV2, replayClient, email))
                Assert.Equal(HttpStatusCode.OK, first.StatusCode);
            using var replayed = await PlatformFactorJourney.PostAsync(hostV2.Services, replayClient,
                PlatformFactorJourney.Path + "/verify", new { method = "recoveryCode", code = codes[0] }, Ct);
            Assert.Equal(HttpStatusCode.BadRequest, replayed.StatusCode);
            Assert.Equal(TwoFactorErrors.RecoveryInvalidCode, (await JsonAsync(replayed)).GetProperty("code").GetString());
        }
    }

    [Fact]
    public async Task Legacy_recovery_code_issued_with_login_code_key_verifies_during_transition_deployment()
    {
        var dedicatedRecoveryKey = NewKey();
        var legacyLoginKey = NewKey();
        await using var host = HostWithKeys(dedicatedRecoveryKey, legacyLoginKey);
        using var setupClient = Client(host);

        var (userId, email) = await CreateOperatorAsync(host);
        _ = await CompleteSetupAndCaptureRecoveryCodesAsync(host, setupClient, email);

        const string legacyCode = "LEGA-CY23";
        var legacyHash = ComputeHash(legacyLoginKey, userId, legacyCode);
        await using (var scope = host.Services.CreateAsyncScope())
        {
            var services = scope.ServiceProvider;
            var saved = await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
            {
                services.GetRequiredService<ApplicationDbContext>().Add(PlatformRecoveryCode.Issue(
                    userId, legacyHash, services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime));
                return Task.FromResult(Result.Success());
            }, CommitPolicy.OnSuccess, Ct);
            Assert.True(saved.IsSuccess);
        }

        using var browser = Client(host);
        using (var first = await FirstFactorAsync(host, browser, email))
            Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        using (var verified = await PlatformFactorJourney.PostAsync(host.Services, browser,
            PlatformFactorJourney.Path + "/verify", new { method = "recoveryCode", code = legacyCode }, Ct))
        {
            Assert.Equal(HttpStatusCode.OK, verified.StatusCode);
            Assert.Equal("authorize", (await JsonAsync(verified)).GetProperty("next").GetString());
        }

        await using (var scope = host.Services.CreateAsyncScope())
        {
            var row = await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().PlatformRecoveryCodes
                .AsNoTracking()
                .SingleAsync(code => code.UserId == userId && code.CodeHash == legacyHash, Ct);
            Assert.NotNull(row.UsedAtUtc);
        }

        using var replayBrowser = Client(host);
        using (var first = await FirstFactorAsync(host, replayBrowser, email))
            Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        using var replayed = await PlatformFactorJourney.PostAsync(host.Services, replayBrowser,
            PlatformFactorJourney.Path + "/verify", new { method = "recoveryCode", code = legacyCode }, Ct);
        Assert.Equal(HttpStatusCode.BadRequest, replayed.StatusCode);
        Assert.Equal(TwoFactorErrors.RecoveryInvalidCode, (await JsonAsync(replayed)).GetProperty("code").GetString());
    }

    [Fact]
    public void Invalid_platform_recovery_key_or_previous_key_is_rejected_at_startup()
    {
        const string invalidPrimarySentinel = "invalid-primary-recovery-key-sentinel";
        using var badPrimary = factory.WithWebHostBuilder(builder =>
            builder.UseSetting("Authentication:PlatformRecovery:HashKey", invalidPrimarySentinel));
        var primaryException = Assert.ThrowsAny<Exception>(() => badPrimary.CreateClient());
        Assert.Contains("HashKey", primaryException.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain(invalidPrimarySentinel, primaryException.ToString(), StringComparison.Ordinal);

        const string invalidPreviousSentinel = "invalid-previous-recovery-key-sentinel";
        using var badPrevious = factory.WithWebHostBuilder(builder =>
            builder.UseSetting("Authentication:PlatformRecovery:PreviousKeys:0", invalidPreviousSentinel));
        var previousException = Assert.ThrowsAny<Exception>(() => badPrevious.CreateClient());
        Assert.Contains("PreviousKeys[0]", previousException.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain(invalidPreviousSentinel, previousException.ToString(), StringComparison.Ordinal);
    }

    private WebApplicationFactory<Program> HostWithKeys(string recoveryKey, string loginCodeKey,
        string[]? previousKeys = null) =>
        factory.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("Authentication:PlatformRecovery:HashKey", recoveryKey);
            builder.UseSetting("Authentication:LoginCode:HashKey", loginCodeKey);
            if (previousKeys is { Length: > 0 })
            {
                for (var index = 0; index < previousKeys.Length; index++)
                    builder.UseSetting($"Authentication:PlatformRecovery:PreviousKeys:{index}", previousKeys[index]);
            }
        });

    private static async Task<(Guid UserId, string Email)> CreateOperatorAsync(WebApplicationFactory<Program> host)
    {
        using var client = Client(host);
        var account = await AccountJourney.RegisterAsync(host, client, Ct);
        await PlatformOperators.GrantAsync(host.Services, account.UserId,
            [PlatformPermissions.Accounts.Read, PlatformPermissions.Operators.Manage], Ct);
        return (account.UserId, account.Email.Value);
    }

    private async Task<string[]> CompleteSetupAndCaptureRecoveryCodesAsync(WebApplicationFactory<Program> host,
        HttpClient client, string email)
    {
        using (var first = await FirstFactorAsync(host, client, email))
            Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        string secret;
        using (var challenge = await client.GetAsync(PlatformFactorJourney.Path, Ct))
        {
            Assert.Equal(HttpStatusCode.OK, challenge.StatusCode);
            secret = (await JsonAsync(challenge)).GetProperty("secret").GetString()!;
        }

        using (var verified = await PlatformFactorJourney.PostAsync(host.Services, client,
            PlatformFactorJourney.Path + "/verify",
            new { method = "authenticator", code = PlatformFactorJourney.Code(secret, host.Services) }, Ct))
            Assert.Equal(HttpStatusCode.OK, verified.StatusCode);

        string[] codes;
        using (var challenge = await client.GetAsync(PlatformFactorJourney.Path, Ct))
        {
            Assert.Equal(HttpStatusCode.OK, challenge.StatusCode);
            codes = (await JsonAsync(challenge)).GetProperty("recoveryCodes").EnumerateArray()
                .Select(value => value.GetString()!)
                .ToArray();
        }

        using (var completed = await PlatformFactorJourney.PostAsync(host.Services, client,
            PlatformFactorJourney.Path + "/complete", new { savedRecoveryCodes = true }, Ct))
            Assert.Equal(HttpStatusCode.OK, completed.StatusCode);

        return codes;
    }

    private async Task<HttpResponseMessage> FirstFactorAsync(WebApplicationFactory<Program> host, HttpClient client,
        string email)
    {
        await using (var connection = new NpgsqlConnection(factory.AdminConnectionString))
        {
            await connection.OpenAsync(Ct);
            await using var command = new NpgsqlCommand("""
                UPDATE identity."LoginCodes" SET "CreatedAtUtc" = "CreatedAtUtc" - interval '1 hour' WHERE "Destination" = @email
                """, connection);
            command.Parameters.AddWithValue("email", email);
            await command.ExecuteNonQueryAsync(Ct);
        }

        using (var requested = await AccountJourney.PostAsync(client, "/api/auth/login-code", new { email }, Ct))
            Assert.Equal(HttpStatusCode.Accepted, requested.StatusCode);
        var code = await PickupCodeReader.ReadAsync(host.Services, email, Ct);
        return await AccountJourney.PostAsync(client, "/api/auth/login-code/verify",
            new { email, code, returnUrl = PlatformReturn }, Ct);
    }

    private static HttpClient Client(WebApplicationFactory<Program> host) =>
        host.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });

    private static string NewKey() => Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));

    private static string ComputeHash(string base64Key, Guid userId, string normalizedCode)
    {
        var message = Encoding.UTF8.GetBytes(string.Join('\n', userId.ToString("N"), "PlatformRecoveryCode", normalizedCode));
        return Convert.ToHexString(HMACSHA256.HashData(Convert.FromBase64String(base64Key), message));
    }

    private static async Task<JsonElement> JsonAsync(HttpResponseMessage response)
    {
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Ct));
        return document.RootElement.Clone();
    }
}
