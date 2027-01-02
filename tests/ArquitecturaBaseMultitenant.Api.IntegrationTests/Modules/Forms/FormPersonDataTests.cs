using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Common.Exceptions;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Common;
using ArquitecturaBaseMultitenant.Application.Models.OrganizationUsers;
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
/// activo no se da de baja (<c>SourceInUse</c>). Los valores de las personas (B4) se guardan por delta bajo los bloqueos de los datos,
/// de la persona y de las fuentes, cada uno con su test de dos actores, y la tabla de valores ordena en SQL, sin correos ni
/// personas que se fueron.
/// </summary>
[Collection(ApiTestGroup.Name)]
public sealed partial class FormPersonDataTests(ApiFactory factory)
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
    public async Task Eight_creations_at_once_with_one_place_left_only_one_fits()
    {
        // KAN-675: con 19 datos activos queda un solo lugar y ocho altas llegan a la vez; el bloqueo de las definiciones
        // serializa el conteo, así que una entra y el resto recibe TooMany.
        var (owner, tenantId, ownerId) = await FormsTestData.BusinessAsync(factory, "Dato veinte x8");
        owner.Dispose();
        for (var index = 1; index < FormPersonDataDefinition.MaxActive; index++)
            Value(await RunAsync(tenantId, ownerId, service => service.CreateAsync(Text($"Dato {index}"), Ct)));
        var start = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        var tasks = Enumerable.Range(0, 8).Select(index => Task.Run(async () =>
        {
            await start.Task;
            return await RunAsync(tenantId, ownerId, service => service.CreateAsync(Text($"Nuevo {index}"), Ct));
        }, Ct)).ToArray();
        start.SetResult();
        var results = await Task.WhenAll(tasks);

        Assert.Single(results, result => result.IsSuccess);
        Assert.All(results.Where(result => result.IsFailure),
            result => Assert.Equal(FormPersonDataErrors.TooManyCode, result.Error.Code));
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

    /// <summary>
    /// E17 · B5: un formulario borrado sale de «Lo usan» de un dato y no frena darlo de baja (<c>Forms.PersonData.InUse</c>), ni por el
    /// borrador ni por la versión activa; uno dado de baja sigue contando.
    /// </summary>
    [Fact]
    public async Task A_deleted_form_leaves_used_by_and_does_not_hold_a_data_item_while_a_deactivated_one_does()
    {
        var (owner, tenantId, ownerId) = await FormsTestData.BusinessAsync(factory, "Dato y borrado");
        using var client = owner;
        var startUtc = new DateTime(2026, 12, 1, 12, 0, 0, DateTimeKind.Utc);
        var zone = Value(await RunAsync(tenantId, ownerId, service => service.CreateAsync(Text("Zona"), Ct)));
        var area = Value(await RunAsync(tenantId, ownerId, service => service.CreateAsync(Text("Área"), Ct)));
        var (deactivated, _, _) = await FormsTestData.SeedPublishedFormAsync(factory, tenantId, ownerId, "De baja", "BAJ", 0, startUtc);
        var (deleted, _, _) = await FormsTestData.SeedPublishedFormAsync(factory, tenantId, ownerId, "Borrado", "BOR", 0, startUtc);

        // «De baja» filtra con la zona en el borrador; «Borrado», con la zona y el área en el borrador y en la versión activa.
        await AdminExecuteAsync(tenantId, """
            UPDATE tenant."FormDefinitions" SET "Draft" = jsonb_set("Draft", '{questions,0,recipientFilters}', @filters::jsonb)
            WHERE "Id" = @form
            """, ("filters", Filters(zone.Id)), ("form", deactivated));
        await AdminExecuteAsync(tenantId, """
            UPDATE tenant."FormDefinitions" SET "Draft" = jsonb_set("Draft", '{questions,0,recipientFilters}', @filters::jsonb)
            WHERE "Id" = @form;
            UPDATE tenant."FormVersions" SET "Questions" = jsonb_set("Questions", '{0,recipientFilters}', @filters::jsonb)
            WHERE "DefinitionId" = @form;
            """, ("filters", $"[{Filters(zone.Id)[1..^1]}, {Filters(area.Id)[1..^1]}]"), ("form", deleted));

        using (var deactivation = await client.PostAsync($"{FormsTestData.Forms}/{deactivated}/deactivation", content: null, Ct))
        {
            Assert.Equal(HttpStatusCode.OK, deactivation.StatusCode);
        }

        var version = (await client.GetFromJsonAsync<JsonElement>($"{FormsTestData.Forms}/{deleted}", Ct)).GetProperty("version").GetUInt32();
        using (var deletion = await client.DeleteAsync($"{FormsTestData.Forms}/{deleted}?version={version}", Ct))
        {
            Assert.Equal(HttpStatusCode.NoContent, deletion.StatusCode);
        }

        var listed = Value(await RunAsync(tenantId, ownerId, service => service.ListAsync(new ListFormPersonDataRequest(), Ct))).Items
            .ToDictionary(row => row.Id);
        Assert.Equal(1, listed[zone.Id].UsedByCount);
        Assert.Equal(["De baja"], listed[zone.Id].UsedBy!);
        Assert.Equal(0, listed[area.Id].UsedByCount);
        Assert.Empty(listed[area.Id].UsedBy!);

        var usages = Forms(await RunAsync(tenantId, ownerId, service => service.UpdateAsync(Update(zone, isActive: false), Ct)));
        Assert.Equal([deactivated], usages!.Select(usage => usage.FormId).Distinct());
        Value(await RunAsync(tenantId, ownerId, service => service.UpdateAsync(Update(area, isActive: false), Ct)));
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

    // Con dos actores: mientras el borrado confirmado de «Zona» corre, otra persona guarda «Rubro» de Ana y todavía no confirmó. El
    // borrado espera la fila de Ana, la lee con lo que se guardó y termina sin un 409; los dos cambios quedan.
    [Fact]
    public async Task Confirming_the_removal_waits_for_whoever_saves_another_value_of_a_person_and_keeps_it()
    {
        var (owner, tenantId, ownerId) = await FormsTestData.BusinessAsync(factory, "Borrado y otra carga");
        owner.Dispose();
        var zones = await FormsTestData.CreateManualAsync(factory, tenantId, "Zonas", ("N", "Norte"));
        var zone = Value(await RunAsync(tenantId, ownerId, service => service.CreateAsync(Text("Zona"), Ct)));
        var area = Value(await RunAsync(tenantId, ownerId, service => service.CreateAsync(Text("Rubro"), Ct)));
        var (_, ana) = await MemberAsync(tenantId);
        await InsertValuesAsync(tenantId, ana, new Dictionary<Guid, string> { [zone.Id] = "Centro", [area.Id] = "Frío" });

        await using var connection = new NpgsqlConnection(factory.AdminConnectionString);
        await connection.OpenAsync(Ct);
        Task<Result<VersionResponse>> removing;
        await using (var transaction = await connection.BeginTransactionAsync(Ct))
        {
            await using (var save = new NpgsqlCommand("""
                SELECT set_config('app.tenant_id', @tenant, true);
                UPDATE tenant."FormPersonDataValues" SET "Values" = jsonb_set("Values", ARRAY[@area], '"Calor"') WHERE "MemberId" = @member;
                """, connection, transaction))
            {
                save.Parameters.AddWithValue("tenant", tenantId.ToString());
                save.Parameters.AddWithValue("area", area.Id.ToString("D"));
                save.Parameters.AddWithValue("member", ana);
                await save.ExecuteNonQueryAsync(Ct);
            }

            removing = RunAsync(tenantId, ownerId, service => service.UpdateAsync(
                Update(zone, type: FormPersonDataType.Catalog, catalogId: zones.Id) with { ConfirmValueRemoval = true }, Ct));
            await FormsTestData.WaitForRowWaiterAsync(factory, "tenant.\"FormPersonDataValues\"");
            Assert.False(removing.IsCompleted, "El borrado espera la fila que otra persona está guardando.");
            await transaction.CommitAsync(Ct);
        }

        Value(await removing);
        Assert.Equal($$"""{"{{area.Id:D}}": "Calor"}""", await ValuesOfAsync(tenantId, ana));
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

    [Fact]
    public async Task Saving_values_by_delta_keeps_what_is_absent_clears_null_and_marks_each_invalid_value_in_its_field()
    {
        var (owner, tenantId, ownerId) = await FormsTestData.BusinessAsync(factory, "Valores por delta");
        owner.Dispose();
        var zones = await FormsTestData.CreateManualAsync(factory, tenantId, "Zonas", ("N", "Norte"), ("S", "Sur"));
        var options = await OptionIdsAsync(tenantId, zones.Id);
        var zone = Value(await RunAsync(tenantId, ownerId, service => service.CreateAsync(
            new CreateFormPersonDataRequest("Zona", null, FormPersonDataType.Catalog, zones.Id), Ct)));
        var branch = Value(await RunAsync(tenantId, ownerId, service => service.CreateAsync(Text("Sucursal"), Ct)));
        var old = Value(await RunAsync(tenantId, ownerId, service => service.CreateAsync(Text("Viejo"), Ct)));
        Value(await RunAsync(tenantId, ownerId, service => service.UpdateAsync(Update(old, isActive: false), Ct)));
        var ana = await OrganizationJourney.AddNamedMemberAsync(factory, tenantId, "Ana", Ct);

        // La primera vez, sin versión: la opción va por su identidad canónica y el texto, limpio.
        var empty = Value(await RunAsync(tenantId, ownerId, service => service.GetMemberAsync(ana, Ct)));
        Assert.Equal([zone.Id, branch.Id], empty.Definitions.Select(data => data.Id));
        Assert.Empty(empty.Values);
        Assert.Null(empty.Version);
        var first = Value(await SaveValuesAsync(tenantId, ownerId, ana, null,
            (zone.Id, options["N"].ToString("D").ToUpperInvariant()), (branch.Id, "  Casa central​ ")));
        var read = Value(await RunAsync(tenantId, ownerId, service => service.GetMemberAsync(ana, Ct)));
        Assert.Equal(first.Version, read.Version);
        Assert.Equal(new FormPersonDataValueResponse(options["N"].ToString("D"), "Norte", Inactive: false), read.Values[zone.Id]);
        Assert.Equal(new FormPersonDataValueResponse("Casa central", "Casa central", Inactive: false), read.Values[branch.Id]);

        // Ausente conserva y null limpia; un texto en blanco limpia igual.
        var second = Value(await SaveValuesAsync(tenantId, ownerId, ana, first.Version, (branch.Id, null)));
        read = Value(await RunAsync(tenantId, ownerId, service => service.GetMemberAsync(ana, Ct)));
        Assert.Equal([zone.Id], read.Values.Keys);
        Assert.Equal(second.Version, read.Version);
        var third = Value(await SaveValuesAsync(tenantId, ownerId, ana, second.Version, (branch.Id, "Planta"), (zone.Id, "   ")));
        Assert.Equal($$"""{"{{branch.Id:D}}": "Planta"}""", await ValuesOfAsync(tenantId, ana));

        // Cada valor que no sirve, en su campo y en un solo error, sin guardar nada: un texto largo, una opción ajena a la fuente,
        // un dato dado de baja y uno que no existe.
        var unknown = Guid.NewGuid();
        var invalid = await SaveValuesAsync(tenantId, ownerId, ana, third.Version, (branch.Id, new string('a', FormsTextLimits.PersonDataText + 1)),
            (zone.Id, Guid.NewGuid().ToString("D")), (old.Id, "x"), (unknown, "x"));
        Assert.Equal(FormPersonDataErrors.ValueInvalidCode, invalid.IsFailure ? invalid.Error.Code : null);
        Assert.Equal(new[] { branch.Id, zone.Id, old.Id, unknown }.Select(id => $"values.{id:D}").Order(),
            ((ValidationError)invalid.Error).Errors.Keys.Order());
        Assert.Equal($$"""{"{{branch.Id:D}}": "Planta"}""", await ValuesOfAsync(tenantId, ana));
        Value(await SaveValuesAsync(tenantId, ownerId, ana, third.Version, (branch.Id, new string('a', FormsTextLimits.PersonDataText))));
    }

    [Fact]
    public async Task The_table_sorts_by_a_text_and_by_the_text_of_an_option_with_the_empty_ones_last_and_the_person_breaking_ties()
    {
        var (owner, tenantId, ownerId) = await FormsTestData.BusinessAsync(factory, "Tabla ordenada");
        owner.Dispose();
        var zones = await FormsTestData.CreateManualAsync(factory, tenantId, "Zonas", ("S", "Sur"), ("N", "Norte"));
        var options = await OptionIdsAsync(tenantId, zones.Id);
        var zone = Value(await RunAsync(tenantId, ownerId, service => service.CreateAsync(
            new CreateFormPersonDataRequest("Zona", null, FormPersonDataType.Catalog, zones.Id), Ct)));
        var branch = Value(await RunAsync(tenantId, ownerId, service => service.CreateAsync(Text("Sucursal"), Ct)));
        var ana = await OrganizationJourney.AddNamedMemberAsync(factory, tenantId, "Ana", Ct);
        var beto = await OrganizationJourney.AddNamedMemberAsync(factory, tenantId, "Beto", Ct);
        var carla = await OrganizationJourney.AddNamedMemberAsync(factory, tenantId, "Carla", Ct);
        var dario = await OrganizationJourney.AddNamedMemberAsync(factory, tenantId, "Darío", Ct);
        Value(await SaveValuesAsync(tenantId, ownerId, ana, null, (zone.Id, options["S"].ToString("D")), (branch.Id, "Casa central")));
        Value(await SaveValuesAsync(tenantId, ownerId, beto, null, (zone.Id, options["N"].ToString("D")), (branch.Id, "Planta")));
        Value(await SaveValuesAsync(tenantId, ownerId, dario, null, (zone.Id, options["N"].ToString("D"))));
        Guid[] mine = [ana, beto, carla, dario];

        async Task<Guid[]> OrderAsync(string sort, Guid? by = null)
        {
            var page = Value(await RunAsync(tenantId, ownerId, service => service.ListValuesAsync(
                new ListFormPersonDataValuesRequest { Sort = sort, SortAttributeId = by, PageSize = 50 }, Ct)));
            return [.. page.Items.Select(row => row.MemberId).Where(mine.Contains)];
        }

        Assert.Equal([ana, beto, carla, dario], await OrderAsync("name"));
        Assert.Equal([dario, carla, beto, ana], await OrderAsync("-name"));
        Assert.Equal([beto, dario, ana, carla], await OrderAsync("attribute", zone.Id));
        Assert.Equal([ana, beto, dario, carla], await OrderAsync("-attribute", zone.Id));
        Assert.Equal([ana, beto, carla, dario], await OrderAsync("attribute", branch.Id));
        Assert.Equal([beto, ana, carla, dario], await OrderAsync("-attribute", branch.Id));

        // La fila trae los valores de los datos activos, con el texto de la opción; sin valores, sin versión.
        var rows = Value(await RunAsync(tenantId, ownerId, service => service.ListValuesAsync(
            new ListFormPersonDataValuesRequest { Search = "ana", PageSize = 50 }, Ct))).Items;
        var row = Assert.Single(rows);
        Assert.Equal(("Ana", OrganizationUserState.Active), (row.Name, row.Status));
        Assert.Equal(["Sur", "Casa central"], row.Values.Values.Select(value => value.Label));
        Assert.Null(Value(await RunAsync(tenantId, ownerId, service => service.ListValuesAsync(
            new ListFormPersonDataValuesRequest { Search = "carla", PageSize = 50 }, Ct))).Items.Single().Version);

        // El dato que ordena tiene que ser uno activo de la organización.
        Assert.Equal("sortAttributeId", Field(await RunAsync(tenantId, ownerId, service => service.ListValuesAsync(
            new ListFormPersonDataValuesRequest { Sort = "attribute" }, Ct))));
        Assert.Equal("sortAttributeId", Field(await RunAsync(tenantId, ownerId, service => service.ListValuesAsync(
            new ListFormPersonDataValuesRequest { Sort = "attribute", SortAttributeId = Guid.NewGuid() }, Ct))));
        Value(await RunAsync(tenantId, ownerId, service => service.UpdateAsync(Update(branch, isActive: false), Ct)));
        Assert.Equal("sortAttributeId", Field(await RunAsync(tenantId, ownerId, service => service.ListValuesAsync(
            new ListFormPersonDataValuesRequest { Sort = "attribute", SortAttributeId = branch.Id }, Ct))));
    }

    [Fact]
    public async Task Saving_without_changes_compares_the_version_and_neither_writes_nor_audits_the_values()
    {
        var (owner, tenantId, ownerId) = await FormsTestData.BusinessAsync(factory, "Guardar sin cambios");
        owner.Dispose();
        var branch = Value(await RunAsync(tenantId, ownerId, service => service.CreateAsync(Text("Sucursal"), Ct)));
        var other = Value(await RunAsync(tenantId, ownerId, service => service.CreateAsync(Text("Rubro"), Ct)));
        var ana = await OrganizationJourney.AddNamedMemberAsync(factory, tenantId, "Ana", Ct);
        var saved = Value(await SaveValuesAsync(tenantId, ownerId, ana, null, (branch.Id, "Planta")));
        var before = await TraceOfAsync(tenantId, ana);
        Assert.True(before.Audits > 0, "La primera carga queda en la auditoría.");

        var same = Value(await SaveValuesAsync(tenantId, ownerId, ana, saved.Version, (branch.Id, " Planta "), (other.Id, null)));
        Assert.Equal(saved.Version, same.Version);
        Assert.Equal(before, await TraceOfAsync(tenantId, ana));

        await Assert.ThrowsAsync<ConcurrencyConflictException>(() => SaveValuesAsync(tenantId, ownerId, ana, saved.Version + 1));
        await Assert.ThrowsAsync<ConcurrencyConflictException>(() => SaveValuesAsync(tenantId, ownerId, ana, null, (branch.Id, "Planta")));
        var bruno = await OrganizationJourney.AddNamedMemberAsync(factory, tenantId, "Bruno", Ct);
        await Assert.ThrowsAsync<ConcurrencyConflictException>(() => SaveValuesAsync(tenantId, ownerId, bruno, saved.Version, (branch.Id, "Sur")));
        Assert.Equal(before, await TraceOfAsync(tenantId, ana));
    }

    [Fact]
    public async Task A_deactivated_option_is_kept_and_shown_as_inactive_but_is_not_chosen_again()
    {
        var (owner, tenantId, ownerId) = await FormsTestData.BusinessAsync(factory, "Opción de baja");
        owner.Dispose();
        var zones = await FormsTestData.CreateManualAsync(factory, tenantId, "Zonas", ("N", "Norte"), ("S", "Sur"));
        var options = await OptionIdsAsync(tenantId, zones.Id);
        var zone = Value(await RunAsync(tenantId, ownerId, service => service.CreateAsync(
            new CreateFormPersonDataRequest("Zona", null, FormPersonDataType.Catalog, zones.Id), Ct)));
        var branch = Value(await RunAsync(tenantId, ownerId, service => service.CreateAsync(Text("Sucursal"), Ct)));
        var ana = await OrganizationJourney.AddNamedMemberAsync(factory, tenantId, "Ana", Ct);
        var beto = await OrganizationJourney.AddNamedMemberAsync(factory, tenantId, "Beto", Ct);
        var north = options["N"].ToString("D");
        var saved = Value(await SaveValuesAsync(tenantId, ownerId, ana, null, (zone.Id, north)));
        await AdminExecuteAsync(tenantId, """UPDATE tenant."FormCatalogItems" SET "IsActive" = false WHERE "Id" = @id""", ("id", options["N"]));

        var choices = Value(await RunAsync(tenantId, ownerId, service => service.ListChoicesAsync(zone.Id, new ListFormPersonDataLookupsRequest(), Ct)));
        Assert.Equal(["Sur"], choices.Items.Select(choice => choice.Text));
        Assert.Equal(FormPersonDataErrors.NotFoundCode, (await RunAsync(tenantId, ownerId, service => service.ListChoicesAsync(
            branch.Id, new ListFormPersonDataLookupsRequest(), Ct))).Error.Code);
        Assert.Equal(new FormPersonDataValueResponse(north, "Norte", Inactive: true),
            Value(await RunAsync(tenantId, ownerId, service => service.GetMemberAsync(ana, Ct))).Values[zone.Id]);

        // Se conserva al guardar otro dato y al volver a mandar la misma opción; otra persona ya no la elige.
        saved = Value(await SaveValuesAsync(tenantId, ownerId, ana, saved.Version, (branch.Id, "Planta")));
        saved = Value(await SaveValuesAsync(tenantId, ownerId, ana, saved.Version, (zone.Id, north)));
        Assert.Contains(north, await ValuesOfAsync(tenantId, ana), StringComparison.Ordinal);
        Assert.Equal(FormPersonDataErrors.ValueInvalidCode, (await SaveValuesAsync(tenantId, ownerId, beto, null, (zone.Id, north))).Error.Code);
        var row = Value(await RunAsync(tenantId, ownerId, service => service.ListValuesAsync(
            new ListFormPersonDataValuesRequest { Search = "ana" }, Ct))).Items.Single();
        Assert.True(row.Values[zone.Id].Inactive);
    }

    [Fact]
    public async Task Two_saves_of_the_same_person_wait_for_each_other_and_the_second_one_is_a_conflict()
    {
        var (owner, tenantId, ownerId) = await FormsTestData.BusinessAsync(factory, "Dos guardados");
        owner.Dispose();
        var branch = Value(await RunAsync(tenantId, ownerId, service => service.CreateAsync(Text("Sucursal"), Ct)));
        var area = Value(await RunAsync(tenantId, ownerId, service => service.CreateAsync(Text("Rubro"), Ct)));
        var ana = await OrganizationJourney.AddNamedMemberAsync(factory, tenantId, "Ana", Ct);

        // Cada uno carga otro dato, así los dos llegan al bloqueo de la persona; dos que cargan el mismo dato esperan antes, en el suyo.
        var key = FormPersonDataRepository.MemberLockKey(tenantId, ana);
        var (connection, transaction) = await FormsTestData.HoldLockAsync(factory, key);
        Task<Result<VersionResponse>> first, second;
        await using (connection)
        await using (transaction)
        {
            first = SaveValuesAsync(tenantId, ownerId, ana, null, (branch.Id, "Planta"));
            second = SaveValuesAsync(tenantId, ownerId, ana, null, (area.Id, "Frío"));
            await FormsTestData.WaitForLockWaitersAsync(factory, key, 2);
            Assert.False(first.IsCompleted || second.IsCompleted, "Ningún guardado lee la fila mientras otro tiene a la persona.");
            await transaction.CommitAsync(Ct);
        }

        var outcomes = await Task.WhenAll(OutcomeAsync(first), OutcomeAsync(second));
        Assert.Single(outcomes, outcome => outcome == "saved");
        Assert.Single(outcomes, outcome => outcome == "conflict");
    }

    [Fact]
    public async Task A_value_waits_for_whoever_changes_its_data_item_or_its_source_and_then_it_is_invalid()
    {
        var (owner, tenantId, ownerId) = await FormsTestData.BusinessAsync(factory, "Valor bloqueado");
        owner.Dispose();
        var zones = await FormsTestData.CreateManualAsync(factory, tenantId, "Zonas", ("N", "Norte"), ("S", "Sur"));
        var options = await OptionIdsAsync(tenantId, zones.Id);
        var zone = Value(await RunAsync(tenantId, ownerId, service => service.CreateAsync(
            new CreateFormPersonDataRequest("Zona", null, FormPersonDataType.Catalog, zones.Id), Ct)));
        var branch = Value(await RunAsync(tenantId, ownerId, service => service.CreateAsync(Text("Sucursal"), Ct)));
        var ana = await OrganizationJourney.AddNamedMemberAsync(factory, tenantId, "Ana", Ct);

        // Quien da de baja el dato lo tiene bloqueado: la carga espera y después el dato ya no sirve.
        await HoldWhileAsync(tenantId, FormPersonDataRepository.DataLockKey(tenantId, branch.Id),
            () => SaveValuesAsync(tenantId, ownerId, ana, null, (branch.Id, "Planta")),
            """UPDATE tenant."FormPersonDataDefinitions" SET "IsActive" = false WHERE "Id" = @id""", branch.Id,
            result => Assert.Equal(FormPersonDataErrors.ValueInvalidCode, result.IsFailure ? result.Error.Code : null));

        // Quien guarda el catálogo lo tiene bloqueado: la carga espera y después la opción dada de baja ya no se elige.
        await HoldWhileAsync(tenantId, FormCatalogRepository.LockKey(tenantId, zones.Id),
            () => SaveValuesAsync(tenantId, ownerId, ana, null, (zone.Id, options["S"].ToString("D"))),
            """UPDATE tenant."FormCatalogItems" SET "IsActive" = false WHERE "Id" = @id""", options["S"],
            result => Assert.Equal(FormPersonDataErrors.ValueInvalidCode, result.IsFailure ? result.Error.Code : null));
    }

    [Fact]
    public async Task A_member_of_two_organizations_has_separate_values_and_each_one_only_reaches_its_own_people()
    {
        var (ownerA, tenantA, ownerIdA) = await FormsTestData.BusinessAsync(factory, "Primera");
        ownerA.Dispose();
        var (ownerB, tenantB, ownerIdB) = await FormsTestData.BusinessAsync(factory, "Segunda");
        ownerB.Dispose();
        var branchA = Value(await RunAsync(tenantA, ownerIdA, service => service.CreateAsync(Text("Sucursal"), Ct)));
        var branchB = Value(await RunAsync(tenantB, ownerIdB, service => service.CreateAsync(Text("Sucursal"), Ct)));
        var inA = await OrganizationJourney.AddNamedMemberAsync(factory, tenantA, "Ana", Ct);
        var userId = await UserOfAsync(tenantA, inA);
        var inB = await OrganizationJourney.AddActiveMemberAsync(factory, tenantB, userId, Ct);

        Value(await SaveValuesAsync(tenantA, ownerIdA, inA, null, (branchA.Id, "Centro")));
        Assert.Empty(Value(await RunAsync(tenantB, ownerIdB, service => service.GetMemberAsync(inB, Ct))).Values);
        var savedB = Value(await SaveValuesAsync(tenantB, ownerIdB, inB, null, (branchB.Id, "Norte")));
        Assert.Equal("Centro", Value(await RunAsync(tenantA, ownerIdA, service => service.GetMemberAsync(inA, Ct))).Values[branchA.Id].Label);
        Assert.Equal("Norte", Value(await RunAsync(tenantB, ownerIdB, service => service.GetMemberAsync(inB, Ct))).Values[branchB.Id].Label);

        // La persona y el dato de la otra organización no se alcanzan.
        Assert.Equal(FormPersonDataErrors.MemberNotFoundCode, (await RunAsync(tenantB, ownerIdB, service => service.GetMemberAsync(inA, Ct))).Error.Code);
        Assert.Equal(FormPersonDataErrors.MemberNotFoundCode, (await SaveValuesAsync(tenantB, ownerIdB, inA, null, (branchB.Id, "x"))).Error.Code);
        Assert.Equal(FormPersonDataErrors.ValueInvalidCode, (await SaveValuesAsync(tenantB, ownerIdB, inB, savedB.Version, (branchA.Id, "x"))).Error.Code);
        Assert.Equal(FormPersonDataErrors.NotFoundCode, (await RunAsync(tenantB, ownerIdB, service => service.ListChoicesAsync(
            branchA.Id, new ListFormPersonDataLookupsRequest(), Ct))).Error.Code);
        var rows = Value(await RunAsync(tenantB, ownerIdB, service => service.ListValuesAsync(new ListFormPersonDataValuesRequest(), Ct))).Items;
        Assert.DoesNotContain(rows, row => row.MemberId == inA);
        Assert.Equal("Norte", rows.Single(row => row.MemberId == inB).Values[branchB.Id].Label);
    }

    [Fact]
    public async Task The_table_pages_the_people_of_the_organization_without_emails_or_the_ones_who_left()
    {
        var (owner, tenantId, ownerId) = await FormsTestData.BusinessAsync(factory, "Tabla paginada");
        owner.Dispose();
        var people = new List<Guid>();
        for (var index = 1; index <= 11; index++)
            people.Add(await OrganizationJourney.AddNamedMemberAsync(factory, tenantId, $"Persona {index:00}", Ct));
        await AdminExecuteAsync(tenantId, """UPDATE tenant."Members" SET "Status" = 'Removed', "PeriodId" = NULL WHERE "Id" = @id""", ("id", people[0]));

        var first = Value(await RunAsync(tenantId, ownerId, service => service.ListValuesAsync(new ListFormPersonDataValuesRequest(), Ct)));
        var second = Value(await RunAsync(tenantId, ownerId, service => service.ListValuesAsync(new ListFormPersonDataValuesRequest { Page = 2 }, Ct)));
        Assert.Equal((11, 10, 1), (first.TotalCount, first.Items.Count, second.Items.Count));
        Guid[] listed = [.. first.Items.Concat(second.Items).Select(row => row.MemberId)];
        Assert.Equal(11, listed.Distinct().Count());
        Assert.DoesNotContain(people[0], listed);
        Assert.Equal(FormPersonDataErrors.MemberNotFoundCode, (await RunAsync(tenantId, ownerId, service => service.GetMemberAsync(people[0], Ct))).Error.Code);
        Assert.DoesNotContain("@", JsonSerializer.Serialize(first), StringComparison.Ordinal);
        Assert.Single(Value(await RunAsync(tenantId, ownerId, service => service.ListValuesAsync(
            new ListFormPersonDataValuesRequest { Search = "persona 02", Status = OrganizationUserState.Active }, Ct))).Items);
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

    private Task<Result<VersionResponse>> SaveValuesAsync(Guid tenantId, Guid userId, Guid memberId, uint? version,
        params (Guid DataId, string? Value)[] values) =>
        RunAsync(tenantId, userId, service => service.UpdateMemberAsync(new UpdateMemberPersonDataRequest(memberId,
            values.ToDictionary(pair => pair.DataId, pair => pair.Value), version), Ct));

    private static async Task<string> OutcomeAsync(Task<Result<VersionResponse>> save)
    {
        try
        {
            return (await save).IsSuccess ? "saved" : "failed";
        }
        catch (ConcurrencyConflictException)
        {
            return "conflict";
        }
    }

    private static string? Field<T>(Result<T> result) =>
        result.IsFailure && result.Error is ValidationError error ? Assert.Single(error.Errors.Keys) : null;

    /// <summary>
    /// Toma el bloqueo como otro actor, arranca la carga, espera a que quede esperándolo, escribe el cambio del otro actor en su
    /// transacción y la confirma: la carga sigue después y lee lo que quedó.
    /// </summary>
    private async Task HoldWhileAsync(Guid tenantId, string key, Func<Task<Result<VersionResponse>>> save, string sql, Guid id,
        Action<Result<VersionResponse>> check)
    {
        var (connection, transaction) = await FormsTestData.HoldLockAsync(factory, key);
        Task<Result<VersionResponse>> waiting;
        await using (connection)
        await using (transaction)
        {
            waiting = save();
            await FormsTestData.WaitForLockWaitersAsync(factory, key, 1);
            Assert.False(waiting.IsCompleted, "La carga espera a quien tiene el bloqueo.");
            await using (var command = new NpgsqlCommand("SELECT set_config('app.tenant_id', @tenant, true);" + sql, connection, transaction))
            {
                command.Parameters.AddWithValue("tenant", tenantId.ToString());
                command.Parameters.AddWithValue("id", id);
                await command.ExecuteNonQueryAsync(Ct);
            }

            await transaction.CommitAsync(Ct);
        }

        check(await waiting);
    }

    private async Task<IReadOnlyDictionary<string, Guid>> OptionIdsAsync(Guid tenantId, Guid catalogId)
    {
        await using var connection = await RuntimeRoleConnection.OpenAsync(factory.RuntimeConnectionString, tenantId, Ct);
        await using var command = new NpgsqlCommand("""
            SELECT "Code", "Id" FROM tenant."FormCatalogItems" WHERE "CatalogId" = @catalog
            """, connection);
        command.Parameters.AddWithValue("catalog", catalogId);
        var ids = new Dictionary<string, Guid>(StringComparer.Ordinal);
        await using var reader = await command.ExecuteReaderAsync(Ct);
        while (await reader.ReadAsync(Ct)) ids[reader.GetString(0)] = reader.GetGuid(1);
        return ids;
    }

    private async Task<Guid> UserOfAsync(Guid tenantId, Guid memberId)
    {
        await using var connection = await RuntimeRoleConnection.OpenAsync(factory.RuntimeConnectionString, tenantId, Ct);
        await using var command = new NpgsqlCommand("""SELECT "UserId" FROM tenant."Members" WHERE "Id" = @member""", connection);
        command.Parameters.AddWithValue("member", memberId);
        return (Guid)(await command.ExecuteScalarAsync(Ct))!;
    }

    // Cuántas entradas de auditoría tiene la fila de valores de la persona y cuándo se escribió por última vez.
    private async Task<(int Audits, DateTime? ModifiedAtUtc)> TraceOfAsync(Guid tenantId, Guid memberId)
    {
        await using var connection = new NpgsqlConnection(factory.AdminConnectionString);
        await connection.OpenAsync(Ct);
        await using (var scope = new NpgsqlCommand("SELECT set_config('app.tenant_id', @tenant, false)", connection))
        {
            scope.Parameters.AddWithValue("tenant", tenantId.ToString());
            await scope.ExecuteNonQueryAsync(Ct);
        }

        await using var command = new NpgsqlCommand("""
            SELECT (SELECT count(*)::int FROM tenant."AuditEntries" AS a WHERE a."TenantId" = v."TenantId" AND a."EntityId" = v."Id"),
                   v."ModifiedAtUtc"
            FROM tenant."FormPersonDataValues" AS v WHERE v."TenantId" = @tenant AND v."MemberId" = @member
            """, connection);
        command.Parameters.AddWithValue("tenant", tenantId);
        command.Parameters.AddWithValue("member", memberId);
        await using var reader = await command.ExecuteReaderAsync(Ct);
        Assert.True(await reader.ReadAsync(Ct));
        return (reader.GetInt32(0), reader.IsDBNull(1) ? null : reader.GetDateTime(1));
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
