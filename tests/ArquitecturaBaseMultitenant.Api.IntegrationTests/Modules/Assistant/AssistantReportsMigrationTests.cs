using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.Users;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Assistant;

/// <summary>
/// La migración de los reportes del Asistente (guía de migración, paso 4): el Down de <c>AssistantReports</c> se niega con un
/// reporte guardado, antes de cualquier DDL y con la RLS forzada; sin reportes borra la tabla, y vuelve a subir. La guarda corre
/// como la migración, con el dueño de la tabla y sin organización.
/// </summary>
public sealed class AssistantReportsMigrationTests
{
    private const string Previous = "20261206153533_SystemRoleFormPersonDataPermissions";
    private const string Reports = "20261206155413_AssistantReports";

    [Fact]
    public async Task Down_refuses_to_lose_a_saved_report_and_goes_back_and_up_without_it()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var isolated = ApiFactory.ForMigrationBeforeBankEntities();
        await isolated.InitializeAsync();
        using var client = AssistantTestData.Client(isolated);
        var owner = await AccountJourney.RegisterAsync(isolated, client, ct);
        var tenantId = await OrganizationJourney.StageAsync(isolated, owner, "Migración de reportes " + Guid.NewGuid().ToString("N")[..8], ct);
        var conversation = await AssistantTestData.ConversationAsync(isolated, tenantId, owner.UserId, Access.Business);
        var reportId = await ReportAsync(isolated, tenantId, conversation.Id, owner.UserId, ct);
        var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseNpgsql(isolated.AdminConnectionString);
        options.UseOpenIddict<Guid>();
        await using var db = new ApplicationDbContext(options.Options, new NoTenant());
        var migrator = db.GetService<IMigrator>();

        // Con un reporte guardado, el Down se niega: la tabla y el reporte quedan, con la RLS forzada.
        var refused = await Assert.ThrowsAsync<PostgresException>(() => migrator.MigrateAsync(Previous, ct));
        Assert.Equal(PostgresErrorCodes.RaiseException, refused.SqlState);
        Assert.Contains(Reports, await db.Database.GetAppliedMigrationsAsync(ct));
        Assert.Equal(1L, await InTenantAsync("""SELECT count(*) FROM tenant."AssistantReports" WHERE "Id" = @id""", reportId));
        Assert.True(await RlsForcedAsync());

        // Sin reportes, el Down borra la tabla.
        Assert.Equal(1L, await InTenantAsync("""WITH gone AS (DELETE FROM tenant."AssistantReports" WHERE "Id" = @id RETURNING 1) SELECT count(*) FROM gone""", reportId));
        await migrator.MigrateAsync(Previous, ct);
        Assert.DoesNotContain(Reports, await db.Database.GetAppliedMigrationsAsync(ct));
        Assert.False(await TableExistsAsync());

        await migrator.MigrateAsync(Reports, ct);
        Assert.Contains(Reports, await db.Database.GetAppliedMigrationsAsync(ct));
        Assert.True(await RlsForcedAsync());
        Assert.False(db.Database.HasPendingModelChanges());

        async Task<bool> RlsForcedAsync()
        {
            await using var connection = new NpgsqlConnection(isolated.AdminConnectionString);
            await connection.OpenAsync(ct);
            await using var command = new NpgsqlCommand("SELECT relforcerowsecurity FROM pg_class WHERE oid = 'tenant.\"AssistantReports\"'::regclass", connection);
            return (bool)(await command.ExecuteScalarAsync(ct))!;
        }

        async Task<bool> TableExistsAsync()
        {
            await using var connection = new NpgsqlConnection(isolated.AdminConnectionString);
            await connection.OpenAsync(ct);
            await using var command = new NpgsqlCommand("SELECT to_regclass('tenant.\"AssistantReports\"') IS NOT NULL", connection);
            return (bool)(await command.ExecuteScalarAsync(ct))!;
        }

        // El dueño también pasa por la RLS forzada: para ver o tocar una fila entra a su organización, como la app.
        async Task<long> InTenantAsync(string sql, Guid id)
        {
            await using var connection = new NpgsqlConnection(isolated.AdminConnectionString);
            await connection.OpenAsync(ct);
            await using (var enter = new NpgsqlCommand("SELECT set_config('app.tenant_id', @tenant, false)", connection))
            {
                enter.Parameters.AddWithValue("tenant", tenantId.ToString());
                await enter.ExecuteNonQueryAsync(ct);
            }
            await using var command = new NpgsqlCommand(sql, connection);
            command.Parameters.AddWithValue("id", id);
            return (long)(await command.ExecuteScalarAsync(ct))!;
        }
    }

    // Un reporte guardado con su mensaje, como lo deja el turno (ADR 0074, pilar 2).
    private static async Task<Guid> ReportAsync(ApiFactory factory, Guid tenantId, Guid conversationId, Guid owner, CancellationToken ct)
    {
        using var scope = factory.Services.CreateScope();
        var services = scope.ServiceProvider;
        using var tenant = services.GetRequiredService<ITenantScope>().Enter(tenantId);
        var nowUtc = services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
        var message = AssistantMessage.Create(conversationId, "Assistant", "Complete", "Te armé el reporte.", nowUtc);
        var report = AssistantReport.Create(Guid.CreateVersion7(), conversationId, message.Id, owner, "members", 1,
            """{"dataset":"members","version":1,"filters":[],"groupBy":[],"metrics":[{"key":"count"}],"sort":[]}""", [], nowUtc);
        var saved = await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
        {
            services.GetRequiredService<ApplicationDbContext>().AddRange(message, report);
            return Task.FromResult(Result.Success());
        }, CommitPolicy.OnSuccess, ct);
        Assert.True(saved.IsSuccess, saved.IsFailure ? saved.Error.Code : null);
        return report.Id;
    }

    private sealed class NoTenant : ITenantContext
    {
        public Guid? TenantId => null;
        public TenantKind? TenantKind => null;
        public Guid RequiredTenantId => throw new InvalidOperationException("No tenant.");
    }
}
