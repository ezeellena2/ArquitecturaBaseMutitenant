using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Invitations;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Organization;

/// <summary>
/// Las migraciones de la purga de invitaciones vencidas (ADR 0062). El Up descubre los vencimientos en cualquier estado de la
/// organización y las vencidas para purgar, cada cosa con su índice; el Down devuelve lo anterior y, si una purga ya guardó el
/// contacto de alguien, se niega antes que perderlo. La guarda corre como la migración, con el dueño de la tabla y sin
/// organización, y la RLS queda forzada.
/// </summary>
public sealed class InvitationExpiryRetentionMigrationTests
{
    private const string ToRecord = "list_organizations_with_unrecorded_invitation_expiries";
    private const string ToPurge = "list_organizations_with_expired_closed_invitations";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Down_restores_the_previous_discovery_and_refuses_to_lose_a_kept_contact()
    {
        await using var isolated = new ApiFactory { ManualDispatch = true };
        await isolated.InitializeAsync();
        var tenantId = await SuspendedWithAnExpiredInvitationAsync(isolated);
        var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseNpgsql(isolated.AdminConnectionString);
        options.UseOpenIddict<Guid>();
        await using var db = new ApplicationDbContext(options.Options, new NoTenant());
        Assert.False(db.Database.HasPendingModelChanges());
        var migrator = db.GetService<IMigrator>();
        var migrations = db.Database.GetMigrations().ToArray();
        var index = Array.FindIndex(migrations, name => name.EndsWith("_InvitationExpiryRetention", StringComparison.Ordinal));
        var (previous, current) = (migrations[index - 1], migrations[index + 1]);
        Assert.EndsWith("_InvitationExpiryRetentionIndexes", current, StringComparison.Ordinal);
        string[] oldIndexes = ["IX_Invitations_UnrecordedExpiry"];
        string[] newIndexes = ["IX_Invitations_ExpiredToPurge", "IX_Invitations_ExpiryToRecord"];

        await migrator.MigrateAsync(previous, Ct);
        Assert.False(await ScalarAsync<bool>("""
            SELECT EXISTS (SELECT 1 FROM information_schema.columns WHERE table_schema = 'tenant' AND column_name = 'InvitedContact')
            """));
        Assert.Equal(oldIndexes, await ExpiryIndexesAsync());
        Assert.False(await ListsAsync(ToRecord));
        await RecordExpiryAsync(recorded: true);
        Assert.False(await ListsAsync(ToPurge));

        await migrator.MigrateAsync(current, Ct);
        Assert.Equal(newIndexes, await ExpiryIndexesAsync());
        Assert.True(await ListsAsync(ToPurge));
        await RecordExpiryAsync(recorded: false);
        Assert.True(await ListsAsync(ToRecord));
        Assert.False(await ListsAsync(ToPurge));

        // Sin entrar a la organización, el dueño no ve al miembro: por eso la guarda apaga el FORCE mientras mira.
        Assert.Equal(1L, await ScalarAsync<long>("""
            WITH kept AS (UPDATE tenant."Members" SET "InvitedContact" = 'ca•••@example.test' WHERE "UserId" IS NULL RETURNING 1)
            SELECT count(*) FROM kept
            """));
        var refused = await Assert.ThrowsAsync<PostgresException>(() => migrator.MigrateAsync(previous, Ct));
        Assert.Equal(PostgresErrorCodes.RaiseException, refused.SqlState);
        Assert.Equal("ca•••@example.test", await ScalarAsync<string>("""SELECT "InvitedContact" FROM tenant."Members" WHERE "UserId" IS NULL"""));
        Assert.True(await ScalarAsync<bool>("""SELECT relforcerowsecurity FROM pg_class WHERE oid = 'tenant."Members"'::regclass"""));
        Assert.Contains(migrations[index], await db.Database.GetAppliedMigrationsAsync(Ct));

        // Con volumen, cada descubrimiento entra por su índice, que no guarda las que se revocaron a tiempo.
        await migrator.MigrateAsync(current, Ct);
        Assert.Equal(newIndexes, await ExpiryIndexesAsync());
        Assert.Equal(5000L, await ScalarAsync<long>("""
            WITH revoked AS (INSERT INTO tenant."Invitations" SELECT (jsonb_populate_record(invitation, jsonb_build_object('Id', gen_random_uuid(),
                'TokenHash', md5(n::text), 'Status', 'Revoked', 'RevokedAtUtc', invitation."ExpiresAtUtc" - interval '1 day'))).*
                FROM tenant."Invitations" invitation CROSS JOIN generate_series(1, 5000) n RETURNING 1)
            SELECT count(*) FROM revoked
            """));
        await ScalarAsync<object?>("""ANALYZE tenant."Invitations" """);
        Assert.Contains("IX_Invitations_ExpiryToRecord", await PlanAsync(ToRecord, "at_utc"), StringComparison.Ordinal);
        Assert.Contains("IX_Invitations_ExpiredToPurge", await PlanAsync(ToPurge, "closed_before_utc"), StringComparison.Ordinal);

        Task<bool> ListsAsync(string function) => ScalarAsync<bool>($"SELECT @tenant IN (SELECT tenant.{function}(now()))");

        Task RecordExpiryAsync(bool recorded) => ScalarAsync<object?>(
            $"""UPDATE tenant."Invitations" SET "ExpiryRecordedAtUtc" = {(recorded ? "now()" : "NULL")}""");

        async Task<string[]> ExpiryIndexesAsync() => await ScalarAsync<string[]>("""
            SELECT array_agg(relname::text ORDER BY relname) FROM pg_index JOIN pg_class ON pg_class.oid = indexrelid WHERE indisvalid
              AND relname IN ('IX_Invitations_UnrecordedExpiry', 'IX_Invitations_ExpiryToRecord', 'IX_Invitations_ExpiredToPurge')
            """);

        // El plan de una función no se ve desde afuera: se explica su cuerpo, con la fecha puesta.
        async Task<string> PlanAsync(string function, string parameter)
        {
            var body = await ScalarAsync<string>($"SELECT replace(prosrc, '{parameter}', 'now()') FROM pg_proc WHERE proname = '{function}'");
            return await ScalarAsync<string>("EXPLAIN (FORMAT JSON) " + body);
        }

        // El dueño también pasa por la RLS forzada: para ver o tocar las filas entra a su organización, como la app.
        async Task<T> ScalarAsync<T>(string sql)
        {
            await using var connection = new NpgsqlConnection(isolated.AdminConnectionString);
            await connection.OpenAsync(Ct);
            await using (var enter = new NpgsqlCommand("SELECT set_config('app.tenant_id', @tenant, false)", connection))
            {
                enter.Parameters.AddWithValue("tenant", tenantId.ToString());
                await enter.ExecuteNonQueryAsync(Ct);
            }

            await using var command = new NpgsqlCommand(sql, connection);
            if (sql.Contains("@tenant", StringComparison.Ordinal)) command.Parameters.AddWithValue("tenant", tenantId);
            return (T)(await command.ExecuteScalarAsync(Ct))!;
        }
    }

