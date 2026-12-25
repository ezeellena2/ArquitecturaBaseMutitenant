using System.Collections.Concurrent;
using System.Data.Common;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Notifications;
using ArquitecturaBaseMultitenant.Application.Services.Auth;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Settings;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.Users;
using ArquitecturaBaseMultitenant.Infrastructure.BackgroundJobs;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Seed;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Identity;

/// <summary>
/// La campana (base de la 12) con una fuente de prueba, por HTTP y con la base real: cada acceso lee la suya, marcar
/// leído vale solo para quien marca y un id que no es de un aviso visible no se guarda.
/// </summary>
[Collection(ApiTestGroup.Name)]
public sealed class NotificationsTests(ApiFactory factory)
{
    private const string Shared = "probe:shared";
    private static readonly DateTime SharedAtUtc = new(2026, 11, 1, 10, 0, 0, DateTimeKind.Utc);
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Each_access_reads_its_bell_and_marking_read_stays_with_the_account_that_marks()
    {
        using var host = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            services.AddScoped<INotificationSource, ProbeSource>()));
        using var consumer = Client(host);
        var person = await AccountJourney.RegisterAsync(host, consumer, Ct);
        using var business = Client(host);
        var owner = await AccountJourney.RegisterAsync(host, business, Ct);
        var tenantId = await OrganizationJourney.StageAsync(factory, owner, "Campana " + Guid.NewGuid().ToString("N")[..8], Ct);
        await AccountJourney.AuthorizeAsync(business, "business", Ct, tenantId);
        using var platform = Client(host);
        var operatorAccount = await AccountJourney.RegisterAsync(host, platform, Ct);
        // Sin los permisos de las fuentes de Plataforma: así la campana trae solo los avisos de la fuente de prueba.
        await PlatformOperators.GrantAsync(host.Services, operatorAccount.UserId, [PlatformPermissions.Audit.Read], Ct);
        await AccountJourney.AuthorizeAsync(platform, "platform", Ct);

        foreach (var (client, userId, access) in new[]
        {
            (consumer, person.UserId, "Consumer"), (business, owner.UserId, "Business"), (platform, operatorAccount.UserId, "Platform"),
        })
        {
            var bell = await BellAsync(client);
            Assert.Equal([Own(userId), Shared], Ids(bell));
            Assert.Equal(2, bell.GetProperty("unread").GetInt32());
            Assert.All(bell.GetProperty("items").EnumerateArray(), item =>
            {
                Assert.Equal(access, item.GetProperty("params").GetProperty("access").GetString());
                Assert.False(item.GetProperty("read").GetBoolean());
            });
        }

        Assert.Equal(HttpStatusCode.NoContent, await MarkAsync(consumer, Shared));
        Assert.Equal(HttpStatusCode.NoContent, await MarkAsync(consumer, Shared));
        // Un aviso de otra cuenta, o un id inventado, no es visible: responde igual y no se guarda.
        Assert.Equal(HttpStatusCode.NoContent, await MarkAsync(consumer, Own(owner.UserId)));
        Assert.Equal(HttpStatusCode.NoContent, await MarkAsync(consumer, "probe:invented"));
        Assert.Equal(HttpStatusCode.NoContent, await MarkAsync(consumer, new string('x', NotificationItem.IdMaxLength + 1)));

        var mine = await BellAsync(consumer);
        Assert.Equal([false, true], mine.GetProperty("items").EnumerateArray().Select(item => item.GetProperty("read").GetBoolean()));
        Assert.Equal(1, mine.GetProperty("unread").GetInt32());
        var theirs = await BellAsync(business);
        Assert.All(theirs.GetProperty("items").EnumerateArray(), item => Assert.False(item.GetProperty("read").GetBoolean()));
        Assert.Equal(2, theirs.GetProperty("unread").GetInt32());

        await using var scope = factory.Services.CreateAsyncScope();
        var database = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var saved = await database.NotificationReads.AsNoTracking()
            .Where(read => read.UserId == person.UserId || read.UserId == owner.UserId).ToListAsync(Ct);
        var row = Assert.Single(saved);
        Assert.Equal((person.UserId, Shared), (row.UserId, row.NotificationId));
    }

    /// <summary>
    /// Revisión de la base de la 12 (punto 8): dos «leído» del mismo aviso a la vez pasan los dos la comprobación antes de
    /// que alguno guarde. Uno choca con el índice único de la base, la violación se traduce y los dos responden 204.
    /// </summary>
    [Fact]
    public async Task Two_marks_at_once_both_answer_no_content_and_save_one_row()
    {
        var race = new ReadRace();
        using var host = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.AddScoped<INotificationSource, ProbeSource>();
            services.AddDbContext<ApplicationDbContext>(options => options.AddInterceptors(race));
        }));
        using var client = Client(host);
        var person = await AccountJourney.RegisterAsync(host, client, Ct);
        race.Arm(person.UserId);

        var marks = await Task.WhenAll(MarkAsync(client, Shared), MarkAsync(client, Shared));

        Assert.Equal([HttpStatusCode.NoContent, HttpStatusCode.NoContent], marks);
        Assert.Equal(2, race.Checks);
        Assert.Equal(UniqueKeys.NotificationRead, Assert.Single(race.Violations));
        await using var scope = factory.Services.CreateAsyncScope();
        Assert.Equal(1, await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().NotificationReads.AsNoTracking()
            .CountAsync(read => read.UserId == person.UserId && read.NotificationId == Shared, Ct));
    }

    [Fact]
    public async Task The_platform_bell_names_each_pending_organization_and_recovery_only_for_who_resolves_them()
    {
        using var reviewer = Client(factory);
        var reviewerAccount = await AccountJourney.RegisterAsync(factory, reviewer, Ct);
        await PlatformOperators.GrantAsync(factory.Services, reviewerAccount.UserId, PlatformOperators.Reduced, Ct);
        await AccountJourney.AuthorizeAsync(reviewer, "platform", Ct);
        using var auditor = Client(factory);
        var auditorAccount = await AccountJourney.RegisterAsync(factory, auditor, Ct);
        await PlatformOperators.GrantAsync(factory.Services, auditorAccount.UserId, [PlatformPermissions.Audit.Read], Ct);
        await AccountJourney.AuthorizeAsync(auditor, "platform", Ct);
        using var person = Client(factory);
        var account = await AccountJourney.RegisterAsync(factory, person, Ct);
        var name = "Pendiente " + Guid.NewGuid().ToString("N")[..8];
        var tenant = await StagePendingAsync(factory, account.UserId, name, dated: true);
        using var anonymous = Client(factory);
        var newEmail = $"campana-{Guid.NewGuid():N}@example.test";
        await RecoveryJourney.SubmitAsync(factory, anonymous, newEmail, account.Email.Value, Ct);
        Guid recoveryId;
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            recoveryId = await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().AccountRecoveryRequests
                .AsNoTracking().Where(request => request.NewMethodValue == newEmail).Select(request => request.Id).SingleAsync(Ct);
        }

        var bell = (await BellAsync(reviewer)).GetProperty("items").EnumerateArray().ToArray();
        var organization = Assert.Single(bell, item => item.GetProperty("id").GetString() == "organizationPending:" + tenant.ToString("N"));
        Assert.Equal("organizationPending", organization.GetProperty("kind").GetString());
        Assert.Equal(name, organization.GetProperty("params").GetProperty("name").GetString());
        Assert.Equal("/plataforma/organizaciones/" + tenant.ToString("D"), organization.GetProperty("link").GetString());
        var recovery = Assert.Single(bell, item => item.GetProperty("id").GetString() == "recoveryRequested:" + recoveryId.ToString("N"));
        Assert.Equal("Email", recovery.GetProperty("params").GetProperty("methodType").GetString());
        Assert.DoesNotContain(account.Email.Value, recovery.GetProperty("params").GetRawText(), StringComparison.OrdinalIgnoreCase);
        Assert.Equal("/plataforma/recuperaciones?status=Pending", recovery.GetProperty("link").GetString());

        var hidden = (await BellAsync(auditor)).GetProperty("items").EnumerateArray()
            .Select(item => item.GetProperty("kind").GetString()).ToArray();
        Assert.DoesNotContain("organizationPending", hidden);
        Assert.DoesNotContain("recoveryRequested", hidden);
    }

    /// <summary>
    /// Revisión de la base de la 12: una organización pendiente sin fecha de alta (de antes de registrarla) no se avisa, y
    /// tampoco le quita lugar a las demás. La campana pide 50 del alta más nueva a la más vieja, y en PostgreSQL el orden
    /// descendente pone primero los nulos: 50 sin fecha llenaban la página y tapaban a la que sí tiene.
    /// </summary>
    [Fact]
    public async Task Pending_organizations_without_a_creation_date_do_not_hide_a_dated_one_from_the_bell()
    {
        // Base propia: la campana de Plataforma lista las pendientes de toda la base.
        await using var isolated = new ApiFactory();
        await isolated.InitializeAsync();
        await isolated.Services.SeedDatabaseAsync(Ct);
        using var reviewer = Client(isolated);
        var reviewerAccount = await AccountJourney.RegisterAsync(isolated, reviewer, Ct);
        await PlatformOperators.GrantAsync(isolated.Services, reviewerAccount.UserId, PlatformOperators.Reduced, Ct);
        await AccountJourney.AuthorizeAsync(reviewer, "platform", Ct);
        using var person = Client(isolated);
        var account = await AccountJourney.RegisterAsync(isolated, person, Ct);
        for (var index = 0; index < NotificationListResponse.Limit; index++)
            await StagePendingAsync(isolated, account.UserId, "Sin fecha " + index, dated: false);
        var dated = await StagePendingAsync(isolated, account.UserId, "Con fecha", dated: true);

        var organizations = Ids(await BellAsync(reviewer))
            .Where(id => id.StartsWith("organizationPending:", StringComparison.Ordinal)).ToArray();

        Assert.Equal(["organizationPending:" + dated.ToString("N")], organizations);
    }

    [Fact]
    public async Task Reads_expire_after_ninety_days_and_go_with_the_deleted_account()
    {
        // Base propia: el worker de la baja procesa todas las cuentas vencidas de su base.
        await using var isolated = new ApiFactory();
        await isolated.InitializeAsync();
        await isolated.Services.SeedDatabaseAsync(Ct);
        using var leavingClient = Client(isolated);
        var leaving = await AccountJourney.RegisterAsync(isolated, leavingClient, Ct);
        using var stayingClient = Client(isolated);
        var staying = await AccountJourney.RegisterAsync(isolated, stayingClient, Ct);
        var nowUtc = isolated.Services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
        await InTransactionAsync(isolated, (database, _) =>
        {
            database.NotificationReads.AddRange(
                NotificationRead.Mark(leaving.UserId, "probe:old", nowUtc.AddDays(-91)),
                NotificationRead.Mark(leaving.UserId, "probe:recent", nowUtc.AddDays(-1)),
                NotificationRead.Mark(staying.UserId, "probe:old", nowUtc.AddDays(-89)));
            return Task.CompletedTask;
        });

        await ActivatorUtilities.CreateInstance<NotificationReadCleanupJob>(isolated.Services).RunAsync(Ct);

        Assert.Equal([(leaving.UserId, "probe:recent"), (staying.UserId, "probe:old")], await ReadsAsync(isolated));

        await InTransactionAsync(isolated, async (database, ct) =>
        {
            var user = await database.Users.SingleAsync(row => row.Id == leaving.UserId, ct);
            Assert.True(user.RequestDeletion("Prueba de baja", nowUtc.AddDays(-31), 30).IsSuccess);
        });
        await ActivatorUtilities.CreateInstance<AccountDeletionJob>(isolated.Services).RunAsync(Ct);

        Assert.Equal([(staying.UserId, "probe:old")], await ReadsAsync(isolated));
    }

    [Fact]
    public async Task One_run_removes_every_expired_read_however_many_batches_it_takes()
    {
        await using var isolated = new ApiFactory { BackgroundJobs = false };
        await isolated.InitializeAsync();
        await isolated.Services.SeedDatabaseAsync(Ct);
        using var firstClient = Client(isolated);
        var first = await AccountJourney.RegisterAsync(isolated, firstClient, Ct);
        using var secondClient = Client(isolated);
        var second = await AccountJourney.RegisterAsync(isolated, secondClient, Ct);
        var nowUtc = isolated.Services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
        // Todas comparten el instante de lectura: los lotes tienen que avanzar igual.
        await InTransactionAsync(isolated, (database, ct) => database.Database.ExecuteSqlAsync($"""
            INSERT INTO identity."NotificationReads" ("Id", "UserId", "NotificationId", "ReadAtUtc")
            SELECT gen_random_uuid(), {first.UserId}, 'probe:old:' || series, {nowUtc.AddDays(-91)}
            FROM generate_series(1, 25000) AS series
            """, ct));
        await InTransactionAsync(isolated, (database, _) =>
        {
            database.NotificationReads.AddRange(
                NotificationRead.Mark(first.UserId, "probe:recent", nowUtc.AddDays(-1)),
                NotificationRead.Mark(second.UserId, "probe:recent", nowUtc.AddDays(-89)));
            return Task.CompletedTask;
        });

        await ActivatorUtilities.CreateInstance<NotificationReadCleanupJob>(isolated.Services).RunAsync(Ct);

        Assert.Equal(new[] { (first.UserId, "probe:recent"), (second.UserId, "probe:recent") }.Order(), await ReadsAsync(isolated));
    }

    /// <summary>
    /// Revisión de la base de la 12: la limpieza de 90 días borra una lectura de la cuenta que se está dando de baja en el
    /// medio de la baja, después de que esta la leyó para borrarla. La baja tiene que terminar igual, sin chocar.
    /// </summary>
    [Fact]
    public async Task An_account_deletion_finishes_when_the_cleanup_removes_its_reads_in_the_middle()
    {
        // Base propia: el worker de la baja procesa todas las cuentas vencidas de su base.
        await using var isolated = new ApiFactory();
        await isolated.InitializeAsync();
        await isolated.Services.SeedDatabaseAsync(Ct);
        var race = new CleanupRace();
        using var host = isolated.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            services.AddDbContext<ApplicationDbContext>(options => options.AddInterceptors(race))));
        using var leavingClient = Client(host);
        var leaving = await AccountJourney.RegisterAsync(host, leavingClient, Ct);
        var nowUtc = isolated.Services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
        await InTransactionAsync(isolated, async (database, ct) =>
        {
            database.NotificationReads.AddRange(
                NotificationRead.Mark(leaving.UserId, "probe:old", nowUtc.AddDays(-91)),
                NotificationRead.Mark(leaving.UserId, "probe:recent", nowUtc.AddDays(-1)));
            var user = await database.Users.SingleAsync(row => row.Id == leaving.UserId, ct);
            Assert.True(user.RequestDeletion("Prueba de baja", nowUtc.AddDays(-31), 30).IsSuccess);
        });
        var cleaned = -1;
        race.Arm(leaving.UserId, async () =>
        {
            await using var scope = host.Services.CreateAsyncScope();
            var cleanup = await scope.ServiceProvider.GetRequiredService<INotificationService>().CleanupExpiredReadsAsync(Ct);
            cleaned = cleanup.Value;
        });

        await ActivatorUtilities.CreateInstance<AccountDeletionJob>(host.Services).RunAsync(Ct);

        Assert.Equal(1, cleaned);
        Assert.Empty(await ReadsAsync(isolated));
        await using var check = isolated.Services.CreateAsyncScope();
        Assert.Equal(UserStatus.Deleted, (await check.ServiceProvider.GetRequiredService<ApplicationDbContext>().Users
            .AsNoTracking().SingleAsync(row => row.Id == leaving.UserId, Ct)).Status);
    }

    /// <summary>Una organización pendiente de aprobación, con la fecha de su alta o sin ella, como las de antes de registrarla.</summary>
    private static async Task<Guid> StagePendingAsync(ApiFactory database, Guid ownerId, string name, bool dated)
    {
        var tenant = Tenant.CreateBusiness(name, requiresApproval: true);
        await using var scope = database.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        if (dated)
            Assert.True(tenant.RecordRegistration(ownerId, TenantRegistrationSource.SelfService,
                services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime).IsSuccess);
        using var tenantScope = services.GetRequiredService<ITenantScope>().Enter(tenant.Id);
        await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(ct =>
            services.GetRequiredService<TenantProvisioner>().StageAsync(tenant,
                TenantSettings.Create("es-AR", "America/Argentina/Buenos_Aires", "ARS"), [ownerId], ownerId, ct),
            CommitPolicy.OnSuccess, Ct);
        return tenant.Id;
    }

    private static async Task InTransactionAsync(ApiFactory database, Func<ApplicationDbContext, CancellationToken, Task> work)
    {
        await using var scope = database.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
        {
            await work(services.GetRequiredService<ApplicationDbContext>(), ct);
            return Result.Success();
        }, CommitPolicy.OnSuccess, Ct);
    }

    private static async Task<(Guid, string)[]> ReadsAsync(ApiFactory database)
    {
        await using var scope = database.Services.CreateAsyncScope();
        var rows = await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().NotificationReads.AsNoTracking()
            .Select(read => new { read.UserId, read.NotificationId }).ToListAsync(Ct);
        return [.. rows.Select(row => (row.UserId, row.NotificationId)).Order()];
    }

    private static HttpClient Client(Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactory<Program> host) =>
        host.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });

    private static string Own(Guid userId) => "probe:own:" + userId.ToString("N");

    private static string[] Ids(JsonElement bell) =>
        [.. bell.GetProperty("items").EnumerateArray().Select(item => item.GetProperty("id").GetString()!)];

    private static async Task<JsonElement> BellAsync(HttpClient client)
    {
        using var response = await client.GetAsync("/api/notifications", Ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<JsonElement>(Ct)).Clone();
    }

    private static async Task<HttpStatusCode> MarkAsync(HttpClient client, string id)
    {
        using var response = await client.PostAsync("/api/notifications/" + Uri.EscapeDataString(id) + "/read", null, Ct);
        return response.StatusCode;
    }

    /// <summary>
    /// Frena la comprobación de «ya lo leyó» de la cuenta armada hasta que llegan las dos marcas, y anota cada violación de
    /// unicidad que devuelve la base al guardar lo leído.
    /// </summary>
    private sealed class ReadRace : DbCommandInterceptor
    {
        private readonly TaskCompletionSource _bothChecked = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private Guid? _userId;
        private int _checks;

        public int Checks => Volatile.Read(ref _checks);

        public ConcurrentQueue<string?> Violations { get; } = new();

        public void Arm(Guid userId) => _userId = userId;

        public override async ValueTask<DbDataReader> ReaderExecutedAsync(DbCommand command, CommandExecutedEventData eventData,
            DbDataReader result, CancellationToken cancellationToken = default)
        {
            if (IsCheck(command))
            {
                if (Interlocked.Increment(ref _checks) == 2) _bothChecked.TrySetResult();
                await _bothChecked.Task.WaitAsync(TimeSpan.FromSeconds(10), cancellationToken);
            }

            return result;
        }

        public override Task CommandFailedAsync(DbCommand command, CommandErrorEventData eventData,
            CancellationToken cancellationToken = default)
        {
            if (eventData.Exception is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation } violation
                && command.CommandText.Contains("\"NotificationReads\"", StringComparison.Ordinal))
                Violations.Enqueue(violation.ConstraintName);
            return Task.CompletedTask;
        }

        // La comprobación de la marca (un EXISTS con la cuenta), no la lista de la campana.
        private bool IsCheck(DbCommand command) => _userId is { } userId
            && command.CommandText.Contains("EXISTS", StringComparison.Ordinal)
            && command.CommandText.Contains("\"NotificationReads\"", StringComparison.Ordinal)
            && command.Parameters.Cast<DbParameter>().Any(parameter => parameter.Value is Guid value && value == userId);
    }

    /// <summary>
    /// Corre la limpieza una vez en el medio de la baja de la cuenta armada: después de que la baja lee sus lecturas para
    /// borrarlas, o justo antes de que las borre por condición, lo que haga primero.
    /// </summary>
    private sealed class CleanupRace : DbCommandInterceptor
    {
        private Guid? _userId;
        private Func<Task>? _during;

        public void Arm(Guid userId, Func<Task> during)
        {
            _userId = userId;
            _during = during;
        }

        public override async ValueTask<DbDataReader> ReaderExecutedAsync(DbCommand command, CommandExecutedEventData eventData,
            DbDataReader result, CancellationToken cancellationToken = default)
        {
            if (command.CommandText.TrimStart().StartsWith("SELECT", StringComparison.OrdinalIgnoreCase) && IsDeletion(command))
                await RunOnceAsync();
            return result;
        }

        public override async ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(DbCommand command,
            CommandEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            if (IsDeletion(command)) await RunOnceAsync();
            return result;
        }

        private async Task RunOnceAsync()
        {
            if (Interlocked.Exchange(ref _during, null) is { } during) await during();
        }

        // Lo que hace la baja con las lecturas de la cuenta; la limpieza filtra por fecha, sin la cuenta.
        private bool IsDeletion(DbCommand command) => _userId is { } userId
            && command.CommandText.Contains("\"NotificationReads\"", StringComparison.Ordinal)
            && command.Parameters.Cast<DbParameter>().Any(parameter => parameter.Value is Guid value && value == userId);
    }

    /// <summary>Un aviso común a todas las cuentas y uno propio de cada una, más nuevo, con el acceso de quien mira.</summary>
    private sealed class ProbeSource : INotificationSource
    {
        public Task<IReadOnlyList<NotificationItem>> ListAsync(NotificationContext context, CancellationToken cancellationToken)
        {
            var parameters = new Dictionary<string, string> { ["access"] = context.Access.ToString() };
            return Task.FromResult<IReadOnlyList<NotificationItem>>(
            [
                new(Shared, "probe", parameters, SharedAtUtc, "/", Read: false),
                new(Own(context.UserId), "probe", parameters, SharedAtUtc.AddHours(1), "/", Read: false),
            ]);
        }
    }
}
