using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Auditing;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Forms;

[Collection(DevelopmentHostTestGroup.Name)]
public sealed class FormCatalogPermanentDeletionTests(ApiFactory factory)
{
    private const string Route = FormsTestData.Catalogs + "/{id}/deletion";
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Only_development_allows_an_unused_new_catalog_and_audits_the_delete_once()
    {
        await using var host = factory.WithWebHostBuilder(builder => builder.UseDevelopmentTestOwner());
        var (client, tenant, actor) = await FormsTestData.BusinessAsync(factory, host, "Borrado local");
        using var owner = client;
        using var reader = await FormsTestData.MemberAsync(factory, host, tenant, Permissions.Forms.CatalogsRead);
        using var neighbor = (await FormsTestData.BusinessAsync(factory, host, "Otra organización")).Client;
        using var anonymous = host.CreateClient(new() { BaseAddress = new Uri("https://localhost") });
        var catalog = await FormsTestData.CreateManualAsync(factory, tenant, "Lista local", ("A", "Norte"), ("B", "Sur"));
        var path = $"{FormsTestData.Catalogs}/{catalog.Id}/deletion";
        var target = $"{path}?version={catalog.Version}";
        var contract = new ContractExampleRecorder("forms-catalog-permanent-deletion.json");
        using var get = await owner.GetAsync(path, Ct);
        var preview = await contract.RecordAsync("Lista nueva sin uso en desarrollo", "GET", Route, get, Ct);
        Assert.True(preview.GetProperty("canDelete").GetBoolean());
        Assert.Equal(JsonValueKind.Null, preview.GetProperty("reason").ValueKind);
        Assert.Equal(2, preview.GetProperty("ownOptionCount").GetInt32());
        Assert.Equal(catalog.Version, preview.GetProperty("version").GetUInt32());

        using var unsigned = await anonymous.DeleteAsync(target, Ct);
        Assert.Equal(HttpStatusCode.Unauthorized, unsigned.StatusCode);
        using var denied = await reader.DeleteAsync(target, Ct);
        Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
        using var foreign = await neighbor.DeleteAsync(target, Ct);
        Assert.Equal(HttpStatusCode.NotFound, foreign.StatusCode);
        await contract.RecordAsync("Lista de otra organización", "DELETE", Route, foreign, Ct);
        foreach (var suffix in new[] { "", "?version=0", "?version=-1", "?version=x", "?version=4294967296" })
        {
            using var bad = await owner.DeleteAsync(path + suffix, Ct);
            Assert.Equal(HttpStatusCode.BadRequest, bad.StatusCode);
            if (suffix == "?version=0") await contract.RecordAsync("Versión inválida", "DELETE", Route, bad, Ct);
        }
        using var stale = await owner.DeleteAsync($"{path}?version={catalog.Version + 1}", Ct);
        Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);
        var conflict = await contract.RecordAsync("Revisión vencida", "DELETE", Route, stale, Ct);
        Assert.Equal("General.ConcurrencyConflict", conflict.GetProperty("code").GetString());