    /// <summary>Una organización suspendida con una persona sin cuenta, cuya invitación venció hace dos días.</summary>
    private static async Task<Guid> SuspendedWithAnExpiredInvitationAsync(ApiFactory factory)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var unitOfWork = services.GetRequiredService<IUnitOfWork>();
        var ownerId = Guid.Empty;
        await unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            ownerId = (await services.GetRequiredService<IUserRepository>().CreateAsync("Dueña", "es-AR",
                "America/Argentina/Buenos_Aires", ct)).Id;
            return Result.Success();
        }, CommitPolicy.OnSuccess, Ct);
        var tenantId = await OrganizationJourney.StageAsync(factory,
            new AccountJourney(ownerId, Email.Create("duena@example.test").Value), "Vencidas", Ct);
        using var tenantScope = services.GetRequiredService<ITenantScope>().Enter(tenantId);
        var suspended = await unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            var member = Member.Invite();
            services.GetRequiredService<IMemberRepository>().Add(member);
            services.GetRequiredService<IInvitationRepository>().Add(Invitation.Issue(member.Id, ownerId,
                Email.Create("carla@example.test").Value, InvitationChannel.Email, "hash",
                services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime.AddDays(-9), TimeSpan.FromDays(7)));
            return (await services.GetRequiredService<ITenantRepository>().GetByIdAsync(tenantId, ct))!.Suspend();
        }, CommitPolicy.OnSuccess, Ct);
        Assert.True(suspended.IsSuccess);
        return tenantId;
    }

    private sealed class NoTenant : ITenantContext
    {
        public Guid? TenantId => null;
        public TenantKind? TenantKind => null;
        public Guid RequiredTenantId => throw new InvalidOperationException("No tenant.");
    }
}
