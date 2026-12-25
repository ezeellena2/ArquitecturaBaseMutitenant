using System.Net;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Security;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Authentication;
using ArquitecturaBaseMultitenant.Domain.Legal;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using ArquitecturaBaseMultitenant.Infrastructure.BackgroundJobs;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using OpenIddict.EntityFrameworkCore.Models;
using static OpenIddict.Abstractions.OpenIddictConstants;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Legal;

/// <summary>
/// La purga diaria de identidad (ADR 0062) se lleva una fila de la cuenta en el medio de la cancelación o del cierre de su baja. Las dos
/// terminan igual, sin chocar, y no dejan nada de lo que tenían que borrar.
/// </summary>
[Collection(ApiTestGroup.Name)]
public sealed class AccountDeletionPurgeRaceTests(ApiFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>La persona entró dos veces durante la gracia: cancela con la segunda prueba cuando la primera ya venció.</summary>
    [Fact]
    public async Task Cancelling_the_deletion_does_not_conflict_with_the_daily_purge_of_an_expired_proof()
    {
        var race = new CleanupRace();
        await using var host = Host(race);
        using var client = host.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        var account = await AccountJourney.RegisterAsync(factory, client, Ct);
        var nowUtc = Now();
        var secrets = host.Services.GetRequiredService<ISecureTokenGenerator>();
        var secret = secrets.Generate();
        var expired = AccountDeletionCancelTicket.Issue(account.UserId, secrets.Hash(secrets.Generate()), nowUtc.AddMinutes(-6), "/invitacion");
        var used = AccountDeletionCancelTicket.Issue(account.UserId, secrets.Hash(secret), nowUtc, "/invitacion");
        await InTransactionAsync(host.Services, async (services, ct) =>
        {
            Assert.True((await services.GetRequiredService<IUserRepository>()
                .RequestDeletionAsync(account.UserId, "Prueba", nowUtc, 30, ct)).IsSuccess);
            services.GetRequiredService<ApplicationDbContext>().AccountDeletionCancelTickets.AddRange(expired, used);
        });
        var purged = ArmPurge(race, host.Services, "AccountDeletionCancelTickets", account.UserId, expired);
        client.DefaultRequestHeaders.Authorization = null;

        using var cancelled = await AccountJourney.PostAsync(client, "/api/auth/deletion/cancel", new { cancelTicket = secret }, Ct);

        Assert.True(cancelled.StatusCode == HttpStatusCode.OK, await cancelled.Content.ReadAsStringAsync(Ct));
        Assert.True(purged.IsCompletedSuccessfully && await purged, "La purga no borró la prueba vencida en el medio.");
        await using var scope = factory.Services.CreateAsyncScope();
        Assert.Equal([used.Id], await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().AccountDeletionCancelTickets
            .AsNoTracking().Where(ticket => ticket.UserId == account.UserId).Select(ticket => ticket.Id).ToArrayAsync(Ct));
    }

    /// <summary>Las cuatro tablas de la cuenta que borran las dos. La baja se lleva también lo que la purga todavía conserva.</summary>
    [Theory]
    [InlineData("LoginCodes")]
    [InlineData("AccountDeletionCancelTickets")]
    [InlineData("OpenIddictTokens")]
    [InlineData("OpenIddictAuthorizations")]
    public async Task Closing_the_account_does_not_conflict_with_the_daily_purge_of_an_old_credential(string table)
    {
        var race = new CleanupRace();
        await using var host = Host(race);
        var userId = Guid.Empty;
        await InTransactionAsync(host.Services, async (services, ct) =>
            userId = (await services.GetRequiredService<IUserRepository>().CreateAsync(null, "es-AR", "UTC", ct)).Id);
        var (old, current) = Credentials(table, userId, Now());
        await InTransactionAsync(host.Services, (services, _) =>
        {
            services.GetRequiredService<ApplicationDbContext>().AddRange(old, current);
            return Task.CompletedTask;
        });
        var purged = ArmPurge(race, host.Services, table, userId, old);

        await InTransactionAsync(host.Services, (services, ct) =>
            services.GetRequiredService<IAccountDeletionRepository>().PurgeCredentialsAsync(userId, ct));

        Assert.True(purged.IsCompletedSuccessfully && await purged, "La purga no borró la credencial vieja en el medio.");
        Assert.False(await ExistsAsync(current));
    }

    private static (object Old, object Current) Credentials(string table, Guid userId, DateTime nowUtc)
    {
        return table switch
        {
            "LoginCodes" => (Code(nowUtc.AddDays(-31)), Code(nowUtc)),
            "AccountDeletionCancelTickets" => (Ticket(nowUtc.AddMinutes(-6)), Ticket(nowUtc)),
            "OpenIddictTokens" => (Token(nowUtc.AddDays(-75)), Token(nowUtc)),
            "OpenIddictAuthorizations" => (Authorization(nowUtc.AddDays(-75)), Authorization(nowUtc)),
            _ => throw new ArgumentOutOfRangeException(nameof(table)),
        };

        LoginCode Code(DateTime atUtc) => LoginCode.Issue(
            LoginCodeDestination.ForEmail(Email.Create($"purga-{Guid.NewGuid():N}@example.test").Value),
            LoginCodePurpose.VerifyDestination, userId, "hash", atUtc, TimeSpan.FromMinutes(10), maxAttempts: 3);

        AccountDeletionCancelTicket Ticket(DateTime atUtc) =>
            AccountDeletionCancelTicket.Issue(userId, $"hash-{Guid.NewGuid():N}", atUtc, "/invitacion");

        OpenIddictEntityFrameworkCoreToken<Guid> Token(DateTime atUtc) => new()
        {
            Id = Guid.NewGuid(),
            Subject = userId.ToString("D"),
            Type = TokenTypeIdentifiers.RefreshToken,
            Status = Statuses.Valid,
            CreationDate = atUtc,
            ExpirationDate = atUtc.AddDays(30),
        };

        OpenIddictEntityFrameworkCoreAuthorization<Guid> Authorization(DateTime atUtc) => new()
        {
            Id = Guid.NewGuid(),
            Subject = userId.ToString("D"),
            Type = AuthorizationTypes.AdHoc,
            Status = Statuses.Revoked,
            CreationDate = atUtc,
        };
    }

    /// <summary>La corrida de las 03:10 entera, en el medio. La tarea dice si se llevó esa fila; sin terminar, nunca corrió.</summary>
    private Task<bool> ArmPurge(CleanupRace race, IServiceProvider services, string table, Guid userId, object row)
    {
        var purged = new TaskCompletionSource<bool>();
        race.Arm(table, userId, async () =>
        {
            await ActivatorUtilities.CreateInstance<IdentityRetentionJob>(services).RunAsync(Ct);
            purged.SetResult(!await ExistsAsync(row));
        });
        return purged.Task;
    }

    private WebApplicationFactory<Program> Host(CleanupRace race) => factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(
        services => services.AddDbContext<ApplicationDbContext>(options => options.AddInterceptors(race))));

    private static async Task InTransactionAsync(IServiceProvider provider, Func<IServiceProvider, CancellationToken, Task> work)
    {
        await using var scope = provider.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
        {
            await work(scope.ServiceProvider, ct);
            return Result.Success();
        }, CommitPolicy.OnSuccess, Ct);
    }

    private async Task<bool> ExistsAsync(object row)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var database = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        return await database.FindAsync(row.GetType(), [database.Entry(row).Property("Id").CurrentValue], Ct) is not null;
    }

    private DateTime Now() => factory.Services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
}
