using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Configuration;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.Users;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using ArquitecturaBaseMultitenant.Infrastructure.Modules.Assistant.Persistence.Readers;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Npgsql;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Assistant;

/// <summary>
/// ADR 0060 + KAN-49/KAN-51: la migración suma columnas aditivas en una sola transacción, sin romper filas preexistentes
/// (el tope Personal nulo se lee como USD 50). Su Down vuelve atrás sin datos y se niega, antes de tocar el esquema, si
/// perdería las etiquetas de las cuentas citadas, un mes o un aviso Personal o un tope Personal distinto del del seed.
/// </summary>
public sealed class AssistantPersonalMonthlyAndLabelsMigrationTests
{
    private const string Previous = "20261130012201_FormCatalogItemValueType";
    private const string Current = "20261130160153_AssistantPersonalBudgetAndDeletedExportLabels";
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private static Money Usd(decimal amount) => new(amount, CurrencyCode.Create("USD").Value);

    [Fact]
    public async Task Down_without_data_goes_back_and_up_reads_legacy_rows_with_one_personal_month_per_month()
    {
        await using var isolated = new ApiFactory { ManualDispatch = true };
        await isolated.InitializeAsync();
        await using var db = Admin(isolated);
        var migrator = db.GetService<IMigrator>();

        // El tope Personal de USD 50, el que el seed escribe en toda instalación nueva, no frena el Down.
        await AssistantTestData.PersonalAsync(isolated, false);
        Assert.Equal(50m, await db.Database.SqlQuery<decimal>($"""
            SELECT "MonthlyPersonalBudgetAmount" AS "Value" FROM platform."AssistantPlatformSettings"
            """).SingleAsync(Ct));
        await migrator.MigrateAsync(Previous, Ct);
        Assert.Equal(0L, await ColumnsAsync(isolated));
        var monthId = Guid.CreateVersion7();
        await db.Database.ExecuteSqlAsync($"""
            INSERT INTO platform."AssistantBudgetMonths"
                ("Id", "OrganizationId", "Month", "TimeZoneId", "StartUtc", "EndUtc")
            VALUES ({monthId}, {Guid.NewGuid()}, {new DateOnly(2026, 10, 1)}, 'America/Argentina/Buenos_Aires',
                {new DateTime(2026, 10, 1, 3, 0, 0, DateTimeKind.Utc)}, {new DateTime(2026, 11, 1, 3, 0, 0, DateTimeKind.Utc)});
            """, Ct);

        await migrator.MigrateAsync(Current, Ct);
        Assert.Equal(6L, await ColumnsAsync(isolated));
        Assert.True(await db.Database.SqlQuery<bool>($"""
            SELECT "MonthlyPersonalBudgetAmount" IS NULL AND "MonthlyPersonalBudgetCurrency" IS NULL AS "Value"
            FROM platform."AssistantPlatformSettings"
            """).SingleAsync(Ct));
        Assert.Equal("Business", await db.Database.SqlQuery<string>($"""
            SELECT "Scope" AS "Value" FROM platform."AssistantBudgetMonths" WHERE "Id" = {monthId}
            """).SingleAsync(Ct));

        // Todo mes Personal va con OrganizationId vacío: el índice único (OrganizationId, Month) ya deja uno por mes.
        var personal = AssistantBudgetMonth.CreatePersonal(new DateOnly(2026, 10, 1),
            new DateTime(2026, 10, 1, 0, 0, 0, DateTimeKind.Utc), new DateTime(2026, 11, 1, 0, 0, 0, DateTimeKind.Utc));
        Assert.Equal(Guid.Empty, personal.OrganizationId);
        await InsertPersonalMonthAsync(personal.Id);
        var duplicate = await Assert.ThrowsAsync<PostgresException>(() => InsertPersonalMonthAsync(Guid.CreateVersion7()));
        Assert.Equal(PostgresErrorCodes.UniqueViolation, duplicate.SqlState);
        Assert.Equal("IX_AssistantBudgetMonths_OrganizationId_Month", duplicate.ConstraintName);

        // El lector de la aplicación consulta también columnas de migraciones posteriores.
        await migrator.MigrateAsync(cancellationToken: Ct);
        var loaded = await new AssistantSettingsReader(db, new NoTenant(), Options.Create(new AssistantOptions())).FindPlatformAsync(Ct);
        Assert.Equal(50m, loaded.MonthlyPersonalBudget.Amount);
        Assert.Equal("USD", loaded.MonthlyPersonalBudget.Currency.Value);
        Assert.False(db.Database.HasPendingModelChanges());

        Task<int> InsertPersonalMonthAsync(Guid id) => db.Database.ExecuteSqlAsync($"""
            INSERT INTO platform."AssistantBudgetMonths" ("Id", "Scope", "OrganizationId", "Month", "TimeZoneId", "StartUtc", "EndUtc")
            VALUES ({id}, 'Personal', {personal.OrganizationId}, {personal.Month}, {personal.TimeZoneId}, {personal.StartUtc}, {personal.EndUtc});
            """, Ct);
    }

