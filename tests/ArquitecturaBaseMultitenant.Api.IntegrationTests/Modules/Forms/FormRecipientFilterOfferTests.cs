using System.Data.Common;
using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.WhatsApp;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;
using ArquitecturaBaseMultitenant.Domain.Auditing;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using ArquitecturaBaseMultitenant.Infrastructure.Modules.Forms.Persistence.Repositories;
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
/// (<c>EXPLAIN (ANALYZE, FORMAT JSON)</c>). «Como si lo recibiera» y el máximo por persona (B9) por sus rutas: los tres estados, la
/// cuenta en SQL entre quienes pueden responder, sin escribir ni esperar los bloqueos de otro, y la organización de cada uno. Y los
/// avisos y problemas de publicar (B10), con la misma cuenta.
/// </summary>
[Collection(ApiTestGroup.Name)]
public sealed class FormRecipientFilterOfferTests(ApiFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_dependent_list_accepts_the_source_alias_and_the_copy_keeps_the_resolved_reference()
    {
        var (client, tenantId, ownerId) = await FormsTestData.BusinessAsync(factory, "Listas dependientes");
        using var owner = client;
        var zones = await FormsTestData.CreateManualAsync(factory, tenantId, "Zonas", ("N", "Norte"));
        var north = (await OptionIdsAsync(tenantId, zones.Id))["N"];
        var providers = await ProvidersAsync(tenantId, zones.Id, ("P", "Proveedor norte", north, "Frío"));
        var alias = Guid.NewGuid();
        var (formId, fields) = await CreateFormAsync(owner, "Pedido dependiente", "Employees",
            new { type = "Choice", label = "Zona", required = true, catalogId = zones.Id, clientFieldId = alias },
            new
            {
                type = "Choice",
                label = "Proveedor",
                required = true,
                catalogId = providers.Id,
                recipientFilters = new[] { new { fieldId = providers.Fields[0].Id, mode = "answer", sourceFieldId = alias } }
            });

        using var request = new HttpRequestMessage(HttpMethod.Post, $"{FormsTestData.Forms}/{formId:D}/copies")
        {
            Content = JsonContent.Create(new { name = "Pedido dependiente copiado", prefix = "PDC" }),
        };
        request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString("D"));
        using var response = await owner.SendAsync(request, Ct);
        var body = await response.Content.ReadAsStringAsync(Ct);
        Assert.True(response.StatusCode == HttpStatusCode.Created, body);
        using var copy = JsonDocument.Parse(body);
        var copyId = copy.RootElement.GetProperty("id").GetGuid();
        using var detail = await owner.GetAsync($"{FormsTestData.Forms}/{copyId:D}", Ct);
        detail.EnsureSuccessStatusCode();
        using var document = JsonDocument.Parse(await detail.Content.ReadAsStringAsync(Ct));
        var filter = document.RootElement.GetProperty("questions")[1].GetProperty("recipientFilters")[0];
        Assert.NotEqual(alias, fields[0]);
        Assert.Equal(fields[0], filter.GetProperty("sourceFieldId").GetGuid());
        Assert.Equal("answer", filter.GetProperty("mode").GetString());

        await FormsTestData.PublishWithRecordsAsync(factory, tenantId, formId, ownerId, 0,
            TimeProvider.System.GetUtcNow().UtcDateTime, (_, _) => []);
        var url = $"{FormsTestData.Forms}/{formId:D}/entry/questions/{fields[1]:D}/options";
        using var summary = await owner.GetAsync($"{url}?pageSize=1&dependsOn={north:D}", Ct);
        Assert.Equal(HttpStatusCode.OK, summary.StatusCode);
        using var options = JsonDocument.Parse(await summary.Content.ReadAsStreamAsync(Ct));
        Assert.Equal(1, options.RootElement.GetProperty("totalCount").GetInt32());
        Assert.Equal("Proveedor norte", options.RootElement.GetProperty("items")[0].GetProperty("text").GetString());

        using var noOrigin = await owner.GetAsync($"{url}?pageSize=1", Ct);
        Assert.Equal(HttpStatusCode.BadRequest, noOrigin.StatusCode);
        using var unfilteredPage = await owner.GetAsync($"{url}?dependsOn={north:D}", Ct);
        unfilteredPage.EnsureSuccessStatusCode();
        using var defaultPage = JsonDocument.Parse(await unfilteredPage.Content.ReadAsStreamAsync(Ct));
        Assert.Equal(50, defaultPage.RootElement.GetProperty("pageSize").GetInt32());
    }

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

        // En la app, el filtrado ocurre antes de la segunda página y no aplica el tope de WhatsApp.
        capture.Clear();
        var web = await WithBuilderAsync(tenantId, host, builder => builder.ReadEntryPageAsync(choice,
            StructuredRecipient.Member(north), new HashSet<Guid>(), new FormEntryOptionsRequest { Page = 2, PageSize = 50 }, Ct));
        Assert.True(web.IsSuccess, web.IsFailure ? web.Error.Code : null);
        Assert.Equal(4_998, web.Value.TotalCount);
        Assert.True(web.Value.HasNext);
        Assert.Equal(50, web.Value.Items.Count);
        Assert.Equal("Proveedor 00105", web.Value.Items[0].Text);
        await AssertFilteredWithIndexAsync(tenantId,
            [.. capture.Reads().Where(read => read.Sql.Contains("LIMIT", StringComparison.Ordinal))], 50);
    }

    [Fact]
    public async Task As_if_received_is_ready_misses_the_data_or_stops_on_a_broken_filter_and_the_maximum_counts_who_can_answer()
    {
        var (owner, tenantId, ownerId) = await FormsTestData.BusinessAsync(factory, "Como si lo recibiera");
        using var client = owner;
        var zones = await FormsTestData.CreateManualAsync(factory, tenantId, "Zonas", ("N", "Norte"), ("S", "Sur"), ("E", "Este"));
        var zoneIds = await OptionIdsAsync(tenantId, zones.Id);
        var providers = await ProvidersAsync(tenantId, zones.Id,
            ("P1", "Frigorífico Norte", zoneIds["N"], "Frío"),
            ("P2", "Ferretería Norte", zoneIds["N"], "Seco"),
            ("P3", "Frigorífico Sur", zoneIds["S"], "Frío"),
            ("P4", "Lácteos Sur", zoneIds["S"], "Frío"),
            ("P5", "Depósito Este", zoneIds["E"], "Frío"),
            ("P6", "Cámara Este", zoneIds["E"], "Frío"),
            ("P7", "Hielo Este", zoneIds["E"], "Frío"));
        var zone = await ZoneDataAsync(tenantId, ownerId, zones.Id);
        var north = await PersonAsync(tenantId, "Nora Norte", zone.Id, zoneIds["N"], Permissions.Forms.RecordsCreate);
        var south = await PersonAsync(tenantId, "Sara Sur", zone.Id, zoneIds["S"], Permissions.Forms.RecordsCreate);
        var withoutData = await PersonAsync(tenantId, "Mara Sin Zona", zone.Id, null, Permissions.Forms.RecordsCreate);
        // El este tiene más opciones, pero quien vive ahí no puede responder: no cuenta para el máximo ni para las que no tienen el dato.
        await PersonAsync(tenantId, "Ema Este", zone.Id, zoneIds["E"]);
        object[] byZone = [Recipient(providers.Fields[0].Id, zone.Id), Fixed(providers.Fields[1].Id, "Frío")];

        // «Lista»: lo que le llega a la persona de ejemplo, con el total exacto.
        using (var ready = await PostOkAsync(client, providers.Id, "offer-previews", new { sampleMemberId = south, multiple = false, filters = byZone }))
        {
            Assert.Equal(("Ready", 2), (ready.RootElement.GetProperty("status").GetString(), ready.RootElement.GetProperty("total").GetInt32()));
            Assert.Equal(["Frigorífico Sur", "Lácteos Sur"], Texts(ready));
        }

        // «Le falta el dato»: cuál, sin opciones.
        using (var missing = await PostOkAsync(client, providers.Id, "offer-previews",
            new { sampleMemberId = withoutData, multiple = false, filters = byZone }))
        {
            Assert.Equal(("RecipientDataMissing", "Zona"),
                (missing.RootElement.GetProperty("status").GetString(), missing.RootElement.GetProperty("missingData").GetString()));
            Assert.Empty(Texts(missing));
        }

        // Sin persona de ejemplo, la vista oficial: solo los filtros fijos (176).
        using (var official = await PostOkAsync(client, providers.Id, "offer-previews", new { multiple = false, filters = byZone }))
            Assert.Equal(6, official.RootElement.GetProperty("total").GetInt32());

        // El máximo: el sur, con dos; el este no cuenta. Sin la zona, Mara y la dueña, que también puede responder.
        using (var maximum = await PostOkAsync(client, providers.Id, "offer-maximums", new { multiple = false, filters = byZone }))
        {
            var root = maximum.RootElement;
            Assert.Equal((2, "Sur", FormLimits.MaxCatalogChoiceOptions),
                (root.GetProperty("max").GetInt32(), root.GetProperty("maxLabel").GetString(), root.GetProperty("limit").GetInt32()));
            var people = Assert.Single(root.GetProperty("peopleWithoutData").EnumerateArray());
            Assert.Equal((zone.Id, "Zona", 2), (people.GetProperty("personDataId").GetGuid(), people.GetProperty("name").GetString(),
                people.GetProperty("count").GetInt32()));
        }

        using (var several = await PostOkAsync(client, providers.Id, "offer-maximums", new { multiple = true, filters = byZone }))
            Assert.Equal(FormLimits.MaxMultiChoiceOptions, several.RootElement.GetProperty("limit").GetInt32());

        // Solo filtros fijos: las opciones que dejan, sin combinación ni personas.
        using (var fixedOnly = await PostOkAsync(client, providers.Id, "offer-maximums",
            new { multiple = false, filters = new[] { Fixed(providers.Fields[1].Id, "Frío") } }))
        {
            Assert.Equal(6, fixedOnly.RootElement.GetProperty("max").GetInt32());
            Assert.Equal(JsonValueKind.Null, fixedOnly.RootElement.GetProperty("maxLabel").ValueKind);
            Assert.Equal(0, fixedOnly.RootElement.GetProperty("peopleWithoutData").GetArrayLength());
        }

        // Un dato dado de baja: «El filtro no funciona», sin opciones; el máximo marca el filtro.
        await RuntimeExecuteAsync(tenantId, """UPDATE tenant."FormPersonDataDefinitions" SET "IsActive" = false WHERE "Id" = @id""",
            ("id", zone.Id));
        using (var broken = await PostOkAsync(client, providers.Id, "offer-previews", new { sampleMemberId = north, multiple = false, filters = byZone }))
        {
            Assert.Equal(("FilterUnavailable", 0), (broken.RootElement.GetProperty("status").GetString(), broken.RootElement.GetProperty("total").GetInt32()));
            Assert.Empty(Texts(broken));
        }

        await AssertProblemAsync(client, providers.Id, "offer-maximums", new { multiple = false, filters = byZone }, HttpStatusCode.BadRequest,
            FormDraftErrors.RecipientFilterInvalidCode, "filters.0");
    }

    /// <summary>
    /// «Como si lo recibiera» no deja deducir el dato de una persona a quien no lo puede ver (decisión del 2026-12-06): con solo
    /// <c>formcatalogs.read</c>, elegir una persona de ejemplo no cambia nada y llega la vista oficial, sin «Le falta el dato»; con
    /// <c>users.manage</c>, como en la pestaña «Datos» de la ficha, o con <c>formpersondata.manage</c> y <c>users.read</c>, como en
    /// la tabla de valores, llega lo de esa persona.
    /// </summary>
    [Fact]
    public async Task As_if_received_uses_the_sample_person_data_only_for_who_can_already_see_it()
    {
        var (owner, tenantId, ownerId) = await FormsTestData.BusinessAsync(factory, "Como si lo recibiera, con permisos");
        owner.Dispose();
        var zones = await FormsTestData.CreateManualAsync(factory, tenantId, "Zonas", ("N", "Norte"), ("S", "Sur"));
        var zoneIds = await OptionIdsAsync(tenantId, zones.Id);
        var providers = await ProvidersAsync(tenantId, zones.Id,
            ("P1", "Frigorífico Norte", zoneIds["N"], "Frío"),
            ("P2", "Frigorífico Sur", zoneIds["S"], "Frío"),
            ("P3", "Lácteos Sur", zoneIds["S"], "Frío"));
        var zone = await ZoneDataAsync(tenantId, ownerId, zones.Id);
        var south = await PersonAsync(tenantId, "Sara Sur", zone.Id, zoneIds["S"]);
        var withoutData = await PersonAsync(tenantId, "Mara Sin Zona", zone.Id, null);
        object[] byZone = [Recipient(providers.Fields[0].Id, zone.Id), Fixed(providers.Fields[1].Id, "Frío")];

        using (var designer = await FormsTestData.MemberAsync(factory, tenantId, Permissions.Forms.CatalogsRead))
        {
            foreach (var sample in new[] { south, withoutData })
            {
                using var official = await PostOkAsync(designer, providers.Id, "offer-previews",
                    new { sampleMemberId = sample, multiple = false, filters = byZone });
                var root = official.RootElement;
                Assert.Equal(("Ready", 3, JsonValueKind.Null),
                    (root.GetProperty("status").GetString(), root.GetProperty("total").GetInt32(), root.GetProperty("missingData").ValueKind));
            }
        }

        foreach (var permissions in new[] { new[] { Permissions.Users.Manage }, [Permissions.Forms.PersonDataManage, Permissions.Users.Read] })
        {
            using var viewer = await FormsTestData.MemberAsync(factory, tenantId, [Permissions.Forms.CatalogsRead, .. permissions]);
            using (var ready = await PostOkAsync(viewer, providers.Id, "offer-previews",
                new { sampleMemberId = south, multiple = false, filters = byZone }))
                Assert.Equal(["Frigorífico Sur", "Lácteos Sur"], Texts(ready));
            using var missing = await PostOkAsync(viewer, providers.Id, "offer-previews",
                new { sampleMemberId = withoutData, multiple = false, filters = byZone });
            Assert.Equal("RecipientDataMissing", missing.RootElement.GetProperty("status").GetString());
        }
    }

    [Fact]
    public async Task The_preview_and_the_maximum_neither_write_nor_wait_for_held_locks_and_keep_to_their_organization()
    {
        var capture = new SqlWriteCapture();
        using var host = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            services.AddDbContext<ApplicationDbContext>(options => options.AddInterceptors(capture))));
        var (owner, tenantId, ownerId) = await FormsTestData.BusinessAsync(factory, host, "Vista previa sin bloqueos");
        using var client = owner;
        var zones = await FormsTestData.CreateManualAsync(factory, tenantId, "Zonas", ("N", "Norte"), ("S", "Sur"));
        var zoneIds = await OptionIdsAsync(tenantId, zones.Id);
        var providers = await ProvidersAsync(tenantId, zones.Id, ("P1", "Frigorífico Norte", zoneIds["N"], "Frío"),
            ("P2", "Lácteos Sur", zoneIds["S"], "Frío"));
        var zone = await ZoneDataAsync(tenantId, ownerId, zones.Id);
        var north = await PersonAsync(tenantId, "Nora Norte", zone.Id, zoneIds["N"], Permissions.Forms.RecordsCreate);
        object[] byZone = [Recipient(providers.Fields[0].Id, zone.Id), Fixed(providers.Fields[1].Id, "Frío")];

        // Otra persona guarda el catálogo y el dato a la vez: mientras sostiene sus bloqueos, la vista previa y el máximo responden.
        var (catalogConnection, catalogLock) = await FormsTestData.HoldLockAsync(factory, FormCatalogRepository.LockKey(tenantId, providers.Id));
        var (dataConnection, dataLock) = await FormsTestData.HoldLockAsync(factory, FormPersonDataRepository.DataLockKey(tenantId, zone.Id));
        try
        {
            capture.Clear();
            using var preview = await PostOkAsync(client, providers.Id, "offer-previews",
                new { sampleMemberId = north, multiple = false, filters = byZone }).WaitAsync(TimeSpan.FromSeconds(30), Ct);
            using var maximum = await PostOkAsync(client, providers.Id, "offer-maximums", new { multiple = false, filters = byZone })
                .WaitAsync(TimeSpan.FromSeconds(30), Ct);
            Assert.Equal(["Frigorífico Norte"], Texts(preview));
            Assert.Equal(1, maximum.RootElement.GetProperty("max").GetInt32());
            Assert.Empty(capture.Writes());
        }
        finally
        {
            await catalogLock.RollbackAsync(Ct);
            await dataLock.RollbackAsync(Ct);
            await catalogConnection.DisposeAsync();
            await dataConnection.DisposeAsync();
        }

        // Otra organización: su persona no sirve de ejemplo y su catálogo no existe acá, igual que uno inventado.
        var (other, otherTenantId, _) = await FormsTestData.BusinessAsync(factory, "Otra organización");
        other.Dispose();
        var stranger = await OrganizationJourney.AddNamedMemberAsync(factory, otherTenantId, "Persona ajena", Ct);
        var foreign = await FormsTestData.CreateManualAsync(factory, otherTenantId, "Ajeno", ("A", "Uno"));
        await AssertProblemAsync(client, providers.Id, "offer-previews", new { sampleMemberId = stranger, multiple = false, filters = byZone },
            HttpStatusCode.BadRequest, FormCatalogErrors.SampleMemberNotFoundCode, "sampleMemberId");
        foreach (var route in new[] { "offer-previews", "offer-maximums" })
        {
            await AssertProblemAsync(client, foreign.Id, route, new { multiple = false }, HttpStatusCode.NotFound, FormCatalogErrors.NotFoundCode, null);
            await AssertProblemAsync(client, Guid.NewGuid(), route, new { multiple = false }, HttpStatusCode.NotFound, FormCatalogErrors.NotFoundCode, null);
            // Un filtro sin forma: el error en su lugar, antes de leer nada.
            await AssertProblemAsync(client, providers.Id, route, new { multiple = false, filters = new[] { new { fieldId = providers.Fields[1].Id, mode = "fixed" } } },
                HttpStatusCode.BadRequest, FormDraftErrors.RecipientFilterInvalidCode, "filters.0");
            // Más filtros que campos puede tener un catálogo: el tope del contrato, antes de leer nada.
            await AssertProblemAsync(client, providers.Id, route, new
            {
                filters = Enumerable.Range(0, FormRecipientFilterLimits.MaxFilters + 1)
                .Select(_ => new { fieldId = Guid.NewGuid(), mode = "fixed", value = "Frío" })
            }, HttpStatusCode.BadRequest, "Validation.Failed", "filters");
        }

        // Una presentación que no arma ninguna opción: el error en «presentation», con el texto del módulo en la cultura del pedido.
        using var presentation = await client.PostAsJsonAsync($"{FormsTestData.Catalogs}/{providers.Id:D}/offer-previews",
            new { sampleMemberId = north, filters = byZone, presentation = new { title = Array.Empty<string>(), description = Array.Empty<string>() } }, Ct);
        var problem = await presentation.Content.ReadAsStringAsync(Ct);
        Assert.True(presentation.StatusCode == HttpStatusCode.BadRequest, problem);
        using var invalid = JsonDocument.Parse(problem);
        Assert.Equal("Validation.Failed", invalid.RootElement.GetProperty("code").GetString());
        Assert.Equal("Revisá qué va en el título y en la descripción.",
            invalid.RootElement.GetProperty("errors").GetProperty("presentation")[0].GetString());
    }

    [Fact]
    public async Task Publishing_counts_in_sql_the_maximum_and_who_lacks_the_data_and_only_warns_while_too_many_fixed_options_block()
    {
        var (owner, tenantId, ownerId) = await FormsTestData.BusinessAsync(factory, "Avisos al publicar");
        using var client = owner;
        await WhatsAppAttentionJourney.EnableAsync(factory, tenantId, Ct);
        var numberId = WhatsAppAttentionJourney.NewNumberId();
        var nowUtc = factory.Services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
        var channel = WhatsAppChannel.Connect(tenantId, null, numberId, "waba-" + numberId,
            PhoneNumber.Create(WhatsAppAttentionJourney.NewPhone()).Value, "Prueba de publicación", false, true,
            WhatsAppChannelSource.Signup, "America/Argentina/Buenos_Aires", nowUtc);
        await WhatsAppPrivacyFixture.TransactionAsync(factory.Services, (services, _) =>
        {
            services.GetRequiredService<ISecurityEventRepository>().Add(
                SecurityEvent.ForTenantFeatures(AuditActorKind.System, Guid.Empty, tenantId, "Test channel", nowUtc));
            services.GetRequiredService<ApplicationDbContext>().Add(channel);
            return Task.CompletedTask;
        }, Ct);
        var zones = await FormsTestData.CreateManualAsync(factory, tenantId, "Zonas", ("N", "Norte"), ("S", "Sur"));
        var zoneIds = await OptionIdsAsync(tenantId, zones.Id);
        // 22 proveedores del norte y 2 del sur, todos «Frío».
        var providers = await FormsTestData.CreateManualAsync(factory, tenantId, "Proveedores", [ZoneField(zones.Id), KindField()],
            [.. Enumerable.Range(1, 24).Select(index => ($"P{index:00}", $"Proveedor {index:00}"))]);
        await RuntimeExecuteAsync(tenantId, """
            UPDATE tenant."FormCatalogItems"
            SET "FieldValuesJson" = jsonb_build_object('zona', CASE WHEN "Code" <= 'P22' THEN @north ELSE @south END, 'rubro', 'Frío')
            WHERE "CatalogId" = @catalog
            """, ("north", zoneIds["N"].ToString("D")), ("south", zoneIds["S"].ToString("D")), ("catalog", providers.Id));
        var zone = await ZoneDataAsync(tenantId, ownerId, zones.Id);
        await PersonAsync(tenantId, "Nora Norte", zone.Id, zoneIds["N"], Permissions.Forms.RecordsCreate);
        await PersonAsync(tenantId, "Sara Sur", zone.Id, zoneIds["S"], Permissions.Forms.RecordsCreate);
        await PersonAsync(tenantId, "Mara Sin Zona", zone.Id, null, Permissions.Forms.RecordsCreate);
        var byZone = Recipient(providers.Fields[0].Id, zone.Id);

        // Para los dos y según quien lo recibe: se publica con sus avisos. En «elegir varias», el norte pasa las 20; con «Congelado»
        // nadie ve ninguna opción (157); sin la zona, Mara y la dueña, que también puede responder; y a un cliente no se le manda.
        var (warnedId, warnedFields) = await CreateFormAsync(client, "Avisos", "Both",
            new
            {
                type = "MultiChoice",
                label = "Proveedores",
                required = true,
                minSelections = 1,
                maxSelections = 3,
                catalogId = providers.Id,
                recipientFilters = new[] { byZone }
            },
            new
            {
                type = "Choice",
                label = "Congelados",
                required = true,
                catalogId = providers.Id,
                recipientFilters = new[] { byZone, Fixed(providers.Fields[1].Id, "Congelado") }
            });
        using (var warned = await CheckPublicationAsync(client, warnedId))
        {
            var root = warned.RootElement;
            Assert.True(root.GetProperty("hasConnectedNumber").GetBoolean());
            Assert.Equal(0, root.GetProperty("issues").GetArrayLength());
            (Guid FieldId, string? Code)[] codes = [.. root.GetProperty("warnings").EnumerateArray()
                .Select(warning => (warning.GetProperty("fieldId").GetGuid(), warning.GetProperty("code").GetString()))];
            Assert.Equal(
            [
                (warnedFields[0], "MaxOptionsPerRecipient"), (warnedFields[0], "PeopleWithoutData"), (warnedFields[0], "NotForCustomers"),
                (warnedFields[1], "NoOptionsForRecipients"), (warnedFields[1], "PeopleWithoutData"), (warnedFields[1], "NotForCustomers"),
            ], codes);
            var maximum = root.GetProperty("warnings")[0];
            Assert.Equal((22, "Norte", FormLimits.MaxMultiChoiceOptions),
                (maximum.GetProperty("max").GetInt32(), maximum.GetProperty("maxLabel").GetString(), maximum.GetProperty("limit").GetInt32()));
            var people = root.GetProperty("warnings")[1];
            Assert.Equal((2, "Zona"), (people.GetProperty("people").GetInt32(), people.GetProperty("dataName").GetString()));
        }

        // Solo un filtro fijo que deja 24 en «elegir varias»: frena, con las que deja y el tope (lección 2).
        var (blockedId, _) = await CreateFormAsync(client, "Frena", "Employees",
            new
            {
                type = "MultiChoice",
                label = "Proveedores",
                required = true,
                minSelections = 1,
                maxSelections = 3,
                catalogId = providers.Id,
                recipientFilters = new[] { Fixed(providers.Fields[1].Id, "Frío") }
            });
        using var blocked = await CheckPublicationAsync(client, blockedId);
        Assert.False(blocked.RootElement.GetProperty("canPublish").GetBoolean());
        var issue = Assert.Single(blocked.RootElement.GetProperty("issues").EnumerateArray());
        Assert.Equal((FormDraftErrors.CatalogTooLargeCode, FormLimits.MaxMultiChoiceOptions, 24, "questions.0.catalogId"),
            (issue.GetProperty("code").GetString(), issue.GetProperty("limit").GetInt32(), issue.GetProperty("length").GetInt32(),
                issue.GetProperty("path").GetString()));
        Assert.Equal(0, blocked.RootElement.GetProperty("warnings").GetArrayLength());
    }

    private static async Task<(Guid FormId, Guid[] FieldIds)> CreateFormAsync(HttpClient client, string name, string audience,
        params object[] questions)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, FormsTestData.Forms)
        {
            Content = JsonContent.Create(new { name, audience, submitLabel = "Enviar", questions }),
        };
        request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString("D"));
        using var response = await client.SendAsync(request, Ct);
        var text = await response.Content.ReadAsStringAsync(Ct);
        Assert.True(response.StatusCode == HttpStatusCode.Created, text);
        using var created = JsonDocument.Parse(text);
        return (created.RootElement.GetProperty("id").GetGuid(),
            [.. created.RootElement.GetProperty("questions").EnumerateArray().Select(question => question.GetProperty("fieldId").GetGuid())]);
    }

    private static async Task<JsonDocument> CheckPublicationAsync(HttpClient client, Guid formId)
    {
        using var response = await client.PostAsync($"{FormsTestData.Forms}/{formId:D}/publication-checks", content: null, Ct);
        var text = await response.Content.ReadAsStringAsync(Ct);
        Assert.True(response.StatusCode == HttpStatusCode.OK, text);
        return JsonDocument.Parse(text);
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
        if (optionId is { } option) await SetZoneAsync(tenantId, memberId, zoneDataId, option);
        return account.UserId;
    }

    /// <summary>
    /// Una persona con nombre de la organización (las que se eligen de ejemplo), con esos permisos por un rol y, si lleva una, la opción
    /// guardada en su dato «Zona». Devuelve su membresía.
    /// </summary>
    private async Task<Guid> PersonAsync(Guid tenantId, string name, Guid zoneDataId, Guid? optionId, params string[] permissions)
    {
        var memberId = await OrganizationJourney.AddNamedMemberAsync(factory, tenantId, name, Ct);
        await FormsTestData.GrantAsync(factory, tenantId, memberId, permissions);
        if (optionId is { } option) await SetZoneAsync(tenantId, memberId, zoneDataId, option);
        return memberId;
    }

    private Task SetZoneAsync(Guid tenantId, Guid memberId, Guid zoneDataId, Guid optionId) =>
        RuntimeExecuteAsync(tenantId, """
            INSERT INTO tenant."FormPersonDataValues" ("Id", "TenantId", "CreatedAtUtc", "MemberId", "Values")
            VALUES (gen_random_uuid(), @tenant, now(), @member, @values::jsonb)
            """, ("tenant", tenantId), ("member", memberId),
            ("values", JsonSerializer.Serialize(new Dictionary<string, string> { [zoneDataId.ToString("D")] = optionId.ToString("D") })));

    private static object Recipient(Guid fieldId, Guid personDataId) => new { fieldId, mode = "recipient", personDataId };

    private static object Fixed(Guid fieldId, string value) => new { fieldId, mode = "fixed", value };

    private static async Task<JsonDocument> PostOkAsync(HttpClient client, Guid catalogId, string route, object body)
    {
        using var response = await client.PostAsJsonAsync($"{FormsTestData.Catalogs}/{catalogId:D}/{route}", body, Ct);
        var text = await response.Content.ReadAsStringAsync(Ct);
        Assert.True(response.StatusCode == HttpStatusCode.OK, $"{route}: {(int)response.StatusCode} {text}");
        return JsonDocument.Parse(text);
    }

    private static async Task AssertProblemAsync(HttpClient client, Guid catalogId, string route, object body, HttpStatusCode status,
        string code, string? field)
    {
        using var response = await client.PostAsJsonAsync($"{FormsTestData.Catalogs}/{catalogId:D}/{route}", body, Ct);
        var text = await response.Content.ReadAsStringAsync(Ct);
        Assert.True(response.StatusCode == status, $"{route}: {(int)response.StatusCode} {text}");
        using var problem = JsonDocument.Parse(text);
        Assert.Equal(code, problem.RootElement.GetProperty("code").GetString());
        if (field is not null) Assert.True(problem.RootElement.GetProperty("errors").TryGetProperty(field, out _), text);
    }

    private static string[] Texts(JsonDocument preview) =>
        [.. preview.RootElement.GetProperty("options").EnumerateArray().Select(option => option.GetProperty("text").GetString()!)];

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

    /// <summary>Lo que escribe en las tablas de Formularios o toma un bloqueo: la vista previa y el máximo no hacen ninguna de las dos.</summary>
    private sealed class SqlWriteCapture : DbCommandInterceptor
    {
        private readonly List<string> _writes = [];

        public void Clear()
        {
            lock (_writes) _writes.Clear();
        }

        public IReadOnlyList<string> Writes()
        {
            lock (_writes) return [.. _writes];
        }

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand command, CommandEventData eventData,
            InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
        {
            Capture(command);
            return base.ReaderExecutingAsync(command, eventData, result, cancellationToken);
        }

        public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(DbCommand command, CommandEventData eventData,
            InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            Capture(command);
            return base.NonQueryExecutingAsync(command, eventData, result, cancellationToken);
        }

        public override ValueTask<InterceptionResult<object>> ScalarExecutingAsync(DbCommand command, CommandEventData eventData,
            InterceptionResult<object> result, CancellationToken cancellationToken = default)
        {
            Capture(command);
            return base.ScalarExecutingAsync(command, eventData, result, cancellationToken);
        }

        private void Capture(DbCommand command)
        {
            var sql = command.CommandText;
            var writesForms = sql.Contains("\"Form", StringComparison.Ordinal)
                && (sql.Contains("INSERT ", StringComparison.OrdinalIgnoreCase) || sql.Contains("UPDATE ", StringComparison.OrdinalIgnoreCase)
                    || sql.Contains("DELETE ", StringComparison.OrdinalIgnoreCase));
            if (!writesForms && !sql.Contains("pg_advisory", StringComparison.OrdinalIgnoreCase)) return;
            lock (_writes) _writes.Add(sql);
        }
    }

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
