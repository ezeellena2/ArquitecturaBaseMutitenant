using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Assistant;

/// <summary>
/// La migración de los reportes y los cambios preparados de Plataforma: agrega dos tablas y una columna nula. Volver atrás se niega
/// mientras haya una propuesta, un reporte o un turno con acciones selladas; sin nada, baja y vuelve a subir.
/// </summary>
public sealed class PlatformAssistantActionsMigrationTests
{
    private const string Previous = "20270102050733_AuditEntryChannelIndex";
    private const string Current = "20270102112626_PlatformAssistantActions";

    [Theory]
    [InlineData("""INSERT INTO platform."PlatformAssistantProposals" ("Id","ConversationId","MessageId","OwnerUserId","Kind","ActionId","ActionVersion","Values","State","AttemptKeys","CreatedAtUtc") VALUES (@id,@conversation,@message,@owner,'Action','tenants.approve',1,'{}','New','[]',now())""")]
    [InlineData("""INSERT INTO platform."PlatformAssistantReports" ("Id","ConversationId","MessageId","OwnerUserId","Dataset","DatasetVersion","Query","SubjectUserIds","CreatedAtUtc") VALUES (@id,@conversation,@message,@owner,'organizations',1,'{}','{}',now())""")]
    [InlineData("""INSERT INTO platform."PlatformAssistantTurns" ("Id","ConversationId","Status","CreatedAtUtc","UserMessageId","AssistantMessageId","BindingId","ContextMessageIds","EventsJson","Sequence","OfferedActions") VALUES (@id,@conversation,'Complete',now(),@message,@message,@id,'{}','[]',0,'["tenants.approve@1"]')""")]
    public async Task Down_refuses_to_lose_what_an_operator_saved_and_goes_back_and_up_without_it(string insert)
    {
        var ct = TestContext.Current.CancellationToken;
        await using var isolated = ApiFactory.ForSchemaMigration(backgroundJobs: false);
        await isolated.InitializeAsync();
        var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseNpgsql(isolated.AdminConnectionString);
        options.UseOpenIddict<Guid>();
        await using var db = new ApplicationDbContext(options.Options, new NoTenant());
        var migrator = db.GetService<IMigrator>();
        await migrator.MigrateAsync(Current, ct);
        var (conversation, message, owner) = (Guid.CreateVersion7(), Guid.CreateVersion7(), Guid.CreateVersion7());
        await ExecuteAsync("""INSERT INTO platform."PlatformAssistantConversations" ("Id","OwnerUserId","IsTitleManual","IsSaved","CreatedAtUtc") VALUES (@conversation,@owner,false,false,now())""");
        await ExecuteAsync("""INSERT INTO platform."PlatformAssistantMessages" ("Id","ConversationId","Role","Status","CreatedAtUtc","SubjectUserIds","PrivacySubjectsKnown") VALUES (@message,@conversation,'Assistant','Complete',now(),'{}',true)""");
        await ExecuteAsync(insert);

        var refused = await Assert.ThrowsAsync<PostgresException>(() => migrator.MigrateAsync(Previous, ct));
        Assert.Equal(PostgresErrorCodes.RaiseException, refused.SqlState);
        Assert.Contains(Current, await db.Database.GetAppliedMigrationsAsync(ct));

        // Borrar la conversación se lleva todo en cascada, también la propuesta y el reporte.
        await ExecuteAsync("""DELETE FROM platform."PlatformAssistantConversations" WHERE "Id" = @conversation""");
        await migrator.MigrateAsync(Previous, ct);
        Assert.DoesNotContain(Current, await db.Database.GetAppliedMigrationsAsync(ct));
        await migrator.MigrateAsync(Current, ct);
        Assert.Contains(Current, await db.Database.GetAppliedMigrationsAsync(ct));

        async Task ExecuteAsync(string sql)
        {
            await using var connection = new NpgsqlConnection(isolated.AdminConnectionString);
            await connection.OpenAsync(ct);
            await using var command = new NpgsqlCommand(sql, connection);
            command.Parameters.AddWithValue("id", Guid.CreateVersion7());
            command.Parameters.AddWithValue("conversation", conversation);
            command.Parameters.AddWithValue("message", message);
            command.Parameters.AddWithValue("owner", owner);
            await command.ExecuteNonQueryAsync(ct);
        }
    }

    private sealed class NoTenant : ITenantContext
    {
        public Guid? TenantId => null;
        public TenantKind? TenantKind => null;
        public Guid RequiredTenantId => throw new InvalidOperationException("No tenant.");
    }
}
