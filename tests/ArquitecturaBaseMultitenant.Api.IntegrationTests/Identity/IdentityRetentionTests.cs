using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Identity;
using ArquitecturaBaseMultitenant.Domain.Authentication;
using ArquitecturaBaseMultitenant.Domain.Legal;
using ArquitecturaBaseMultitenant.Domain.Messaging;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using ArquitecturaBaseMultitenant.Infrastructure.BackgroundJobs;
using ArquitecturaBaseMultitenant.Infrastructure.Identity.OpenIddict;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using OpenIddict.EntityFrameworkCore.Models;
using static OpenIddict.Abstractions.OpenIddictConstants;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Identity;

/// <summary>
/// ADR 0062: la retención de los datos globales del ingreso. Los códigos se borran a los 30 días; los ingresos, a los 12
/// meses, salvo el último de cada cuenta; las autorizaciones y los tokens de OpenIddict, a los 14 días de vencidos o
/// revocados; y los comprobantes para cancelar una baja, al vencer. Corre por lotes, en el scope global, y una segunda corrida
/// no encuentra nada.
/// </summary>
[Collection(ApiTestGroup.Name)]
public sealed class IdentityRetentionTests(ApiFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Login_codes_are_removed_thirty_days_after_they_were_issued()
    {
        using var client = factory.CreateClient();
        var nowUtc = Now();
        var old = await IssueCodeAsync(nowUtc.AddDays(-30).AddMinutes(-1));
        var recent = await IssueCodeAsync(nowUtc.AddDays(-29));

        await RunAsync();

        Assert.False(await ExistsAsync<LoginCode>(old));
        Assert.True(await ExistsAsync<LoginCode>(recent));
    }

    [Fact]
    public async Task Sign_ins_are_removed_after_twelve_months_except_the_last_one_of_each_account()
    {
        using var client = factory.CreateClient();
        var nowUtc = Now();
        var dormant = await CreateUserAsync();
        var active = await CreateUserAsync();
        var oldest = await AuditAsync(LoginAudit.Success(dormant, LoginAuditMethod.Code, nowUtc.AddMonths(-14)));
        var lastOfDormant = await AuditAsync(LoginAudit.Success(dormant, LoginAuditMethod.Code, nowUtc.AddMonths(-13)));
        var failedOfDormant = await AuditAsync(LoginAudit.Failure(dormant, LoginAuditMethod.Code, LoginCodeErrors.Expired,
            nowUtc.AddMonths(-12).AddDays(-1)));
        var oldOfActive = await AuditAsync(LoginAudit.Success(active, LoginAuditMethod.Code, nowUtc.AddMonths(-13)));
        var lastOfActive = await AuditAsync(LoginAudit.Success(active, LoginAuditMethod.Code, nowUtc.AddMonths(-11)));
        var oldAnonymous = await AuditAsync(LoginAudit.Failure(null, LoginAuditMethod.Code, LoginCodeErrors.Expired,
            nowUtc.AddMonths(-13)));
        var recentAnonymous = await AuditAsync(LoginAudit.Failure(null, LoginAuditMethod.Code, LoginCodeErrors.Expired,
            nowUtc.AddMonths(-11)));

        await RunAsync();
        await RunAsync();

        // «Último ingreso» de Cuentas sigue mostrando la fecha de quien no entra hace más de un año.
        Assert.False(await ExistsAsync<LoginAudit>(oldest.Id));
        Assert.True(await ExistsAsync<LoginAudit>(lastOfDormant.Id));
        Assert.False(await ExistsAsync<LoginAudit>(failedOfDormant.Id));
        Assert.False(await ExistsAsync<LoginAudit>(oldOfActive.Id));
        Assert.True(await ExistsAsync<LoginAudit>(lastOfActive.Id));
        Assert.False(await ExistsAsync<LoginAudit>(oldAnonymous.Id));
        Assert.True(await ExistsAsync<LoginAudit>(recentAnonymous.Id));
        await using var scope = factory.Services.CreateAsyncScope();
        var lastSignIn = await scope.ServiceProvider.GetRequiredService<ILoginAuditRepository>()
            .FindLastSuccessAtUtcAsync(dormant, Ct);
        Assert.NotNull(lastSignIn);
        Assert.Equal(lastOfDormant.OccurredAtUtc, lastSignIn.Value, TimeSpan.FromMilliseconds(1));
    }

    [Fact]
    public async Task A_batch_of_sign_ins_is_filled_with_removable_rows_so_kept_ones_do_not_hold_back_the_rest()
    {
        using var client = factory.CreateClient();
        // Fechas que ningún otro test usa: al principio de la tabla quedan solo filas que se conservan.
        var oldUtc = new DateTime(2001, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        for (var day = 0; day < 3; day++)
            await AuditAsync(LoginAudit.Success(await CreateUserAsync(), LoginAuditMethod.Code, oldUtc.AddDays(day)));
        var removable = await AuditAsync(LoginAudit.Failure(null, LoginAuditMethod.Code, LoginCodeErrors.Expired, oldUtc.AddDays(3)));

        await using var scope = factory.Services.CreateAsyncScope();
        var removed = 0;
        await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
        {
            removed = (await scope.ServiceProvider.GetRequiredService<IIdentityRetentionRepository>()
                .DeleteLoginAuditsAsync(oldUtc.AddDays(30), after: null, limit: 2, ct)).Removed;
            return Result.Success();
        }, CommitPolicy.OnSuccess, Ct);

        Assert.Equal(1, removed);
        Assert.False(await ExistsAsync<LoginAudit>(removable.Id));
    }

    [Fact]
    public async Task Sessions_are_pruned_fourteen_days_after_they_expired_or_were_revoked()
    {
        using var client = factory.CreateClient();
        var nowUtc = Now();
        var subject = Guid.NewGuid().ToString("D");
        var expiredLongAgo = await TokenAsync(subject, createdAtUtc: nowUtc.AddDays(-75), expiresAtUtc: nowUtc.AddDays(-45));
        var expiredRecently = await TokenAsync(subject, createdAtUtc: nowUtc.AddDays(-20), expiresAtUtc: nowUtc.AddDays(-5));
        var stillValid = await TokenAsync(subject, createdAtUtc: nowUtc.AddDays(-1), expiresAtUtc: nowUtc.AddDays(29));
        var revoked = await AuthorizationAsync(subject, nowUtc.AddDays(-75), Statuses.Revoked);
        var current = await AuthorizationAsync(subject, nowUtc.AddDays(-1), Statuses.Valid);

        await RunAsync();

        Assert.False(await ExistsAsync<OpenIddictEntityFrameworkCoreToken<Guid>>(expiredLongAgo));
        Assert.True(await ExistsAsync<OpenIddictEntityFrameworkCoreToken<Guid>>(expiredRecently));
        Assert.True(await ExistsAsync<OpenIddictEntityFrameworkCoreToken<Guid>>(stillValid));
        Assert.False(await ExistsAsync<OpenIddictEntityFrameworkCoreAuthorization<Guid>>(revoked));
        Assert.True(await ExistsAsync<OpenIddictEntityFrameworkCoreAuthorization<Guid>>(current));
    }

    /// <summary>
    /// Un día con muchos ingresos no se poda en una sola transacción: cada tramo toma como mucho
    /// <see cref="OpenIddictPruner.TrancheRows"/> tokens y otras tantas autorizaciones que ya no tenían ninguno, además de las que
    /// quedan sin tokens con ese tramo. Las creadas en el mismo instante van juntas, así la poda siempre avanza.
    /// </summary>
    [Fact]
    public async Task A_day_with_many_sessions_is_pruned_in_bounded_tranches_that_always_advance()
    {
        using var client = factory.CreateClient();
        var nowUtc = Now();
        var subject = Guid.NewGuid().ToString("D");
        var stillValid = await TokenAsync(subject, createdAtUtc: nowUtc.AddDays(-1), expiresAtUtc: nowUtc.AddDays(29));
        // Fechas que ningún otro test usa: un día de autorizaciones que ya no tenían tokens, otro de sesiones enteras y una tanda de
        // tokens creados en el mismo instante.
        var emptied = new DateTime(2001, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        var (busy, atOnce) = (emptied.AddMonths(1), emptied.AddMonths(2));
        const int rows = 12_000;
        const int simultaneous = OpenIddictPruner.TrancheRows + 1_000;
        await SqlAsync($"""
            INSERT INTO platform."OpenIddictAuthorizations" ("Id", "Subject", "Type", "Status", "CreationDate")
            SELECT gen_random_uuid(), {subject}, 'ad-hoc', 'valid', {emptied} + series * interval '1 second' FROM generate_series(1, {rows}) AS series;
            WITH sessions AS (
                INSERT INTO platform."OpenIddictAuthorizations" ("Id", "Subject", "Type", "Status", "CreationDate")
                SELECT gen_random_uuid(), {subject}, 'ad-hoc', 'valid', {busy} + series * interval '1 second' FROM generate_series(1, {rows}) AS series
                RETURNING "Id", "CreationDate")
            INSERT INTO platform."OpenIddictTokens" ("Id", "AuthorizationId", "Subject", "Type", "Status", "CreationDate", "ExpirationDate")
            SELECT gen_random_uuid(), "Id", {subject}, 'refresh_token', 'valid', "CreationDate", "CreationDate" + interval '30 days' FROM sessions;
            INSERT INTO platform."OpenIddictTokens" ("Id", "Subject", "Type", "Status", "CreationDate", "ExpirationDate")
            SELECT gen_random_uuid(), {subject}, 'refresh_token', 'valid', {atOnce}, {atOnce} + interval '30 days' FROM generate_series(1, {simultaneous});
            """);

        var tranches = new List<OpenIddictPruneTranche>();
        DateTime? from = null;
        do
        {
            await using var scope = factory.Services.CreateAsyncScope();
            var tranche = (await scope.ServiceProvider.GetRequiredService<IIdentityRetentionService>().PruneSessionsAsync(from, Ct)).Value;
            Assert.True(tranche.NextFromUtc is not { } next || from is null || next > from, $"The tranche from {from:O} did not advance.");
            tranches.Add(tranche);
            from = tranche.NextFromUtc;
        }
        while (from is not null);

        Assert.All(tranches, tranche => Assert.InRange(tranche.Authorizations, 0, 2 * OpenIddictPruner.TrancheRows));
        Assert.All(tranches, tranche => Assert.True(tranche.Tokens is <= OpenIddictPruner.TrancheRows or simultaneous,
            $"One tranche removed {tranche.Tokens} tokens."));
        await using var check = factory.Services.CreateAsyncScope();
        var db = check.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.Equal([stillValid], await db.Set<OpenIddictEntityFrameworkCoreToken<Guid>>().AsNoTracking()
            .Where(token => token.Subject == subject).Select(token => token.Id).ToArrayAsync(Ct));
        Assert.False(await db.Set<OpenIddictEntityFrameworkCoreAuthorization<Guid>>().AnyAsync(row => row.Subject == subject, Ct));
    }

    /// <summary>
    /// El comprobante para cancelar una baja dura cinco minutos. El vencido se borra aunque la baja no se haya completado: si no,
    /// los de quien canceló o volvió a entrar quedaban para siempre. El vigente no se toca.
    /// </summary>
    [Fact]
    public async Task Expired_deletion_cancel_tickets_are_removed_in_batches_and_the_current_one_stays()
    {
        using var client = factory.CreateClient();
        var nowUtc = Now();
        var userId = await CreateUserAsync();
        var hashPrefix = userId.ToString("N") + "-";
        await SqlAsync($"""
            INSERT INTO identity."AccountDeletionCancelTickets" ("Id", "UserId", "TokenHash", "IssuedAtUtc", "ExpiresAtUtc", "ReturnUrl")
            SELECT gen_random_uuid(), {userId}, {hashPrefix} || series, {nowUtc.AddMinutes(-6)}, {nowUtc.AddMinutes(-1)}, '/'
            FROM generate_series(1, 10000) AS series
            """);
        var current = AccountDeletionCancelTicket.Issue(userId, "current-" + Guid.NewGuid().ToString("N"), nowUtc, "/");
        await WriteAsync(services => services.GetRequiredService<IAccountDeletionCancelTicketRepository>().Add(current));

        // De a lotes: cada uno es una transacción corta.
        await using (var first = factory.Services.CreateAsyncScope())
            Assert.Equal(500, (await first.ServiceProvider.GetRequiredService<IIdentityRetentionService>().PurgeCancelTicketsAsync(Ct)).Value);
        await RunAsync();

        await using var scope = factory.Services.CreateAsyncScope();
        Assert.Equal([current.Id], await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().AccountDeletionCancelTickets
            .AsNoTracking().Where(ticket => ticket.UserId == userId).Select(ticket => ticket.Id).Take(3).ToArrayAsync(Ct));
    }

    [Fact]
    public async Task Message_quota_counters_are_removed_once_they_left_their_24_hour_window()
    {
        using var client = factory.CreateClient();
        var nowUtc = Now();
        var key = "retention-" + Guid.NewGuid().ToString("N");
        var old = nowUtc.AddHours(-26);
        var counting = MessageQuotaWindow.FirstHour(nowUtc);
        old = new DateTime(old.Year, old.Month, old.Day, old.Hour, 0, 0, DateTimeKind.Utc);
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var database = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Database;
            foreach (var hour in new[] { old, counting })
                await database.ExecuteSqlAsync($"""
                    INSERT INTO identity."MessageQuotaBuckets" ("Scope", "KeyHash", "HourUtc", "Count")
                    VALUES ('Global', {key}, {hour}, 3)
                    """, Ct);
        }

        await RunAsync();

        await using var read = factory.Services.CreateAsyncScope();
        var left = await read.ServiceProvider.GetRequiredService<ApplicationDbContext>().MessageQuotaBuckets.AsNoTracking()
            .Where(bucket => bucket.KeyHash == key).Select(bucket => bucket.HourUtc).ToListAsync(Ct);
        Assert.Equal([counting], left);
    }

    /// <summary>
    /// KAN-739: los cierres de «Salir» se borran cuando ya venció la última cookie que pudo salir con ellos. La poda bloquea el
    /// lote con <c>FOR UPDATE SKIP LOCKED</c>, que en PostgreSQL exige el permiso UPDATE del rol de la Api.
    /// </summary>
    [Fact]
    public async Task Closed_browser_sessions_are_removed_once_their_last_cookie_expired()
    {
        using var client = factory.CreateClient();
        var nowUtc = Now();
        var old = ClosedBrowserSession.Close("RET" + Guid.NewGuid().ToString("N"), nowUtc.AddDays(-40), TimeSpan.FromDays(30));
        var recent = ClosedBrowserSession.Close("RET" + Guid.NewGuid().ToString("N"), nowUtc.AddDays(-20), TimeSpan.FromDays(30));
        await WriteAsync(services =>
        {
            var repository = services.GetRequiredService<IClosedBrowserSessionRepository>();
            repository.Add(old);
            repository.Add(recent);
        });

        await RunAsync();

        Assert.False(await ExistsAsync<ClosedBrowserSession>(old.Id));
        Assert.True(await ExistsAsync<ClosedBrowserSession>(recent.Id));
    }

    private async Task SqlAsync(FormattableString sql)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Database.ExecuteSqlAsync(sql, Ct);
    }

    private async Task RunAsync() =>
        await ActivatorUtilities.CreateInstance<IdentityRetentionJob>(factory.Services).RunAsync(Ct);

    private DateTime Now() => factory.Services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;

    private async Task<Guid> IssueCodeAsync(DateTime issuedAtUtc)
    {
        var destination = LoginCodeDestination.ForEmail(Email.Create($"retention-{Guid.NewGuid():N}@example.test").Value);
        var code = LoginCode.Issue(destination, LoginCodePurpose.Login, null, "hash", issuedAtUtc,
            TimeSpan.FromMinutes(10), maxAttempts: 3);
        await WriteAsync(services => services.GetRequiredService<ILoginCodeRepository>().Add(code));
        return code.Id;
    }

    private async Task<LoginAudit> AuditAsync(LoginAudit audit)
    {
        await WriteAsync(services => services.GetRequiredService<ILoginAuditRepository>().Add(audit));
        return audit;
    }

    private async Task<Guid> CreateUserAsync()
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var userId = Guid.Empty;
        await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async work =>
        {
            userId = (await services.GetRequiredService<IUserRepository>().CreateAsync("Retención", "es-AR",
                "America/Argentina/Buenos_Aires", work)).Id;
            return Result.Success();
        }, CommitPolicy.OnSuccess, Ct);
        return userId;
    }

    private async Task<Guid> TokenAsync(string subject, DateTime createdAtUtc, DateTime expiresAtUtc)
    {
        var token = new OpenIddictEntityFrameworkCoreToken<Guid>
        {
            Id = Guid.NewGuid(),
            Subject = subject,
            Type = TokenTypeIdentifiers.RefreshToken,
            Status = Statuses.Valid,
            CreationDate = createdAtUtc,
            ExpirationDate = expiresAtUtc,
        };
        await WriteAsync(services => services.GetRequiredService<ApplicationDbContext>().Add(token));
        return token.Id;
    }

    private async Task<Guid> AuthorizationAsync(string subject, DateTime createdAtUtc, string status)
    {
        var authorization = new OpenIddictEntityFrameworkCoreAuthorization<Guid>
        {
            Id = Guid.NewGuid(),
            Subject = subject,
            Type = AuthorizationTypes.AdHoc,
            Status = status,
            CreationDate = createdAtUtc,
        };
        await WriteAsync(services => services.GetRequiredService<ApplicationDbContext>().Add(authorization));
        return authorization.Id;
    }

    private async Task WriteAsync(Action<IServiceProvider> write)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
        {
            write(services);
            return Task.FromResult(Result.Success());
        }, CommitPolicy.OnSuccess, Ct);
    }

    private async Task<bool> ExistsAsync<T>(Guid id) where T : class
    {
        await using var scope = factory.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Set<T>()
            .AnyAsync(row => EF.Property<Guid>(row, "Id") == id, Ct);
    }
}