        using var deleted = await owner.DeleteAsync(target, Ct);
        Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);
        Assert.Empty(await deleted.Content.ReadAsByteArrayAsync(Ct));
        await contract.RecordAsync("Borrar definitivamente en desarrollo", "DELETE", Route, deleted, Ct);
        using var retry = await owner.DeleteAsync(target, Ct);
        Assert.Equal(HttpStatusCode.NotFound, retry.StatusCode);
        await AssertDeletedAsync(tenant, catalog.Id, actor);
        contract.Publish();
    }

    [Fact]
    public async Task Outside_development_a_continuous_unused_birth_is_still_blocked()
    {
        var (client, tenant, _) = await FormsTestData.BusinessAsync(factory, "Fuera de desarrollo");
        using var owner = client;
        var catalog = await FormsTestData.CreateManualAsync(factory, tenant, "Con historial");
        var path = $"{FormsTestData.Catalogs}/{catalog.Id}/deletion";
        using var response = await owner.DeleteAsync($"{path}?version={catalog.Version}", Ct);
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
        Assert.Equal("Forms.Catalog.DeletionBlocked", problem.GetProperty("code").GetString());
        Assert.Equal("HistoryIncomplete", problem.GetProperty("reason").GetString());
        using var stillThere = await owner.GetAsync(path, Ct);
        Assert.Equal(HttpStatusCode.OK, stillThere.StatusCode);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Delete_waits_for_a_first_use_and_only_removes_the_catalog_after_a_rollback(bool commit)
    {
        await using var host = factory.WithWebHostBuilder(builder => builder.UseDevelopmentTestOwner());
        var (client, tenant, actor) = await FormsTestData.BusinessAsync(factory, host, "Primer uso");
        using var owner = client;
        var catalog = await FormsTestData.CreateManualAsync(factory, tenant, "Carrera", ("A", "Uno"));
        var path = $"{FormsTestData.Catalogs}/{catalog.Id}/deletion";
        var preview = await owner.GetFromJsonAsync<JsonElement>(path, Ct);
        Assert.True(preview.GetProperty("canDelete").GetBoolean());
        await using var connection = new NpgsqlConnection(factory.RuntimeConnectionString);
        await connection.OpenAsync(Ct);
        await using var transaction = await connection.BeginTransactionAsync(Ct);
        await using var writer = FirstUse(connection, tenant, catalog.Id);
        await writer.ExecuteNonQueryAsync(Ct);
        var pending = owner.DeleteAsync($"{path}?version={catalog.Version}", Ct);
        try { await FormsTestData.WaitForRowWaiterAsync(factory, "tenant.\"FormCatalogs\""); }
        finally
        {
            if (commit) await transaction.CommitAsync(Ct);
            else await transaction.RollbackAsync(Ct);
        }
        using var response = await pending;
        if (!commit)
        {
            Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
            await AssertDeletedAsync(tenant, catalog.Id, actor);
            var rejected = await Assert.ThrowsAsync<PostgresException>(() => writer.ExecuteNonQueryAsync(Ct));
            Assert.Equal(PostgresErrorCodes.ForeignKeyViolation, rejected.SqlState);
            return;
        }

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        var contract = new ContractExampleRecorder("forms-catalog-deletion-blocked.json");
        var problem = await contract.RecordAsync("Primer uso durante la confirmación", "DELETE", Route, response, Ct);
        Assert.Equal("Forms.Catalog.DeletionBlocked", problem.GetProperty("code").GetString());
        Assert.Equal("Used", problem.GetProperty("reason").GetString());
        Assert.False(problem.TryGetProperty("dependencies", out _));
        var after = await owner.GetFromJsonAsync<JsonElement>(path, Ct);
        Assert.False(after.GetProperty("canDelete").GetBoolean());
        Assert.Equal(catalog.Version, after.GetProperty("version").GetUInt32());
        contract.Publish();
    }

    [Fact]
    public async Task Restored_without_a_birth_key_never_becomes_eligible_in_development()
    {
        await using var host = factory.WithWebHostBuilder(builder => builder.UseDevelopmentTestOwner());
        var (client, tenant, _) = await FormsTestData.BusinessAsync(factory, host, "Sin alta");
        using var owner = client;
        var id = Guid.CreateVersion7();
        await using var admin = new NpgsqlConnection(factory.AdminConnectionString);
        await admin.OpenAsync(Ct);
        await using var transaction = await admin.BeginTransactionAsync(Ct);
        await using var restore = new NpgsqlCommand("""
            SELECT set_config('app.tenant_id', @tenant::text, true);
            SELECT set_config('app.catalog_history_restore', 'on', true);
            INSERT INTO tenant."FormCatalogs" ("TenantId", "Id", "Name", "Source", "ValueType", "IsActive", "CreatedAtUtc")
            VALUES (@tenant, @id, 'Restaurada', 'Manual', 'Text', true, now());
            """, admin, transaction);
        restore.Parameters.AddWithValue("id", id);
        restore.Parameters.AddWithValue("tenant", tenant);
        await restore.ExecuteNonQueryAsync(Ct);
        await transaction.CommitAsync(Ct);
        var path = $"{FormsTestData.Catalogs}/{id}/deletion";
        var preview = await owner.GetFromJsonAsync<JsonElement>(path, Ct);
        Assert.False(preview.GetProperty("canDelete").GetBoolean());
        Assert.Equal("HistoryIncomplete", preview.GetProperty("reason").GetString());
        using var response = await owner.DeleteAsync($"{path}?version={preview.GetProperty("version").GetUInt32()}", Ct);
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
        Assert.Equal("HistoryIncomplete", problem.GetProperty("reason").GetString());
    }

    [Fact]
    public async Task An_audit_write_failure_rolls_back_the_catalog_and_its_options()
    {
        await using var isolated = ApiFactory.ForSchemaMigration();
        await isolated.InitializeAsync();
        await using var host = isolated.WithWebHostBuilder(builder => builder.UseDevelopmentTestOwner());
        var (client, tenant, _) = await FormsTestData.BusinessAsync(isolated, host, "Auditoría atómica");
        using var owner = client;
        var catalog = await FormsTestData.CreateManualAsync(isolated, tenant, "Conservar", ("A", "Única"));
        var path = $"{FormsTestData.Catalogs}/{catalog.Id}/deletion";
        var preview = await owner.GetFromJsonAsync<JsonElement>(path, Ct);
        Assert.True(preview.GetProperty("canDelete").GetBoolean());

        // La base descartable rechaza únicamente entradas nuevas de auditoría del catálogo.
        await using var admin = new NpgsqlConnection(isolated.AdminConnectionString);
        await admin.OpenAsync(Ct);
        await using var reject = new NpgsqlCommand("""
            ALTER TABLE tenant."AuditEntries" ADD CONSTRAINT reject_catalog_audit
            CHECK ("EntityType" <> 'FormCatalog') NOT VALID
            """, admin);
        await reject.ExecuteNonQueryAsync(Ct);
        using var response = await owner.DeleteAsync($"{path}?version={catalog.Version}", Ct);
        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        var after = await owner.GetFromJsonAsync<JsonElement>(path, Ct);
        Assert.Equal(catalog.Version, after.GetProperty("version").GetUInt32());
        Assert.True(after.GetProperty("canDelete").GetBoolean());
        await using var scope = isolated.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        using var access = services.GetRequiredService<ITenantScope>().Enter(tenant);
        var db = services.GetRequiredService<ApplicationDbContext>();
        Assert.Equal(1, await db.Set<FormCatalogItem>().CountAsync(item => item.CatalogId == catalog.Id, Ct));
        Assert.False(await db.Set<AuditEntry>().AnyAsync(entry => entry.EntityId == catalog.Id && entry.Action == AuditAction.Deleted, Ct));
    }

    [Fact]
    public async Task The_first_delete_wins_over_a_second_confirmation_and_a_legacy_writer()
    {
        await using var host = factory.WithWebHostBuilder(builder => builder.UseDevelopmentTestOwner());
        var (client, tenant, actor) = await FormsTestData.BusinessAsync(factory, host, "Confirmaciones");
        using var owner = client;
        using var manager = await FormsTestData.MemberAsync(factory, host, tenant, Permissions.Forms.CatalogsManage);
        var catalog = await FormsTestData.CreateManualAsync(factory, tenant, "Una sola baja", ("A", "Uno"));
        var target = $"{FormsTestData.Catalogs}/{catalog.Id}/deletion?version={catalog.Version}";
        await using var gate = new NpgsqlConnection(factory.RuntimeConnectionString);
        await using var legacy = new NpgsqlConnection(factory.RuntimeConnectionString);
        await gate.OpenAsync(Ct);
        await legacy.OpenAsync(Ct);
        await using var hold = await gate.BeginTransactionAsync(Ct);
        await using var block = new NpgsqlCommand("""
            SELECT set_config('app.tenant_id', @tenant::text, true);
            SELECT "Id" FROM tenant."FormCatalogs" WHERE "TenantId" = @tenant AND "Id" = @id FOR UPDATE
            """, gate, hold);
        block.Parameters.AddWithValue("tenant", tenant);
        block.Parameters.AddWithValue("id", catalog.Id);
        await block.ExecuteNonQueryAsync(Ct);
        var first = owner.DeleteAsync(target, Ct);
        await FormsTestData.WaitForRowWaiterAsync(factory, "tenant.\"FormCatalogs\"");
        var second = manager.DeleteAsync(target, Ct);
        await using var writer = FirstUse(legacy, tenant, catalog.Id);
        var write = writer.ExecuteNonQueryAsync(Ct);
        try { await FormsTestData.WaitForRowWaiterAsync(factory, "tenant.\"FormCatalogs\"", 2); }
        finally { await hold.RollbackAsync(Ct); }
        using var winner = await first;
        using var loser = await second;
        Assert.Equal(HttpStatusCode.NoContent, winner.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, loser.StatusCode);
        var error = await Assert.ThrowsAsync<PostgresException>(() => write);
        Assert.Equal(PostgresErrorCodes.ForeignKeyViolation, error.SqlState);
        await AssertDeletedAsync(tenant, catalog.Id, actor);
    }

    private static NpgsqlCommand FirstUse(NpgsqlConnection connection, Guid tenant, Guid id)
    {
        var writer = new NpgsqlCommand("""
            SELECT set_config('app.tenant_id', @tenant::text, false);
            INSERT INTO tenant."FormAuthoringOutcomes" ("TenantId", "ProposalId", "CreatedId", "Kind", "TurnId", "Provenance")
            VALUES (@tenant, gen_random_uuid(), @catalog, 'CatalogImport', gen_random_uuid(), '{}');
            """, connection);
        writer.Parameters.AddWithValue("tenant", tenant);
        writer.Parameters.AddWithValue("catalog", id);
        return writer;
    }

    private async Task AssertDeletedAsync(Guid tenant, Guid id, Guid actor)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        using var access = services.GetRequiredService<ITenantScope>().Enter(tenant);
        var db = services.GetRequiredService<ApplicationDbContext>();
        Assert.False(await db.Set<FormCatalog>().AnyAsync(c => c.Id == id, Ct));
        Assert.False(await db.Set<FormCatalogItem>().AnyAsync(item => item.CatalogId == id, Ct));
        var audit = await db.Set<AuditEntry>().SingleAsync(entry => entry.EntityType == nameof(FormCatalog)
            && entry.EntityId == id && entry.Action == AuditAction.Deleted, Ct);
        Assert.Equal(actor, audit.ActorId);
        Assert.Equal(tenant, audit.TenantId);
    }
}
