using System.Net;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using FormsForeignKeys = ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence.ForeignKeys;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Forms;

/// <summary>
/// Lo que la base impide sola en las carpetas (E26, B1), con SQL directo y el rol de la aplicación: que una organización lea, sume, cambie o
/// borre en las tres tablas de otra, o llene sus carpetas con lo ajeno, y que haya un tercer nivel aunque el servicio se equivoque.
/// </summary>
[Collection(ApiTestGroup.Name)]
public sealed class FormFolderRlsTests(ApiFactory factory)
{
    private const string Folders = FormFolderTestData.Folders;
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    // Cada tabla con una columna que se puede cambiar: así un cambio de cero filas es por la organización y no por la sentencia.
    private static readonly (string Table, string Change)[] Tables =
    [
        ("FormFolders", "\"Name\" = 'Tomada'"),
        ("FormFolderForms", "\"AssignedAtUtc\" = now()"),
        ("FormFolderCatalogs", "\"AssignedAtUtc\" = now()"),
    ];

    [Fact]
    public async Task Two_organizations_never_see_change_or_fill_each_others_folders()
    {
        var (clientA, tenantA, _) = await FormsTestData.BusinessAsync(factory, "Carpetas propias");
        using var owner = clientA;
        var (clientB, tenantB, _) = await FormsTestData.BusinessAsync(factory, "Carpetas ajenas");
        using var foreign = clientB;
        var own = await SeedAsync(tenantA);
        var other = await SeedAsync(tenantB);
        await using var asOther = await RuntimeRoleConnection.OpenAsync(factory.RuntimeConnectionString, tenantB, Ct);
        var before = await SnapshotAsync(asOther);

        await using (var nobody = await RuntimeRoleConnection.OpenAsync(factory.RuntimeConnectionString, null, Ct))
            foreach (var (table, _) in Tables) Assert.Equal(0L, await CountAsync(nobody, table));

        await using var sql = await RuntimeRoleConnection.OpenAsync(factory.RuntimeConnectionString, tenantA, Ct);
        foreach (var (table, change) in Tables)
        {
            Assert.Equal(table == "FormFolders" ? 2L : 1L, await CountAsync(sql, table));
            Assert.Equal(0, await RunAsync(sql, $"UPDATE tenant.\"{table}\" SET {change} WHERE \"TenantId\" = @other"));
            Assert.Equal(0, await RunAsync(sql, $"DELETE FROM tenant.\"{table}\" WHERE \"TenantId\" = @other"));
        }

        // Escribir en la otra lo rechaza la política; unir algo propio con algo ajeno, la clave foránea del mismo ámbito.
        await AssertRejectedAsync(sql, PostgresErrorCodes.InsufficientPrivilege, """
            INSERT INTO tenant."FormFolders" ("TenantId", "Id", "CreatedAtUtc", "IsRoot", "Name", "NameNormalized")
            VALUES (@other, gen_random_uuid(), now(), true, 'Intrusa', 'intrusa')
            """);
        await AssertRejectedAsync(sql, PostgresErrorCodes.InsufficientPrivilege, LinkForm("@other", "@otherSub", "@otherForm"));
        await AssertRejectedAsync(sql, PostgresErrorCodes.InsufficientPrivilege, LinkCatalog("@other", "@otherSub", "@otherCatalog"));
        await AssertRejectedAsync(sql, PostgresErrorCodes.ForeignKeyViolation, LinkForm("@own", "@ownSub", "@otherForm"));
        await AssertRejectedAsync(sql, PostgresErrorCodes.ForeignKeyViolation, LinkForm("@own", "@otherSub", "@ownForm"));
        await AssertRejectedAsync(sql, PostgresErrorCodes.ForeignKeyViolation, LinkCatalog("@own", "@ownSub", "@otherCatalog"));
        await AssertRejectedAsync(sql, PostgresErrorCodes.ForeignKeyViolation, LinkCatalog("@own", "@otherSub", "@ownCatalog"));

        // Por la API, un padre o un formulario ajeno contesta igual que uno inventado y no deja una carpeta a medio crear.
        foreach (var (withForeign, withInvented) in new (object, object)[]
        {
            (new { name = "Adentro", parentFolderId = other.RootId }, new { name = "Adentro", parentFolderId = Guid.NewGuid() }),
            (new { name = "Con lo ajeno", formIds = new[] { own.FormId, other.FormId } },
                new { name = "Con lo ajeno", formIds = new[] { own.FormId, Guid.NewGuid() } }),
        })
            Assert.Equal(await RejectionAsync(owner, withInvented), await RejectionAsync(owner, withForeign));
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            using var tenant = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(tenantA);
            Assert.Equal([own.FormId], (await scope.ServiceProvider.GetRequiredService<IFormReader>()
                .ListNamesAsync([own.FormId, other.FormId], Ct)).Keys);
        }

