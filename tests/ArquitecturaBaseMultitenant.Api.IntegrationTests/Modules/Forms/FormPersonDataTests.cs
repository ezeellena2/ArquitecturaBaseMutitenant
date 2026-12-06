using System.Security.Claims;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Common;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Infrastructure.Modules.Forms.Persistence.Repositories;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Forms;

/// <summary>
/// Definir los datos de las personas (E16, B3), con los bloqueos de la precisión 6 y un test con dos actores por cada uno: las
/// definiciones de la organización (dos altas del dato 20 a la vez), el dato (quien carga un valor mientras otro cambia el tipo) y su
/// fuente (quien da de baja el catálogo mientras otro lo elige). Un dato que filtra una pregunta del borrador o de la versión activa
/// no cambia de tipo ni se da de baja, y nombra las preguntas solo a quien tiene <c>forms.read</c>; un catálogo fuente de un dato
/// activo no se da de baja (<c>SourceInUse</c>).
/// </summary>
[Collection(ApiTestGroup.Name)]
public sealed class FormPersonDataTests(ApiFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Two_people_creating_the_twentieth_data_item_at_once_wait_for_the_definitions_lock_and_only_one_fits()
    {
        var (owner, tenantId, ownerId) = await FormsTestData.BusinessAsync(factory, "Dato veinte");
        owner.Dispose();
        for (var index = 1; index < FormPersonDataDefinition.MaxActive; index++)
            Value(await RunAsync(tenantId, ownerId, service => service.CreateAsync(Text($"Dato {index}"), Ct)));

        var key = FormPersonDataRepository.DefinitionsLockKey(tenantId);
        var (connection, transaction) = await FormsTestData.HoldLockAsync(factory, key);
        Task<Result<FormPersonDataRow>> first, second;
        await using (connection)
        await using (transaction)
        {
            first = RunAsync(tenantId, ownerId, service => service.CreateAsync(Text("Zona"), Ct));
            second = RunAsync(tenantId, ownerId, service => service.CreateAsync(Text("Rubro"), Ct));
            await FormsTestData.WaitForLockWaitersAsync(factory, key, 2);
            Assert.False(first.IsCompleted || second.IsCompleted, "Ninguna alta cuenta los activos mientras otra tiene las definiciones.");
            await transaction.CommitAsync(Ct);
        }

        Result<FormPersonDataRow>[] results = [await first, await second];
        Assert.Single(results, result => result.IsSuccess);
        Assert.Equal(FormPersonDataErrors.TooManyCode, Assert.Single(results, result => result.IsFailure).Error.Code);
        var active = Value(await RunAsync(tenantId, ownerId, service => service.ListAsync(
            new ListFormPersonDataRequest { Status = FormPersonDataStatusFilter.Active, PageSize = 50 }, Ct)));
        Assert.Equal(FormPersonDataDefinition.MaxActive, active.TotalCount);
    }

    [Fact]
    public async Task Reactivating_the_twenty_first_data_item_is_too_many_and_deactivating_one_frees_its_place()
    {
        var (owner, tenantId, ownerId) = await FormsTestData.BusinessAsync(factory, "Dato veintiuno");
        owner.Dispose();
        var rows = new List<FormPersonDataRow>();
        for (var index = 1; index <= FormPersonDataDefinition.MaxActive; index++)
            rows.Add(Value(await RunAsync(tenantId, ownerId, service => service.CreateAsync(Text($"Dato {index}"), Ct))));
        Assert.Equal(FormPersonDataErrors.TooManyCode,
            (await RunAsync(tenantId, ownerId, service => service.CreateAsync(Text("Uno más"), Ct))).Error.Code);

        var first = rows[0];
        var deactivated = Value(await RunAsync(tenantId, ownerId, service => service.UpdateAsync(
            Update(first, isActive: false), Ct))).Version;
        Value(await RunAsync(tenantId, ownerId, service => service.CreateAsync(Text("Uno más"), Ct)));

        var reactivated = await RunAsync(tenantId, ownerId, service => service.UpdateAsync(
            Update(first with { Version = deactivated }, isActive: true), Ct));
        Assert.Equal(FormPersonDataErrors.TooManyCode, reactivated.Error.Code);
    }

    [Fact]
    public async Task A_data_item_used_by_the_draft_or_the_active_version_keeps_its_type_and_stays_active_and_names_questions_only_with_forms_read()
    {
        var (owner, tenantId, ownerId) = await FormsTestData.BusinessAsync(factory, "Dato en uso");
        owner.Dispose();
        var (withoutForms, _) = await MemberAsync(tenantId, Permissions.Forms.PersonDataManage);
        var zones = await FormsTestData.CreateManualAsync(factory, tenantId, "Zonas", ("N", "Norte"), ("S", "Sur"));
        var zone = Value(await RunAsync(tenantId, ownerId, service => service.CreateAsync(
            new CreateFormPersonDataRequest("Zona", null, FormPersonDataType.Catalog, zones.Id), Ct)));
        var (formId, fieldId, _) = await FormsTestData.SeedPublishedFormAsync(factory, tenantId, ownerId, "Visitas", "VIS", 0,
            new DateTime(2026, 12, 1, 12, 0, 0, DateTimeKind.Utc));

        // El borrador filtra la pregunta con la zona de quien lo recibe.
        await AdminExecuteAsync(tenantId, """
            UPDATE tenant."FormDefinitions" SET "Draft" = jsonb_set("Draft", '{questions,0,recipientFilters}', @filters::jsonb)
            WHERE "Id" = @form
            """, ("filters", Filters(zone.Id)), ("form", formId));
        var toText = Update(zone, type: FormPersonDataType.Text, catalogId: null);
        var inUse = await RunAsync(tenantId, ownerId, service => service.UpdateAsync(toText, Ct));
        var usage = Assert.Single(Forms(inUse)!);
        Assert.Equal((formId, "Visitas", fieldId, "Nombre", FormCatalogFieldUsageVersion.Draft),
            (usage.FormId, usage.FormName, usage.FieldId, usage.QuestionLabel, usage.Version));
        Assert.Null(Forms(await RunAsync(tenantId, withoutForms, service => service.UpdateAsync(toText, Ct))));
        Assert.Equal(FormPersonDataErrors.InUseCode,
            (await RunAsync(tenantId, ownerId, service => service.UpdateAsync(Update(zone, isActive: false), Ct))).Error.Code);

        // «Lo usan»: la cantidad para todos, los nombres solo con forms.read.
        var listed = Value(await RunAsync(tenantId, ownerId, service => service.ListAsync(new ListFormPersonDataRequest(), Ct))).Items.Single();
        Assert.Equal(1, listed.UsedByCount);
        Assert.Equal(["Visitas"], listed.UsedBy!);
        listed = Value(await RunAsync(tenantId, withoutForms, service => service.ListAsync(new ListFormPersonDataRequest(), Ct))).Items.Single();
        Assert.Equal(1, listed.UsedByCount);
        Assert.Null(listed.UsedBy);

        // Sin el filtro en el borrador, lo usa la versión activa.
        await AdminExecuteAsync(tenantId, """
            UPDATE tenant."FormDefinitions" SET "Draft" = "Draft" #- '{questions,0,recipientFilters}' WHERE "Id" = @form;
            UPDATE tenant."FormVersions" SET "Questions" = jsonb_set("Questions", '{0,recipientFilters}', @filters::jsonb)
            WHERE "DefinitionId" = @form;
            """, ("filters", Filters(zone.Id)), ("form", formId));
        usage = Assert.Single(Forms(await RunAsync(tenantId, ownerId, service => service.UpdateAsync(toText, Ct)))!);
        Assert.Equal((formId, FormCatalogFieldUsageVersion.Active), (usage.FormId, usage.Version));

        // El nombre sí cambia en uso.
        Value(await RunAsync(tenantId, ownerId, service => service.UpdateAsync(Update(zone, name: "Zona de venta"), Ct)));
    }

    [Fact]
    public async Task Changing_the_type_counts_exactly_the_people_with_a_value_under_the_data_lock_and_clears_only_that_value()
    {
        var (owner, tenantId, ownerId) = await FormsTestData.BusinessAsync(factory, "Dato con valores");
        owner.Dispose();
        var zones = await FormsTestData.CreateManualAsync(factory, tenantId, "Zonas", ("N", "Norte"));
        var zone = Value(await RunAsync(tenantId, ownerId, service => service.CreateAsync(Text("Zona"), Ct)));
        var area = Value(await RunAsync(tenantId, ownerId, service => service.CreateAsync(Text("Rubro"), Ct)));
        var (_, ana) = await MemberAsync(tenantId);
        var (_, beto) = await MemberAsync(tenantId);
        var (_, carla) = await MemberAsync(tenantId);
        await InsertValuesAsync(tenantId, ana, new Dictionary<Guid, string> { [zone.Id] = "Centro", [area.Id] = "Frío" });
        await InsertValuesAsync(tenantId, beto, new Dictionary<Guid, string> { [zone.Id] = "Norte" });
        var listed = Value(await RunAsync(tenantId, ownerId, service => service.ListAsync(new ListFormPersonDataRequest(), Ct))).Items;
        Assert.Equal(new[] { 2, 1 }, listed.Select(row => row.ValueCount));

        // Otra persona carga la zona de Carla mientras el dato cambia de tipo: la cuenta la incluye.
        var toCatalog = Update(zone, type: FormPersonDataType.Catalog, catalogId: zones.Id);
        var key = FormPersonDataRepository.DataLockKey(tenantId, zone.Id);
        var (connection, transaction) = await FormsTestData.HoldLockAsync(factory, key);
        Task<Result<VersionResponse>> waiting;
        await using (connection)
        await using (transaction)
        {
            waiting = RunAsync(tenantId, ownerId, service => service.UpdateAsync(toCatalog, Ct));
            await FormsTestData.WaitForLockWaitersAsync(factory, key, 1);
            Assert.False(waiting.IsCompleted, "Cambiar el dato espera a quien carga sus valores.");
            await using (var insert = new NpgsqlCommand("""
                SELECT set_config('app.tenant_id', @tenant, true);
                INSERT INTO tenant."FormPersonDataValues" ("Id", "TenantId", "CreatedAtUtc", "MemberId", "Values")
                VALUES (gen_random_uuid(), @tenantId, now(), @member, @values::jsonb);
                """, connection, transaction))
            {
                insert.Parameters.AddWithValue("tenant", tenantId.ToString());
                insert.Parameters.AddWithValue("tenantId", tenantId);
                insert.Parameters.AddWithValue("member", carla);
                insert.Parameters.AddWithValue("values", $$"""{"{{zone.Id:D}}": "Sur"}""");
                await insert.ExecuteNonQueryAsync(Ct);
            }

            await transaction.CommitAsync(Ct);
        }

        var unconfirmed = await waiting;
        Assert.Equal(FormPersonDataErrors.ValueRemovalNotConfirmedCode, unconfirmed.Error.Code);
        Assert.Equal(3, unconfirmed.Error.Metadata!["count"]);

        Value(await RunAsync(tenantId, ownerId, service => service.UpdateAsync(toCatalog with { ConfirmValueRemoval = true }, Ct)));
        listed = Value(await RunAsync(tenantId, ownerId, service => service.ListAsync(new ListFormPersonDataRequest(), Ct))).Items;
        Assert.Equal(new[] { 0, 1 }, listed.Select(row => row.ValueCount));
        Assert.Equal($$"""{"{{area.Id:D}}": "Frío"}""", await ValuesOfAsync(tenantId, ana));
        Assert.Equal("{}", await ValuesOfAsync(tenantId, beto));
    }

    [Fact]
    public async Task The_source_of_an_active_data_item_is_not_deactivated_and_a_deactivated_source_is_not_chosen()
    {
        var (owner, tenantId, ownerId) = await FormsTestData.BusinessAsync(factory, "Fuente de un dato");
        owner.Dispose();
        var zones = await FormsTestData.CreateManualAsync(factory, tenantId, "Zonas", ("N", "Norte"), ("S", "Sur"));
        var sources = Value(await RunAsync(tenantId, ownerId, service => service.ListCatalogsAsync(new ListFormPersonDataLookupsRequest(), Ct)));
        Assert.Equal((zones.Id, "Zonas", 2), (sources.Items.Single().Id, sources.Items.Single().Name, sources.Items.Single().OptionsCount));
        var zone = Value(await RunAsync(tenantId, ownerId, service => service.CreateAsync(
            new CreateFormPersonDataRequest("Zona", null, FormPersonDataType.Catalog, zones.Id), Ct)));
        Assert.Equal(("zona", "Zonas"), (zone.Key, zone.CatalogName));

        var rejected = await RunCatalogsAsync(tenantId, service => service.UpdateAsync(Deactivate(zones.Id, zones.Version), Ct));
        Assert.Equal(FormCatalogErrors.SourceInUseCode, rejected.Error.Code);

        var inactive = Value(await RunAsync(tenantId, ownerId, service => service.UpdateAsync(Update(zone, isActive: false), Ct))).Version;
        Value(await RunCatalogsAsync(tenantId, service => service.UpdateAsync(Deactivate(zones.Id, zones.Version), Ct)));
        Assert.Empty(Value(await RunAsync(tenantId, ownerId, service => service.ListCatalogsAsync(
            new ListFormPersonDataLookupsRequest(), Ct))).Items);
        var reactivated = await RunAsync(tenantId, ownerId, service => service.UpdateAsync(
            Update(zone with { Version = inactive }, isActive: true), Ct));
        Assert.Equal(FormPersonDataErrors.SourceInvalidCode, reactivated.Error.Code);
        // Dado de baja y con su fuente dada de baja, se puede seguir renombrando.
        Value(await RunAsync(tenantId, ownerId, service => service.UpdateAsync(
            Update(zone with { Version = inactive }, isActive: false, name: "Zona vieja"), Ct)));
    }

    [Fact]
    public async Task Choosing_a_source_waits_for_whoever_deactivates_that_catalog_and_then_it_is_invalid()
    {
        var (owner, tenantId, ownerId) = await FormsTestData.BusinessAsync(factory, "Fuente bloqueada");
        owner.Dispose();
        var zones = await FormsTestData.CreateManualAsync(factory, tenantId, "Zonas", ("N", "Norte"));
        var key = FormCatalogRepository.LockKey(tenantId, zones.Id);
        var (connection, transaction) = await FormsTestData.HoldLockAsync(factory, key);
        Task<Result<FormPersonDataRow>> waiting;
        await using (connection)
        await using (transaction)
        {
            waiting = RunAsync(tenantId, ownerId, service => service.CreateAsync(
                new CreateFormPersonDataRequest("Zona", null, FormPersonDataType.Catalog, zones.Id), Ct));
            await FormsTestData.WaitForLockWaitersAsync(factory, key, 1);
            Assert.False(waiting.IsCompleted, "Elegir la fuente espera a quien guarda el catálogo.");
            await using (var deactivate = new NpgsqlCommand("""
                SELECT set_config('app.tenant_id', @tenant, true);
                UPDATE tenant."FormCatalogs" SET "IsActive" = false WHERE "Id" = @id;
                """, connection, transaction))
            {
                deactivate.Parameters.AddWithValue("tenant", tenantId.ToString());
                deactivate.Parameters.AddWithValue("id", zones.Id);
                await deactivate.ExecuteNonQueryAsync(Ct);
            }

            await transaction.CommitAsync(Ct);
        }

        Assert.Equal(FormPersonDataErrors.SourceInvalidCode, (await waiting).Error.Code);
    }

    private static CreateFormPersonDataRequest Text(string name) => new(name, null, FormPersonDataType.Text, null);

    private static UpdateFormPersonDataRequest Update(FormPersonDataRow row, bool? isActive = null, string? name = null,
        FormPersonDataType? type = null, Guid? catalogId = null) =>
        new(row.Id, name ?? row.Name, type ?? row.Type, type is null ? row.CatalogId : catalogId, isActive ?? row.IsActive, row.Version,
            null);

    private static UpdateFormCatalogRequest Deactivate(Guid catalogId, uint version) =>
        new(catalogId, "Zonas", null, false, version, null, null, null, null, null, null, null);

    private static string Filters(Guid personDataId) =>
        $$"""[{"fieldId": "{{Guid.NewGuid():D}}", "mode": "recipient", "personDataId": "{{personDataId:D}}"}]""";

    private static IReadOnlyList<FormCatalogFieldUsage>? Forms<T>(Result<T> result)
    {
        Assert.Equal(FormPersonDataErrors.InUseCode, result.IsFailure ? result.Error.Code : null);
        return (IReadOnlyList<FormCatalogFieldUsage>?)result.Error.Metadata!["forms"];
    }

    private static T Value<T>(Result<T> result)
    {
        Assert.True(result.IsSuccess, result.IsFailure ? result.Error.Code : null);
        return result.Value;
    }

    /// <summary>Corre el servicio en un alcance nuevo de la organización, como lo haría el pedido de esa persona.</summary>
    private async Task<T> RunAsync<T>(Guid tenantId, Guid userId, Func<IFormPersonDataService, Task<T>> run)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var accessor = services.GetRequiredService<IHttpContextAccessor>();
        accessor.HttpContext = new DefaultHttpContext
        {
            RequestServices = services,
            User = new ClaimsPrincipal(new ClaimsIdentity([new Claim("sub", userId.ToString("D"))], "test")),
        };
        try
        {
            // Con la clase de la organización, como el acceso de empresa: así se leen los permisos de quien lo pide.
            using var tenant = services.GetRequiredService<ITenantScope>().Enter(tenantId, TenantKind.Business);
            return await run(services.GetRequiredService<IFormPersonDataService>());
        }
        finally
        {
            accessor.HttpContext = null;
        }
    }

    private async Task<T> RunCatalogsAsync<T>(Guid tenantId, Func<IFormCatalogService, Task<T>> run)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        using var tenant = services.GetRequiredService<ITenantScope>().Enter(tenantId);
        return await run(services.GetRequiredService<IFormCatalogService>());
    }

    /// <summary>Una persona nueva de la organización y su membresía, con un rol que da exactamente esos permisos.</summary>
    private async Task<(Guid UserId, Guid MemberId)> MemberAsync(Guid tenantId, params string[] permissions)
    {
        using var client = FormsTestData.Client(factory);
        var account = await AccountJourney.RegisterAsync(factory, client, Ct);
        var memberId = await OrganizationJourney.AddActiveMemberAsync(factory, tenantId, account.UserId, Ct);
        await FormsTestData.GrantAsync(factory, tenantId, memberId, permissions);
        return (account.UserId, memberId);
    }

    // Los valores de una persona, escritos como la Api: con mt_app y el alcance de la organización (la carga es de B4).
    private async Task InsertValuesAsync(Guid tenantId, Guid memberId, Dictionary<Guid, string> values)
    {
        await using var connection = await RuntimeRoleConnection.OpenAsync(factory.RuntimeConnectionString, tenantId, Ct);
        await using var command = new NpgsqlCommand("""
            INSERT INTO tenant."FormPersonDataValues" ("Id", "TenantId", "CreatedAtUtc", "MemberId", "Values")
            VALUES (gen_random_uuid(), @tenant, now(), @member, @values::jsonb)
            """, connection);
        command.Parameters.AddWithValue("tenant", tenantId);
        command.Parameters.AddWithValue("member", memberId);
        command.Parameters.AddWithValue("values", System.Text.Json.JsonSerializer.Serialize(values));
        await command.ExecuteNonQueryAsync(Ct);
    }

    private async Task<string> ValuesOfAsync(Guid tenantId, Guid memberId)
    {
        await using var connection = await RuntimeRoleConnection.OpenAsync(factory.RuntimeConnectionString, tenantId, Ct);
        await using var command = new NpgsqlCommand("""
            SELECT "Values"::text FROM tenant."FormPersonDataValues" WHERE "MemberId" = @member
            """, connection);
        command.Parameters.AddWithValue("member", memberId);
        return (string)(await command.ExecuteScalarAsync(Ct))!;
    }

    // El filtro según quien lo recibe que deja la B7 en el jsonb de las preguntas, escrito a mano hasta que exista.
    private async Task AdminExecuteAsync(Guid tenantId, string sql, params (string Name, object Value)[] parameters)
    {
        await using var connection = new NpgsqlConnection(factory.AdminConnectionString);
        await connection.OpenAsync(Ct);
        await using var command = new NpgsqlCommand("SELECT set_config('app.tenant_id', @tenant, false);" + sql, connection);
        command.Parameters.AddWithValue("tenant", tenantId.ToString());
        foreach (var (name, value) in parameters) command.Parameters.AddWithValue(name, value);
        Assert.True(await command.ExecuteNonQueryAsync(Ct) > 0, "La prueba no encontró las preguntas que filtra.");
    }
}