    [Fact]
    public async Task Down_refuses_to_lose_saved_labels_personal_budgets_or_a_changed_personal_cap()
    {
        await using var isolated = ApiFactory.ForMigrationBeforeBankEntities();
        await isolated.InitializeAsync();
        using var client = AssistantTestData.Client(isolated);
        var owner = await AccountJourney.RegisterAsync(isolated, client, Ct);
        var tenantId = await AssistantTestData.ActiveTenantAsync(client);
        await AssistantTestData.PersonalAsync(isolated, true);
        var conversation = await AssistantTestData.ConversationAsync(isolated, tenantId, owner.UserId, Access.Consumer);
        await using var db = Admin(isolated);
        var migrator = db.GetService<IMigrator>();
        var nowUtc = new DateTime(2026, 11, 30, 12, 0, 0, DateTimeKind.Utc);
        AssistantSubjectLabel[] labels = [new(owner.UserId, "Ana Pérez")];

        // Las etiquetas de una conversación de organización: la RLS forzada las esconde del dueño que corre la migración.
        // Insertamos solo las columnas de esta migración: las columnas de migraciones posteriores todavía no existen acá.
        var message = AssistantMessage.Create(conversation.Id, "Assistant", "Complete", "Revisé a Ana Pérez.", nowUtc);
        message.SetPrivacySubjects([owner.UserId]);
        message.AddSubjectLabels(labels);
        await InsertMessageAsync(isolated, tenantId, message);
        Assert.Equal(0L, await ScalarAsync(isolated, """SELECT count(*) FROM tenant."AssistantMessages" WHERE "SubjectLabelsJson" IS NOT NULL"""));
        await RefusedAsync();
        await ExecuteAsync(isolated, tenantId, """UPDATE tenant."AssistantMessages" SET "SubjectLabelsJson" = NULL WHERE "Id" = @id""", message.Id);

        var platformConversation = PlatformAssistantConversation.Create(owner.UserId, nowUtc);
        var platformMessage = PlatformAssistantMessage.Create(platformConversation.Id, "Assistant", "Complete", "Revisé a Ana Pérez.", nowUtc);
        platformMessage.SetPrivacySubjects([owner.UserId]);
        platformMessage.AddSubjectLabels(labels);
        await WriteAsync(isolated, null, context => context.Add(platformConversation));
        await InsertMessageAsync(isolated, null, platformMessage);
        await RefusedAsync();
        await ExecuteAsync(isolated, null, """UPDATE platform."PlatformAssistantMessages" SET "SubjectLabelsJson" = NULL WHERE "Id" = @id""", platformMessage.Id);

        var month = AssistantBudgetMonth.CreatePersonal(new DateOnly(2026, 11, 1),
            new DateTime(2026, 11, 1, 0, 0, 0, DateTimeKind.Utc), new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc));
        await WriteAsync(isolated, null, context => context.Add(month));
        await RefusedAsync();
        await ExecuteAsync(isolated, null, """DELETE FROM platform."AssistantBudgetMonths" WHERE "Id" = @id""", month.Id);

