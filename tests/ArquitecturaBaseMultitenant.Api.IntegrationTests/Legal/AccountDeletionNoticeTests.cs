using System.Net;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Legal;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Users;
using ArquitecturaBaseMultitenant.Infrastructure.BackgroundJobs;
using ArquitecturaBaseMultitenant.Infrastructure.Identity;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Seed;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Legal;

/// <summary>
/// El aviso que cumple cada baja a su hora (trabajo 2), en una base propia y con RabbitMQ de verdad: nadie recorre las cuentas por reloj.
/// </summary>
[Collection(ApiTestGroup.Name)]
public sealed class AccountDeletionNoticeTests
{
    private const string Contract = "identity.process-account-deletion";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>
    /// Pedir la baja deja un aviso para su fecha. Cancelarla no lo borra: cuando llega, no encuentra nada que hacer. Una baja nueva deja el
    /// suyo, y el viejo no la adelanta.
    /// </summary>
    [Fact]
    public async Task Each_request_leaves_a_notice_for_its_date_and_an_old_one_never_brings_a_deletion_forward()
    {
        await using var factory = await StartAsync();
        using var client = Client(factory);
        var account = await AccountJourney.RegisterAsync(factory, client, Ct);
        using (var requested = await AccountJourney.PostAsync(client, "/api/me/deletion", new { reason = "Prueba del aviso" }, Ct))
            Assert.Equal(HttpStatusCode.OK, requested.StatusCode);
        var first = Assert.Single(await NoticesAsync(factory, account.UserId));
        var scheduledForUtc = (await FindAsync(factory, account.UserId)).DeletionScheduledForUtc!.Value;
        Assert.InRange(first.Message.DueUtc, scheduledForUtc, scheduledForUtc.AddSeconds(1));
        Assert.InRange(first.DeliverAtUtc, scheduledForUtc, scheduledForUtc.AddMinutes(1));
        // Al arrancar otra copia no se suma otro para la misma fecha.
        await RecoverAsync(factory);
        Assert.Single(await NoticesAsync(factory, account.UserId));

        // Llegó su hora.
        var delivered = first.Message with { DueUtc = Now(factory) };
        await ChangeAsync(factory, account.UserId, user => user.CancelDeletion(Now(factory)));
        Assert.True((await DueDeletions.ConsumeAsync(factory.Services, delivered, Ct)).IsSuccess);
        Assert.Equal(UserStatus.Active, (await FindAsync(factory, account.UserId)).Status);
        Assert.Single(await NoticesAsync(factory, account.UserId));

        // Otra baja, más adelante: el aviso viejo no la toca y no deja otro para esa fecha.
        await ChangeAsync(factory, account.UserId, user => user.RequestDeletion("Segunda baja", Now(factory).AddDays(5), 30));
        await RecoverAsync(factory);
        Assert.Equal(2, (await NoticesAsync(factory, account.UserId)).Count);
        Assert.True((await DueDeletions.ConsumeAsync(factory.Services, delivered, Ct)).IsSuccess);
        Assert.Equal(UserStatus.PendingDeletion, (await FindAsync(factory, account.UserId)).Status);
        Assert.Equal(2, (await NoticesAsync(factory, account.UserId)).Count);
    }

    /// <summary>
    /// La pidió la versión anterior, que no dejaba aviso, o RabbitMQ perdió la cola: al arrancar una copia vuelve uno solo por cuenta, aunque
    /// arranquen varias. Cuando llega la fecha, la cola borra la cuenta.
    /// </summary>
    [Fact]
    public async Task Starting_a_copy_leaves_the_missing_notices_once_and_the_queue_deletes_the_account_on_its_date()
    {
        await using var factory = await StartAsync();
        using var client = Client(factory);
        var account = await AccountJourney.RegisterAsync(factory, client, Ct);
        await ChangeAsync(factory, account.UserId, user => user.RequestDeletion("Baja de la versión anterior", Now(factory), 30));
        Assert.Empty(await NoticesAsync(factory, account.UserId));

        await Task.WhenAll(RecoverAsync(factory), RecoverAsync(factory));
        await RecoverAsync(factory);
        // Dos copias que miran en el mismo instante pueden dejar dos. Repetirlo no hace nada, y la siguiente ya no suma.
        var left = (await NoticesAsync(factory, account.UserId)).Count;
        Assert.InRange(left, 1, 2);
        await RecoverAsync(factory);
        Assert.Equal(left, (await NoticesAsync(factory, account.UserId)).Count);

        await using (var admin = NpgsqlDataSource.Create(factory.AdminConnectionString))
        await using (var expire = admin.CreateCommand("""
            UPDATE identity."AspNetUsers" SET "DeletionScheduledForUtc" = now() - interval '1 minute' WHERE "Id" = $1
            """))
        {
            expire.Parameters.AddWithValue(account.UserId);
            Assert.Equal(1, await expire.ExecuteNonQueryAsync(Ct));
        }

        await RecoverAsync(factory);
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        limit.CancelAfter(TimeSpan.FromSeconds(60));
        while ((await FindAsync(factory, account.UserId)).Status != UserStatus.Deleted) await Task.Delay(100, limit.Token);
    }