        Assert.Equal(2L, await CountAsync(sql, "FormFolders"));
        Assert.Equal(before, await SnapshotAsync(asOther));

        Task<int> RunAsync(NpgsqlConnection connection, string text) => ExecuteAsync(connection, text, own, other);

        async Task AssertRejectedAsync(NpgsqlConnection connection, string state, string text) =>
            Assert.Equal(state, (await Assert.ThrowsAsync<PostgresException>(() => RunAsync(connection, text))).SqlState);

        static string LinkForm(string tenant, string folder, string form) => $"""
            INSERT INTO tenant."FormFolderForms" ("TenantId", "FolderId", "FormId", "AssignedAtUtc")
            VALUES ({tenant}, {folder}, {form}, now())
            """;

        static string LinkCatalog(string tenant, string folder, string catalog) => $"""
            INSERT INTO tenant."FormFolderCatalogs" ("TenantId", "FolderId", "CatalogId", "AssignedAtUtc")
            VALUES ({tenant}, {folder}, {catalog}, now())
            """;
    }

    /// <summary>
    /// La clave de tres columnas contra el padre: EF modela dos, así que una migración regenerada podría dejarla en dos sin que nada lo note.
    /// </summary>
    [Fact]
    public async Task The_database_alone_rejects_a_third_level_and_nesting_a_folder_that_has_subfolders()
    {
        var (client, tenantId, _) = await FormsTestData.BusinessAsync(factory, "Dos niveles");
        using var owner = client;
        var own = await SeedAsync(tenantId);
        await using var sql = await RuntimeRoleConnection.OpenAsync(factory.RuntimeConnectionString, tenantId, Ct);

        // Las mismas columnas entran cuando el padre es una raíz: lo que rechaza abajo es el nivel.
        Assert.Equal(1, await RunAsync(Insert("@ownRoot, false, true", "hermana")));
        Assert.Equal(1, await RunAsync(Insert("NULL, true, NULL", "otra raíz")));

        var third = await Assert.ThrowsAsync<PostgresException>(() => RunAsync(Insert("@ownSub, false, true", "tercer nivel")));
        Assert.Equal((PostgresErrorCodes.ForeignKeyViolation, FormsForeignKeys.FormFolderParent), (third.SqlState, third.ConstraintName));
        var nested = await Assert.ThrowsAsync<PostgresException>(() => RunAsync("""
            UPDATE tenant."FormFolders" SET "IsRoot" = false, "ParentIsRoot" = true,
                "ParentFolderId" = (SELECT "Id" FROM tenant."FormFolders" WHERE "NameNormalized" = 'otra raíz')
            WHERE "Id" = @ownRoot
            """));
        Assert.Equal((PostgresErrorCodes.ForeignKeyViolation, FormsForeignKeys.FormFolderParent), (nested.SqlState, nested.ConstraintName));

        // Sin el dato que ata el nivel, la clave no se revisa: entraría un tercer nivel, o un padre que no existe o es de otra organización.
        foreach (var parent in new[] { "@ownSub", "gen_random_uuid()" })
        {
            var unbound = await Assert.ThrowsAsync<PostgresException>(() => RunAsync(Insert($"{parent}, false, NULL", "sin nivel")));
            Assert.Equal((PostgresErrorCodes.CheckViolation, "CK_FormFolders_ParentIsRoot"), (unbound.SqlState, unbound.ConstraintName));
        }

        Task<int> RunAsync(string text) => ExecuteAsync(sql, text, own, own);

        static string Insert(string level, string name) => $"""
            INSERT INTO tenant."FormFolders"
                ("TenantId", "Id", "CreatedAtUtc", "ParentFolderId", "IsRoot", "ParentIsRoot", "Name", "NameNormalized")
            VALUES (@own, gen_random_uuid(), now(), {level}, '{name}', '{name}')
            """;
    }

    /// <summary>Una raíz con un formulario y un catálogo adentro, y una subcarpeta sin nada.</summary>
    private async Task<Seeded> SeedAsync(Guid tenantId)
    {
        var root = FormFolder.Create(null, "Compras").Value;
        var sub = FormFolder.Create(root.Id, "Pagos").Value;
        var form = FormDefinition.Create("Pedido", "PED", FormAudience.Employees, "Enviar", [FormQueryCountStage.TextQuestion()], []).Value;
        var catalog = FormCatalog.CreateManual("Proveedores", null, FormCatalogValueType.Text);
        await using var scope = factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        using var tenant = services.GetRequiredService<ITenantScope>().Enter(tenantId);
        var saved = await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
        {
            var assignedAtUtc = services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
            services.GetRequiredService<ApplicationDbContext>().AddRange(root, sub, form, FormDefinitionState.Create(form.Id), catalog,
                FormFolderForm.Create(root.Id, form.Id, assignedAtUtc, null), FormFolderCatalog.Create(root.Id, catalog.Id, assignedAtUtc, null));
            return Task.FromResult(Result.Success());
        }, CommitPolicy.OnSuccess, Ct);
        Assert.True(saved.IsSuccess, saved.IsFailure ? saved.Error.Code : null);
        return new Seeded(tenantId, root.Id, sub.Id, form.Id, catalog.Id);
    }

    private static async Task<int> ExecuteAsync(NpgsqlConnection connection, string text, Seeded own, Seeded other)
    {
        await using var command = new NpgsqlCommand(text, connection);
        foreach (var (prefix, side) in new[] { ("own", own), ("other", other) })
            foreach (var (name, value) in new[]
            {
                (prefix, side.TenantId), (prefix + "Root", side.RootId), (prefix + "Sub", side.SubId), (prefix + "Form", side.FormId),
                (prefix + "Catalog", side.CatalogId),
            })
                command.Parameters.AddWithValue(name, value);
        return await command.ExecuteNonQueryAsync(Ct);
    }

    private static async Task<long> CountAsync(NpgsqlConnection connection, string table)
    {
        await using var command = new NpgsqlCommand($"SELECT count(*) FROM tenant.\"{table}\"", connection);
        return (long)(await command.ExecuteScalarAsync(Ct))!;
    }

    /// <summary>Todas las filas de las tres tablas que ve esa conexión, como texto.</summary>
    private static async Task<string> SnapshotAsync(NpgsqlConnection connection)
    {
        await using var command = new NpgsqlCommand("""
            SELECT string_agg(line, E'\n' ORDER BY line) FROM (
                SELECT f::text AS line FROM tenant."FormFolders" AS f
                UNION ALL SELECT l::text FROM tenant."FormFolderForms" AS l
                UNION ALL SELECT c::text FROM tenant."FormFolderCatalogs" AS c
            ) AS lines
            """, connection);
        return (string)(await command.ExecuteScalarAsync(Ct))!;
    }

    private static async Task<string> RejectionAsync(HttpClient client, object body)
    {
        using var response = await FormsTestData.PostIdempotentAsync(client, Folders, body);
        var text = await response.Content.ReadAsStringAsync(Ct);
        Assert.True(response.StatusCode == HttpStatusCode.NotFound, $"{(int)response.StatusCode} {text}");
        using var json = JsonDocument.Parse(text);
        return json.RootElement.GetProperty("code").GetString()!;
    }

    private sealed record Seeded(Guid TenantId, Guid RootId, Guid SubId, Guid FormId, Guid CatalogId);
}