        var alert = AssistantBudgetAlert.CreatePersonal(Guid.CreateVersion7(), AssistantBudgetAlert.NearThreshold, Usd(40), Usd(50));
        // Los intentos de Down ya pueden haber quitado ExpiredAtUtc. Insertamos solo las columnas de este esquema.
        Assert.Equal(1, await db.Database.ExecuteSqlAsync($"""
            INSERT INTO platform."AssistantBudgetAlerts"
                ("Id", "Scope", "OrganizationId", "MonthId", "Funding", "Threshold",
                 "UsedAmount", "UsedCurrency", "BudgetAmount", "BudgetCurrency")
            VALUES ({alert.Id}, {alert.Scope.ToString()}, {alert.OrganizationId}, {alert.MonthId}, {alert.Funding.ToString()},
                {alert.Threshold}, {alert.Used.Amount}, {alert.Used.Currency.Value}, {alert.Budget.Amount}, {alert.Budget.Currency.Value});
            """, Ct));
        await RefusedAsync();
        await ExecuteAsync(isolated, null, """DELETE FROM platform."AssistantBudgetAlerts" WHERE "Id" = @id""", alert.Id);

        Assert.Equal(1, await ExecuteAsync(isolated, null, """UPDATE platform."AssistantPlatformSettings" SET "MonthlyPersonalBudgetAmount" = 75"""));
        await RefusedAsync();
        Assert.Equal(1, await ExecuteAsync(isolated, null, """UPDATE platform."AssistantPlatformSettings" SET "MonthlyPersonalBudgetAmount" = 50"""));

        // Sin nada que perder, con el tope Personal del seed, vuelve atrás y otra vez adelante.
        await migrator.MigrateAsync(Previous, Ct);
        Assert.Equal(0L, await ColumnsAsync(isolated));
        Assert.True(await RlsForcedAsync(isolated));
        await migrator.MigrateAsync(Current, Ct);
        Assert.Equal(6L, await ColumnsAsync(isolated));
        Assert.False(db.Database.HasPendingModelChanges());