    /// <summary>
    /// Dos entregas a la vez: una borra la cuenta y la otra la encuentra tomada. Lo que quede guardado, para cuando venza la reserva o para
    /// mirar otra vez enseguida, no encuentra nada que hacer.
    /// </summary>
    [Fact]
    public async Task Two_deliveries_at_once_delete_the_account_once()
    {
        await using var factory = await StartAsync();
        using var client = Client(factory);
        var account = await AccountJourney.RegisterAsync(factory, client, Ct);
        await ChangeAsync(factory, account.UserId, user => user.RequestDeletion("Dos entregas", Now(factory).AddDays(-31), 30));
        var notice = new ProcessAccountDeletion(AccountDeletionStage.Account, account.UserId, Now(factory));

        var delivered = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => DueDeletions.ConsumeAsync(factory.Services, notice, Ct)));

        Assert.All(delivered, result => Assert.True(result.IsSuccess));
        Assert.Equal(UserStatus.Deleted, (await FindAsync(factory, account.UserId)).Status);
        var left = await NoticesAsync(factory, account.UserId);
        Assert.All(left, again => Assert.InRange(again.Message.DueUtc, notice.DueUtc.AddSeconds(20), notice.DueUtc.AddMinutes(16)));
        foreach (var again in left)
            Assert.True((await DueDeletions.ConsumeAsync(factory.Services, again.Message with { DueUtc = Now(factory) }, Ct)).IsSuccess);
        Assert.Equal(left.Count, (await NoticesAsync(factory, account.UserId)).Count);
    }

    /// <summary>
    /// Alguien está escribiendo en la cuenta justo cuando llega su hora: el aviso no se queda esperando ni se da por hecho. Deja otro para
    /// enseguida, y ese cumple la baja.
    /// </summary>
    [Fact]
    public async Task An_account_somebody_is_writing_on_is_looked_at_again_shortly()
    {
        await using var factory = await StartAsync();
        using var client = Client(factory);
        var account = await AccountJourney.RegisterAsync(factory, client, Ct);
        await ChangeAsync(factory, account.UserId, user => user.RequestDeletion("Cuenta ocupada", Now(factory).AddDays(-31), 30));
        var notice = new ProcessAccountDeletion(AccountDeletionStage.Account, account.UserId, Now(factory));
        await using (var admin = NpgsqlDataSource.Create(factory.AdminConnectionString))
        await using (var connection = await admin.OpenConnectionAsync(Ct))
        await using (var writing = await connection.BeginTransactionAsync(Ct))
        {
            await using var hold = new NpgsqlCommand("""SELECT 1 FROM identity."AspNetUsers" WHERE "Id" = $1 FOR UPDATE""", connection, writing);
            hold.Parameters.AddWithValue(account.UserId);
            Assert.NotNull(await hold.ExecuteScalarAsync(Ct));

            Assert.True((await DueDeletions.ConsumeAsync(factory.Services, notice, Ct)).IsSuccess);
        }

        Assert.Equal(UserStatus.PendingDeletion, (await FindAsync(factory, account.UserId)).Status);
        var again = Assert.Single(await NoticesAsync(factory, account.UserId)).Message;
        Assert.InRange(again.DueUtc, notice.DueUtc.AddSeconds(20), notice.DueUtc.AddMinutes(1));
        Assert.True((await DueDeletions.ConsumeAsync(factory.Services, again with { DueUtc = Now(factory) }, Ct)).IsSuccess);
        Assert.Equal(UserStatus.Deleted, (await FindAsync(factory, account.UserId)).Status);
    }

    private static async Task<ApiFactory> StartAsync()
    {
        var factory = new ApiFactory { BackgroundJobs = false };
        await factory.InitializeAsync();
        await factory.Services.SeedDatabaseAsync(Ct);
        return factory;
    }

    private static HttpClient Client(ApiFactory factory) => factory.CreateClient(new WebApplicationFactoryClientOptions
    {
        BaseAddress = new Uri("https://localhost"),
        AllowAutoRedirect = false,
    });

    private static DateTime Now(ApiFactory factory) => factory.Services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;

    private static Task<IReadOnlyList<(ProcessAccountDeletion Message, DateTime DeliverAtUtc)>> NoticesAsync(ApiFactory factory, Guid userId) =>
        ScheduledNotices.ListAsync<ProcessAccountDeletion>(factory, Contract, notice => notice.SubjectId == userId, Ct);

    /// <summary>Lo que hace cada copia al arrancar, y cuando vuelve RabbitMQ.</summary>
    private static Task RecoverAsync(ApiFactory factory) =>
        ActivatorUtilities.CreateInstance<AccountDeletionSafetyNetParticipant>(factory.Services).RunAsync(null, Ct);

    private static async Task<ApplicationUser> FindAsync(ApiFactory factory, Guid userId)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Users.IgnoreQueryFilters().AsNoTracking()
            .SingleAsync(user => user.Id == userId, Ct);
    }

    private static async Task ChangeAsync(ApiFactory factory, Guid userId, Func<ApplicationUser, Result> change)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
        {
            var changed = change(await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Users.SingleAsync(user => user.Id == userId, ct));
            Assert.True(changed.IsSuccess);
            return Result.Success();
        }, CommitPolicy.OnSuccess, Ct);
    }
}
