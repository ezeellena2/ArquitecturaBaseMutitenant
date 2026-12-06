using System.Data.Common;
using System.Security.Claims;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Forms;

/// <summary>
/// La oferta filtrada por destinatario contra la base (E16, B8): el miembro real de cada cuenta, los filtros con
/// <c>FieldValuesJson @&gt;</c> antes del tope y una fila más; a quien le falta el dato o tiene una opción de otra fuente no se le
/// manda y se dice cuál le falta; un filtro que dejó de funcionar frena; a un cliente, los fijos sí y los según quien lo recibe no;
/// la vista oficial, solo con los fijos (176); y con 10.000 opciones, con índice y sin traer la lista entera
/// (<c>EXPLAIN (ANALYZE, FORMAT JSON)</c>).
/// </summary>
[Collection(ApiTestGroup.Name)]
public sealed class FormRecipientFilterOfferTests(ApiFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Each_zone_gets_its_options_and_missing_data_another_source_a_broken_filter_and_a_customer_stop_the_offer()
    {
        var (owner, tenantId, ownerId) = await FormsTestData.BusinessAsync(factory, "Oferta filtrada");
        owner.Dispose();
        var zones = await FormsTestData.CreateManualAsync(factory, tenantId, "Zonas", ("N", "Norte"), ("S", "Sur"));
        var kinds = await FormsTestData.CreateManualAsync(factory, tenantId, "Rubros", ("F", "Frío"));
        var zoneIds = await OptionIdsAsync(tenantId, zones.Id);
        var providers = await ProvidersAsync(tenantId, zones.Id,
            ("P1", "Frigorífico Norte", zoneIds["N"], "Frío"),
            ("P2", "Ferretería Norte", zoneIds["N"], "Seco"),
            ("P3", "Frigorífico Sur", zoneIds["S"], "Frío"),
            ("P4", "Lácteos Sur", zoneIds["S"], "Frío"));
        var zone = await ZoneDataAsync(tenantId, ownerId, zones.Id);

        var north = await MemberWithValueAsync(tenantId, zone.Id, zoneIds["N"]);
        var south = await MemberWithValueAsync(tenantId, zone.Id, zoneIds["S"]);
        var withoutData = await MemberWithValueAsync(tenantId, zone.Id, null);
        var otherSource = await MemberWithValueAsync(tenantId, zone.Id, (await OptionIdsAsync(tenantId, kinds.Id))["F"]);

        var byZone = Question(providers, new StructuredOptionFilter(providers.Fields[0].Id, zone.Id, null),
            new StructuredOptionFilter(providers.Fields[1].Id, null, "Frío"));
        var fixedOnly = Question(providers, new StructuredOptionFilter(providers.Fields[1].Id, null, "Frío"));

        // Dos zonas: cada persona recibe las opciones de la suya.
        Assert.Equal(["Frigorífico Norte"], Texts(await OfferAsync(tenantId, byZone, StructuredRecipient.Member(north)), byZone));
        Assert.Equal(["Frigorífico Sur", "Lácteos Sur"], Texts(await OfferAsync(tenantId, byZone, StructuredRecipient.Member(south)), byZone));

        // Sin el dato, o con una opción que no es de la fuente actual del dato: el motivo con el dato y la cantidad, sin opciones.
        foreach (var user in new[] { withoutData, otherSource })
        {
            var refused = await OfferAsync(tenantId, byZone, StructuredRecipient.Member(user));
            var problem = Assert.Single(refused.Problems);
            Assert.Equal((FormOfferErrors.RecipientDataMissingCode, "Zona"), (problem.Code, problem.DataName!));
            Assert.Equal(0, Assert.Single(refused.OptionCounts).Count);
            Assert.Empty(refused.Offers[byZone.FieldId]);
        }

        // Un cliente: los filtros fijos sí; uno según quien lo recibe, no.
        var customer = StructuredRecipient.Contact(Guid.NewGuid());
        Assert.Equal(["Frigorífico Norte", "Frigorífico Sur", "Lácteos Sur"], Texts(await OfferAsync(tenantId, fixedOnly, customer), fixedOnly));
        Assert.Equal(FormOfferErrors.NotForCustomersCode, Assert.Single((await OfferAsync(tenantId, byZone, customer)).Problems).Code);

        // La vista oficial: los filtros fijos, sin los según quien lo recibe (176).
        Assert.Equal(["Frigorífico Norte", "Frigorífico Sur", "Lácteos Sur"],
            (await PreviewAsync(tenantId, ownerId, byZone))[byZone.FieldId].Select(sample => sample.Text));

        // Un dato dado de baja: el filtro dejó de funcionar y frena el envío, nunca la lista entera.
        await RuntimeExecuteAsync(tenantId, """UPDATE tenant."FormPersonDataDefinitions" SET "IsActive" = false WHERE "Id" = @id""",
            ("id", zone.Id));
        var broken = await OfferAsync(tenantId, byZone, StructuredRecipient.Member(north));
        Assert.Equal(FormOfferErrors.FilterUnavailableCode, Assert.Single(broken.Problems).Code);
        Assert.Empty(broken.Offers[byZone.FieldId]);
    }

    [Fact]
    public async Task Ten_thousand_options_filter_in_the_database_with_an_index_and_read_one_more_than_the_limit()
    {
        var capture = new SqlReadCapture();
        using var host = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            services.AddDbContext<ApplicationDbContext>(options => options.AddInterceptors(capture))));
        var (owner, tenantId, ownerId) = await FormsTestData.BusinessAsync(factory, host, "Oferta filtrada 10k");
        owner.Dispose();
        var zones = await FormsTestData.CreateManualAsync(factory, tenantId, "Zonas", ("N", "Norte"), ("S", "Sur"), ("E", "Este"));
        var zoneIds = await OptionIdsAsync(tenantId, zones.Id);
        var providers = await FormsTestData.CreateManualAsync(factory, tenantId, "Proveedores 10k", [ZoneField(zones.Id), KindField()],
            [.. Enumerable.Range(1, FormCatalogLimits.MaxItems).Select(index => ($"C{index:D5}", $"Proveedor {index:D5}"))]);
        // Tres en el este; los demás, mitad en el norte y mitad en el sur.
        await RuntimeExecuteAsync(tenantId, """
            UPDATE tenant."FormCatalogItems" SET "FieldValuesJson" = jsonb_build_object('zona',
                CASE WHEN "Position" < 3 THEN @east WHEN "Position" % 2 = 0 THEN @north ELSE @south END, 'rubro', 'Frío')
            WHERE "CatalogId" = @catalog
            """, ("east", zoneIds["E"].ToString("D")), ("north", zoneIds["N"].ToString("D")), ("south", zoneIds["S"].ToString("D")),
            ("catalog", providers.Id));
        await AnalyzeAsync();
        var zone = await ZoneDataAsync(tenantId, ownerId, zones.Id);
        var north = await MemberWithValueAsync(tenantId, zone.Id, zoneIds["N"]);
        var east = await MemberWithValueAsync(tenantId, zone.Id, zoneIds["E"]);
        var choice = Question(providers, new StructuredOptionFilter(providers.Fields[0].Id, zone.Id, null),
            new StructuredOptionFilter(providers.Fields[1].Id, null, "Frío"));

        capture.Clear();
        var crowded = await OfferAsync(tenantId, choice, StructuredRecipient.Member(north), host);
        var problem = Assert.Single(crowded.Problems);
        Assert.Equal((FormOfferErrors.TooManyOptionsCode, (int?)FormLimits.MaxCatalogChoiceOptions), (problem.Code, problem.MaxOptions));
        Assert.Equal(FormLimits.MaxCatalogChoiceOptions + 1, Assert.Single(crowded.OptionCounts).Count);
        await AssertFilteredWithIndexAsync(tenantId, capture.Reads(), FormLimits.MaxCatalogChoiceOptions + 1);

        capture.Clear();
        var few = await OfferAsync(tenantId, choice, StructuredRecipient.Member(east), host);
        Assert.Equal(["Proveedor 00001", "Proveedor 00002", "Proveedor 00003"], Texts(few, choice));
        await AssertFilteredWithIndexAsync(tenantId, capture.Reads(), 3);
    }

    private static StructuredFormQuestion Question(FormCatalogResponse catalog, params StructuredOptionFilter[] filters) =>
        new(Guid.NewGuid(), StructuredQuestionType.Choice, "Proveedor", null, true, null, null, null, null, catalog.Id, null, [], filters);

    private static IEnumerable<string> Texts(FormOfferBuildResult result, StructuredFormQuestion question)
    {
        Assert.True(result.CanSend, result.Problems.Count == 0 ? null : result.Problems[0].Code);
        return result.Offers[question.FieldId].Select(option => option.Text);
    }

    private static FormCatalogFieldInput ZoneField(Guid zonesId) =>
        new(null, "f1", "zona", "Zona", FormCatalogFieldType.Catalog, zonesId, false, false, null, null, null, FormCatalogFieldRole.Filter);

    private static FormCatalogFieldInput KindField() =>
        new(null, "f2", "rubro", "Rubro", FormCatalogFieldType.Text, null, false, false, null, null, null, FormCatalogFieldRole.Filter);

    /// <summary>Los proveedores con su zona y su rubro, los dos campos «Filtro», escritos en sus valores como los guarda el catálogo.</summary>
    private async Task<FormCatalogResponse> ProvidersAsync(Guid tenantId, Guid zonesId,
        params (string Code, string Text, Guid Zone, string Kind)[] items)
    {
        var providers = await FormsTestData.CreateManualAsync(factory, tenantId, "Proveedores", [ZoneField(zonesId), KindField()],
            [.. items.Select(item => (item.Code, item.Text))]);
        foreach (var item in items)
        {
            await RuntimeExecuteAsync(tenantId, """
                UPDATE tenant."FormCatalogItems" SET "FieldValuesJson" = @values::jsonb WHERE "CatalogId" = @catalog AND "Code" = @code
                """, ("values", JsonSerializer.Serialize(new Dictionary<string, string> { ["zona"] = item.Zone.ToString("D"), ["rubro"] = item.Kind })),
                ("catalog", providers.Id), ("code", item.Code));
        }

        return providers;
    }

    private async Task<FormPersonDataRow> ZoneDataAsync(Guid tenantId, Guid ownerId, Guid zonesId)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var accessor = services.GetRequiredService<IHttpContextAccessor>();
        accessor.HttpContext = new DefaultHttpContext
        {
            RequestServices = services,
            User = new ClaimsPrincipal(new ClaimsIdentity([new Claim("sub", ownerId.ToString("D"))], "test")),
        };
        try
        {
            using var tenant = services.GetRequiredService<ITenantScope>().Enter(tenantId, TenantKind.Business);
            var created = await services.GetRequiredService<IFormPersonDataService>().CreateAsync(
                new CreateFormPersonDataRequest("Zona", null, FormPersonDataType.Catalog, zonesId), Ct);
            Assert.True(created.IsSuccess, created.IsFailure ? created.Error.Code : null);
            return created.Value;
        }
        finally
        {
            accessor.HttpContext = null;
        }
    }

    /// <summary>Una persona activa de la organización y, si lleva una, la opción guardada en su dato «Zona». Devuelve su cuenta.</summary>
    private async Task<Guid> MemberWithValueAsync(Guid tenantId, Guid zoneDataId, Guid? optionId)
    {
        using var client = FormsTestData.Client(factory);
        var account = await AccountJourney.RegisterAsync(factory, client, Ct);
        var memberId = await OrganizationJourney.AddActiveMemberAsync(factory, tenantId, account.UserId, Ct);
        if (optionId is { } option)
        {
            await RuntimeExecuteAsync(tenantId, """
                INSERT INTO tenant."FormPersonDataValues" ("Id", "TenantId", "CreatedAtUtc", "MemberId", "Values")
                VALUES (gen_random_uuid(), @tenant, now(), @member, @values::jsonb)
                """, ("tenant", tenantId), ("member", memberId),
                ("values", JsonSerializer.Serialize(new Dictionary<string, string> { [zoneDataId.ToString("D")] = option.ToString("D") })));
        }

        return account.UserId;
    }

    private Task<FormOfferBuildResult> OfferAsync(Guid tenantId, StructuredFormQuestion question, StructuredRecipient recipient,
        WebApplicationFactory<Program>? host = null) =>
        WithBuilderAsync(tenantId, host, builder => builder.BuildAsync(Version(question), recipient, "es-AR", Ct));

    private Task<IReadOnlyDictionary<Guid, IReadOnlyList<StructuredSampleOption>>> PreviewAsync(Guid tenantId, Guid viewerId,
        StructuredFormQuestion question) =>
        WithBuilderAsync(tenantId, null, builder => builder.BuildPreviewSamplesAsync(Version(question), viewerId,
            FormPreviewSampleAccess.Everything, "es-AR", Ct));

    private async Task<T> WithBuilderAsync<T>(Guid tenantId, WebApplicationFactory<Program>? host,
        Func<FormOfferBuilder, Task<T>> run)
    {
        await using var scope = (host ?? factory).Services.CreateAsyncScope();
        using var tenant = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(tenantId);
        return await run(scope.ServiceProvider.GetRequiredService<FormOfferBuilder>());
    }

    private static StructuredFormVersion Version(StructuredFormQuestion question) =>
        new(Guid.NewGuid(), Guid.NewGuid(), 1, "PRV", "Pedido a proveedores", StructuredFormAudience.Both, "Enviar", [question], [],
            new string('c', 64));

    private async Task<IReadOnlyDictionary<string, Guid>> OptionIdsAsync(Guid tenantId, Guid catalogId)
    {
        await using var connection = await RuntimeRoleConnection.OpenAsync(factory.RuntimeConnectionString, tenantId, Ct);
        await using var command = new NpgsqlCommand("""SELECT "Code", "Id" FROM tenant."FormCatalogItems" WHERE "CatalogId" = @catalog""",
            connection);
        command.Parameters.AddWithValue("catalog", catalogId);
        var ids = new Dictionary<string, Guid>(StringComparer.Ordinal);
        await using var reader = await command.ExecuteReaderAsync(Ct);
        while (await reader.ReadAsync(Ct)) ids[reader.GetString(0)] = reader.GetGuid(1);
        return ids;
    }

    // Escribe como la Api, con mt_app y el alcance de la organización.
    private async Task RuntimeExecuteAsync(Guid tenantId, string sql, params (string Name, object Value)[] parameters)
    {
        await using var connection = await RuntimeRoleConnection.OpenAsync(factory.RuntimeConnectionString, tenantId, Ct);
        await using var command = new NpgsqlCommand(sql, connection);
        foreach (var (name, value) in parameters) command.Parameters.AddWithValue(name, value);
        Assert.True(await command.ExecuteNonQueryAsync(Ct) > 0, "La prueba no escribió nada.");
    }

    private async Task AnalyzeAsync()
    {
        await using var connection = new NpgsqlConnection(factory.AdminConnectionString);
        await connection.OpenAsync(Ct);
        await using var command = new NpgsqlCommand("""ANALYZE tenant."FormCatalogItems";""", connection);
        await command.ExecuteNonQueryAsync(Ct);
    }

    /// <summary>
    /// La lectura filtrada de las opciones usa un índice, sin <c>Seq Scan</c> sobre las 10.000, y no trae más de una fila después
    /// del tope.
    /// </summary>
    private async Task AssertFilteredWithIndexAsync(Guid tenantId, IReadOnlyList<CapturedSql> reads, int maxRows)
    {
        var filtered = reads.Where(read => read.Sql.Contains("FormCatalogItems", StringComparison.Ordinal)
            && read.Sql.Contains("@>", StringComparison.Ordinal)).ToList();
        Assert.Single(filtered);

        await using var connection = new NpgsqlConnection(factory.AdminConnectionString);
        await connection.OpenAsync(Ct);
        await using (var setup = new NpgsqlCommand("SET enable_seqscan = off; SELECT set_config('app.tenant_id', @tenant, false)", connection))
        {
            setup.Parameters.AddWithValue("tenant", tenantId.ToString("D"));
            await setup.ExecuteNonQueryAsync(Ct);
        }

        await using var explain = new NpgsqlCommand("EXPLAIN (ANALYZE, FORMAT JSON) " + filtered[0].Sql, connection);
        foreach (var (name, value) in filtered[0].Parameters) explain.Parameters.AddWithValue(name, value);
        using var plan = JsonDocument.Parse((string)(await explain.ExecuteScalarAsync(Ct))!);
        var root = plan.RootElement[0].GetProperty("Plan");
        Assert.False(HasSeqScanOnItems(root), $"Leyó las opciones sin índice\n{filtered[0].Sql}\n{root}");
        Assert.True(root.GetProperty("Actual Rows").GetDouble() <= maxRows, $"Trajo más de {maxRows} filas\n{root}");
    }

    private static bool HasSeqScanOnItems(JsonElement node) =>
        (node.GetProperty("Node Type").GetString() == "Seq Scan"
            && node.TryGetProperty("Relation Name", out var relation) && relation.GetString() == "FormCatalogItems")
        || (node.TryGetProperty("Plans", out var children) && children.EnumerateArray().Any(HasSeqScanOnItems));

    private sealed record CapturedSql(string Sql, (string Name, object Value)[] Parameters);

    private sealed class SqlReadCapture : DbCommandInterceptor
    {
        private readonly List<CapturedSql> _reads = [];

        public void Clear()
        {
            lock (_reads) _reads.Clear();
        }

        public IReadOnlyList<CapturedSql> Reads()
        {
            lock (_reads) return [.. _reads];
        }

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand command, CommandEventData eventData,
            InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
        {
            if (command.CommandText.TrimStart().StartsWith("SELECT", StringComparison.Ordinal))
            {
                lock (_reads)
                {
                    _reads.Add(new CapturedSql(command.CommandText,
                        [.. command.Parameters.Cast<DbParameter>().Select(parameter => (parameter.ParameterName, parameter.Value ?? DBNull.Value))]));
                }
            }

            return base.ReaderExecutingAsync(command, eventData, result, cancellationToken);
        }
    }
}