        async Task RefusedAsync()
        {
            var refused = await Assert.ThrowsAsync<PostgresException>(() => migrator.MigrateAsync(Previous, Ct));
            Assert.Equal(PostgresErrorCodes.RaiseException, refused.SqlState);
            Assert.Equal(6L, await ColumnsAsync(isolated));
            Assert.True(await RlsForcedAsync(isolated));
            Assert.Contains(Current, await db.Database.GetAppliedMigrationsAsync(Ct));
        }
    }

    private static ApplicationDbContext Admin(ApiFactory isolated)
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseNpgsql(isolated.AdminConnectionString);
        options.UseOpenIddict<Guid>();
        return new ApplicationDbContext(options.Options, new NoTenant());
    }

    // Las seis columnas de la migración.
    private static async Task<long> ColumnsAsync(ApiFactory isolated) => (long)(await ScalarAsync(isolated, """
        SELECT count(*) FROM information_schema.columns
        WHERE (table_schema, table_name, column_name) IN (('tenant', 'AssistantMessages', 'SubjectLabelsJson'),
            ('platform', 'PlatformAssistantMessages', 'SubjectLabelsJson'), ('platform', 'AssistantBudgetMonths', 'Scope'),
            ('platform', 'AssistantBudgetAlerts', 'Scope'), ('platform', 'AssistantPlatformSettings', 'MonthlyPersonalBudgetAmount'),
            ('platform', 'AssistantPlatformSettings', 'MonthlyPersonalBudgetCurrency'))
        """))!;

    private static async Task<bool> RlsForcedAsync(ApiFactory isolated) => (bool)(await ScalarAsync(isolated,
        """SELECT relforcerowsecurity FROM pg_class WHERE oid = 'tenant."AssistantMessages"'::regclass"""))!;

    private static async Task<object?> ScalarAsync(ApiFactory isolated, string sql)
    {
        await using var connection = new NpgsqlConnection(isolated.AdminConnectionString);
        await connection.OpenAsync(Ct);
        await using var command = new NpgsqlCommand(sql, connection);
        return await command.ExecuteScalarAsync(Ct);
    }

    // El dueño también pasa por la RLS forzada: para tocar un mensaje de organización entra a ella, como la app.
    private static async Task<int> ExecuteAsync(ApiFactory isolated, Guid? tenantId, string sql, Guid? id = null)
    {
        await using var connection = new NpgsqlConnection(isolated.AdminConnectionString);
        await connection.OpenAsync(Ct);
        if (tenantId is { } tenant)
        {
            await using var enter = new NpgsqlCommand("SELECT set_config('app.tenant_id', @tenant, false)", connection);
            enter.Parameters.AddWithValue("tenant", tenant.ToString());
            await enter.ExecuteNonQueryAsync(Ct);
        }
        await using var command = new NpgsqlCommand(sql, connection);
        if (id is { } row) command.Parameters.AddWithValue("id", row);
        return await command.ExecuteNonQueryAsync(Ct);
    }

    private static async Task InsertMessageAsync(ApiFactory isolated, Guid? tenantId, AssistantMessageBase message)
    {
        await using var connection = new NpgsqlConnection(isolated.AdminConnectionString);
        await connection.OpenAsync(Ct);
        if (tenantId is { } tenant)
        {
            await using var enter = new NpgsqlCommand("SELECT set_config('app.tenant_id', @tenant, false)", connection);
            enter.Parameters.AddWithValue("tenant", tenant.ToString());
            await enter.ExecuteNonQueryAsync(Ct);
        }

        var sql = tenantId.HasValue
            ? """
              INSERT INTO tenant."AssistantMessages"
                  ("Id", "TenantId", "ConversationId", "Role", "Status", "Text", "CreatedAtUtc",
                   "PrivacySubjectsKnown", "SubjectUserIds", "SubjectLabelsJson")
              VALUES (@id, @tenantId, @conversationId, @role, @status, @text, @createdAtUtc,
                   @known, @subjects, CAST(@labels AS jsonb))
              """
            : """
              INSERT INTO platform."PlatformAssistantMessages"
                  ("Id", "ConversationId", "Role", "Status", "Text", "CreatedAtUtc",
                   "PrivacySubjectsKnown", "SubjectUserIds", "SubjectLabelsJson")
              VALUES (@id, @conversationId, @role, @status, @text, @createdAtUtc,
                   @known, @subjects, CAST(@labels AS jsonb))
              """;
        await using var command = new NpgsqlCommand(sql, connection);
        command.Parameters.AddWithValue("id", message.Id);
        if (tenantId is { } tid) command.Parameters.AddWithValue("tenantId", tid);
        command.Parameters.AddWithValue("conversationId", message.ConversationId);
        command.Parameters.AddWithValue("role", message.Role);
        command.Parameters.AddWithValue("status", message.Status.ToString());
        command.Parameters.AddWithValue("text", (object?)message.Text ?? DBNull.Value);
        command.Parameters.AddWithValue("createdAtUtc", message.CreatedAtUtc);
        command.Parameters.AddWithValue("known", message.PrivacySubjectsKnown);
        command.Parameters.AddWithValue("subjects", message.SubjectUserIds);
        command.Parameters.AddWithValue("labels", (object?)message.SubjectLabelsJson ?? DBNull.Value);
        Assert.Equal(1, await command.ExecuteNonQueryAsync(Ct));
    }

    private static async Task WriteAsync(ApiFactory isolated, Guid? tenantId, Action<ApplicationDbContext> stage)
    {
        using var scope = isolated.Services.CreateScope();
        var services = scope.ServiceProvider;
        using var tenant = tenantId is { } id ? services.GetRequiredService<ITenantScope>().Enter(id) : null;
        var saved = await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
        {
            stage(services.GetRequiredService<ApplicationDbContext>());
            return Task.FromResult(Result.Success());
        }, CommitPolicy.OnSuccess, Ct);
        Assert.True(saved.IsSuccess, saved.Error.Code);
    }

    private sealed class NoTenant : ITenantContext
    {
        public Guid? TenantId => null;
        public TenantKind? TenantKind => null;
        public Guid RequiredTenantId => throw new InvalidOperationException("No tenant.");
    }
}
