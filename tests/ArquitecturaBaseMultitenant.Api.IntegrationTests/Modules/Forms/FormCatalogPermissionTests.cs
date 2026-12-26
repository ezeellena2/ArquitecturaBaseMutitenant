using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.WhatsApp;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Catalogs;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Forms;

/// <summary>
/// Los permisos de cada ruta de los catálogos, como los fija la tabla de rutas de la spec (§5 de la E12): sin sesión, 401; con
/// Formularios apagado, 404; un miembro sin permisos recibe 403 en todas, y uno con solo <c>formcatalogs.read</c>, en las que piden
/// <c>formcatalogs.manage</c>. La tabla tiene que nombrar cada ruta del controller, así una ruta nueva entra con su permiso. Lo que
/// suman los campos (E13) a esas rutas: el filtro <c>ids</c> de las opciones, paginado, hasta 100 y sin vacíos, y un código propio
/// para cada 409 del guardado (lección 2).
/// </summary>
[Collection(ApiTestGroup.Name)]
public sealed class FormCatalogPermissionTests(ApiFactory factory)
{
    private const string Read = Permissions.Forms.CatalogsRead;
    private const string Manage = Permissions.Forms.CatalogsManage;
    private const string FormsRead = Permissions.Forms.Read;

    private static readonly (string Method, string Route, string Permission)[] Routes =
    [
        ("GET", "", Read),
        ("GET", "/filter-counts", Read),
        ("POST", "", Manage),
        ("GET", "/{id:guid}", Read),
        ("PUT", "/{id:guid}", Manage),
        ("GET", "/{id:guid}/items", Read),
        ("GET", "/{id:guid}/used-by", FormsRead),
        ("GET", "/{id:guid}/deletion", Manage),
        ("DELETE", "/{id:guid}/deletion", Manage),
        ("GET", "/{id:guid}/folders", Manage),
        ("PUT", "/{id:guid}/folders", Manage),
        ("POST", "/{id:guid}/imports/previews", Manage),
        ("POST", "/{id:guid}/imports", Manage),
        ("GET", "/{id:guid}/export", Read),
        ("GET", "/template", Read),
        ("GET", "/sources/members", Manage),
        ("GET", "/sources/members/roles", Manage),
        ("GET", "/sources/members/companies", Manage),
        ("GET", "/sources/contacts/tags", Manage),
        ("GET", "/sample-members", Read),
        ("GET", "/sample-contacts", Read),
        ("POST", "/previews", Read),
        ("POST", "/{id:guid}/offer-previews", Read),
        ("POST", "/{id:guid}/offer-maximums", Read),
        // Las del asistente (E25, BusinessFormAuthoringController): proponer pide los dos permisos, y aprobar y descartar, manage.
        ("POST", "/assistant-proposals", Manage),
        ("POST", "/{id:guid}/approval", Manage),
        ("DELETE", "/{id:guid}", Manage),
    ];

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Each_route_answers_403_without_its_permission()
    {
        var actual = factory.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>()
            .Select(endpoint => (Path: "/" + (endpoint.RoutePattern.RawText ?? string.Empty).Trim('/'), Endpoint: endpoint))
            .Where(route => route.Path.StartsWith(FormsTestData.Catalogs, StringComparison.Ordinal))
            .SelectMany(route => route.Endpoint.Metadata.GetMetadata<IHttpMethodMetadata>()!.HttpMethods
                .Select(method => $"{method} {route.Path}"))
            .Order(StringComparer.Ordinal);
        Assert.Equal(Routes.Select(route => $"{route.Method} {FormsTestData.Catalogs}{route.Route}").Order(StringComparer.Ordinal), actual);

        var (_, tenantId, _) = await FormsTestData.BusinessAsync(factory, "Permisos de catálogos");
        var catalog = await FormsTestData.CreateManualAsync(factory, tenantId, "Permisos", ("A", "Uno"));
        using var without = await FormsTestData.MemberAsync(factory, tenantId, permission: null);
        using var reader = await FormsTestData.MemberAsync(factory, tenantId, Read);
        using var formsReader = await FormsTestData.MemberAsync(factory, tenantId, FormsRead);
        using var anonymous = FormsTestData.Client(factory);
        // El dueño de una organización sin Formularios: tiene todos los permisos, y el módulo apagado lo esconde antes.
        using var off = FormsTestData.Client(factory);
        var offOwner = await AccountJourney.RegisterAsync(factory, off, Ct);
        await AccountJourney.AuthorizeAsync(off, "business", Ct,
            await OrganizationJourney.StageAsync(factory, offOwner, "Sin Formularios " + Guid.NewGuid().ToString("N")[..8], Ct));

        foreach (var (method, route, permission) in Routes)
        {
            var path = FormsTestData.Catalogs + route.Replace("{id:guid}", catalog.Id.ToString("D"), StringComparison.Ordinal);
            if (method == "DELETE") path += $"?version={catalog.Version}";
            using (var unauthenticated = await SendAsync(anonymous, method, path))
                Assert.True(unauthenticated.StatusCode == HttpStatusCode.Unauthorized, $"{method} {path} sin sesión: {(int)unauthenticated.StatusCode}");
            using (var hidden = await SendAsync(off, method, path))
                Assert.True(hidden.StatusCode == HttpStatusCode.NotFound, $"{method} {path} con Formularios apagado: {(int)hidden.StatusCode}");
            using (var denied = await SendAsync(without, method, path))
                Assert.True(denied.StatusCode == HttpStatusCode.Forbidden, $"{method} {path} sin permisos: {(int)denied.StatusCode}");
            using var read = await SendAsync(reader, method, path);
            if (permission != Read)
                Assert.True(read.StatusCode == HttpStatusCode.Forbidden, $"{method} {path} solo con {Read}: {(int)read.StatusCode}");
            else
                Assert.True(read.StatusCode != HttpStatusCode.Forbidden, $"{method} {path} con {Read}: 403");
            using var forms = await SendAsync(formsReader, method, path);
            if (permission != FormsRead)
                Assert.True(forms.StatusCode == HttpStatusCode.Forbidden, $"{method} {path} solo con {FormsRead}: {(int)forms.StatusCode}");
            else
                Assert.True(forms.StatusCode != HttpStatusCode.Forbidden, $"{method} {path} con {FormsRead}: 403");
        }
    }

    /// <summary>
    /// <c>ids</c> (E13) trae solo las opciones que nombra, de este catálogo, en su orden y paginadas; más de 100, una vacía o la
    /// identidad nula dan 400 en <c>ids</c>.
    /// </summary>
    [Fact]
    public async Task Items_named_by_ids_come_paged_and_more_than_100_or_an_empty_one_is_400()
    {
        var (client, tenantId, _) = await FormsTestData.BusinessAsync(factory, "Opciones por identidad");
        using var owner = client;
        var catalog = await FormsTestData.CreateManualAsync(factory, tenantId, "Muchas",
            [.. Enumerable.Range(1, 13).Select(index => ($"C{index}", $"Opción {index}"))]);
        var other = await FormsTestData.CreateManualAsync(factory, tenantId, "Otra", ("X", "De otro catálogo"));
        var path = $"{FormsTestData.Catalogs}/{catalog.Id:D}/items";
        var saved = await ItemsAsync(owner, path + "?pageSize=20");
        var elsewhere = (await ItemsAsync(owner, $"{FormsTestData.Catalogs}/{other.Id:D}/items")).Items.Single().Id;
        // Las doce últimas, en desorden, y una opción de otro catálogo, que no viene.
        var named = string.Concat(saved.Items.Skip(1).Reverse().Select(item => item.Id).Append(elsewhere).Select(id => $"&ids={id:D}"));

        var first = await ItemsAsync(owner, $"{path}?pageSize=10{named}");
        var second = await ItemsAsync(owner, $"{path}?pageSize=10&page=2{named}");
        Assert.Equal((12, 2), (first.TotalCount, first.TotalPages));
        Assert.Equal(saved.Items.Skip(1).Select(item => item.Code), first.Items.Concat(second.Items).Select(item => item.Code));

        var tooMany = string.Concat(Enumerable.Range(0, FormCatalogLimits.MaxItemIds + 1).Select(_ => $"&ids={Guid.NewGuid():D}"));
        // Más de 100 o la identidad nula los rechaza el validador, en ids; uno vacío no es una identidad y lo rechaza el binding,
        // como cualquier parámetro que no se puede leer.
        foreach (var (name, query, code) in new[]
                 {
                     ("101 ids", tooMany, "Validation.Failed"), ("id nulo", $"&ids={Guid.Empty:D}", "Validation.Failed"), ("ids vacío", "&ids=", "Request.Invalid"),
                 })
        {
            using var invalid = await owner.GetAsync($"{path}?pageSize=10{query}", Ct);
            var body = await invalid.Content.ReadAsStringAsync(Ct);
            Assert.True(invalid.StatusCode == HttpStatusCode.BadRequest, $"{name}: {(int)invalid.StatusCode} {body}");
            using var problem = JsonDocument.Parse(body);
            Assert.True(problem.RootElement.GetProperty("code").GetString() == code, $"{name}: {body}");
            if (code == "Validation.Failed")
                Assert.True(problem.RootElement.GetProperty("errors").EnumerateObject()
                    .Any(error => error.Name.StartsWith("ids", StringComparison.OrdinalIgnoreCase)), $"{name}: {body}");
        }
    }

    /// <summary>
    /// Un código por cada 409 del guardado (lección 2): la versión vieja es <c>General.ConcurrencyConflict</c>, el único que pone el
    /// editor en conflicto, y dar de baja un catálogo que es la fuente de un campo activo es <c>Forms.Catalog.SourceInUse</c>, un
    /// error que se corrige: no cambia nada y la misma versión se sigue guardando.
    /// </summary>
    [Fact]
    public async Task Each_409_of_a_save_has_its_own_code_and_a_source_in_use_keeps_the_version()
    {
        var (client, tenantId, _) = await FormsTestData.BusinessAsync(factory, "Un código por cada 409");
        using var owner = client;
        var zones = await FormsTestData.CreateManualAsync(factory, tenantId, "Zonas", ("N", "Norte"));
        using (var create = new HttpRequestMessage(HttpMethod.Post, FormsTestData.Catalogs)
        {
            Content = JsonContent.Create(new
            {
                name = "Clientes",
                source = "Manual",
                fields = new[] { new { localId = "zona", name = "Zona", type = "Catalog", sourceCatalogId = zones.Id, required = false, unique = false } },
            }),
        })
        {
            create.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString("D"));
            using var created = await owner.SendAsync(create, Ct);
            Assert.True(created.StatusCode == HttpStatusCode.Created, await created.Content.ReadAsStringAsync(Ct));
        }
        var path = $"{FormsTestData.Catalogs}/{zones.Id:D}";
        object Save(uint version, bool isActive = true) => new { name = "Zonas", isActive, version };
        uint current;
        using (var renamed = await owner.PutAsJsonAsync(path, new { name = "Zonas", description = "Las del reparto", isActive = true, version = zones.Version }, Ct))
        {
            Assert.True(renamed.StatusCode == HttpStatusCode.OK, await renamed.Content.ReadAsStringAsync(Ct));
            using var body = JsonDocument.Parse(await renamed.Content.ReadAsStringAsync(Ct));
            current = body.RootElement.GetProperty("version").GetUInt32();
        }

        using (var stale = await owner.PutAsJsonAsync(path, Save(zones.Version), Ct))
            Assert.Equal((HttpStatusCode.Conflict, "General.ConcurrencyConflict"), await CodeAsync(stale));
        using (var inUse = await owner.PutAsJsonAsync(path, Save(current, isActive: false), Ct))
            Assert.Equal((HttpStatusCode.Conflict, FormCatalogErrors.SourceInUseCode), await CodeAsync(inUse));
        using (var detail = await owner.GetFromJsonAsync<JsonDocument>(path, Ct))
            Assert.Equal((true, current), (detail!.RootElement.GetProperty("isActive").GetBoolean(), detail.RootElement.GetProperty("version").GetUInt32()));
        using var corrected = await owner.PutAsJsonAsync(path, Save(current), Ct);
        Assert.True(corrected.StatusCode == HttpStatusCode.OK, await corrected.Content.ReadAsStringAsync(Ct));
    }

    /// <summary>
    /// KAN-158 al guardar: sin <c>whatsapp.customers</c>, crear con un cliente de ejemplo, o guardar con otro, da 400 exista o no,
    /// así no se fija uno que no se ve ni se sabe si existe; y guardar con el id que trae el detalle, como hace la pantalla, o sin
    /// ninguno, conserva el que eligió un compañero con el permiso.
    /// </summary>
    [Fact]
    public async Task Without_whatsapp_customers_a_sample_customer_cannot_be_chosen_and_the_saved_one_survives_a_save()
    {
        var (client, tenantId, _) = await FormsTestData.BusinessAsync(factory, "Permisos cliente de ejemplo al guardar");
        using var owner = client;
        await WhatsAppAttentionJourney.EnableAsync(factory, tenantId, Ct);
        Guid vipId, otherId;
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var services = scope.ServiceProvider;
            using var tenant = services.GetRequiredService<ITenantScope>().Enter(tenantId);
            var nowUtc = services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
            var vip = WhatsAppCustomer.Create(PhoneNumber.Create(WhatsAppAttentionJourney.NewPhone()).Value, nowUtc);
            vip.Rename("Juan Pérez");
            vip.ReplaceTags(["VIP"]);
            var other = WhatsAppCustomer.Create(PhoneNumber.Create(WhatsAppAttentionJourney.NewPhone()).Value, nowUtc);
            other.Rename("Otra Clienta");
            (vipId, otherId) = (vip.Id, other.Id);
            await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
            {
                var customers = services.GetRequiredService<IWhatsAppCustomerRepository>();
                customers.Add(vip);
                customers.Add(other);
                return Task.FromResult(Result.Success());
            }, CommitPolicy.OnSuccess, Ct);
        }

        using var manager = await FormsTestData.MemberAsync(factory, tenantId, Manage);
        using var withCustomers = await FormsTestData.MemberAsync(factory, tenantId, Read, Permissions.WhatsApp.Customers);
        object Filters(bool excludeRecipient) => new
        {
            sourceVersion = ContactsCatalogSource.Version,
            conditions = new[] { new { column = ContactsCatalogSource.Tags, @operator = FormCatalogOperators.HasAny, values = new[] { "VIP" } } },
            excludeRecipient,
        };

        Guid catalogId;
        uint version;
        using (var created = await AccountJourney.PostAsync(owner, FormsTestData.Catalogs,
            new { name = "Clientes VIP", source = "Contacts", filters = Filters(false), sampleContactId = vipId }, Ct))
        {
            Assert.True(created.StatusCode == HttpStatusCode.Created, await created.Content.ReadAsStringAsync(Ct));
            using var body = JsonDocument.Parse(await created.Content.ReadAsStringAsync(Ct));
            var catalog = body.RootElement.GetProperty("catalog");
            (catalogId, version) = (catalog.GetProperty("id").GetGuid(), catalog.GetProperty("version").GetUInt32());
        }

        var path = $"{FormsTestData.Catalogs}/{catalogId:D}";
        Assert.Equal((vipId, string.Empty, (string?)null), await SampleAsync(manager, catalogId));

        // Elegir un cliente sin el permiso da el mismo 400 exista o no, así no dice si existe ni se fija uno que no se ve.
        foreach (var chosen in new[] { vipId, otherId, Guid.NewGuid() })
        {
            using var create = await AccountJourney.PostAsync(manager, FormsTestData.Catalogs,
                new { name = "Sondeo", source = "Contacts", filters = Filters(false), sampleContactId = chosen }, Ct);
            Assert.Equal((HttpStatusCode.BadRequest, FormCatalogErrors.SampleContactNotFoundCode), await CodeAsync(create));
        }
        foreach (var chosen in new[] { otherId, Guid.NewGuid() })
        {
            using var save = await manager.PutAsJsonAsync(path,
                new { name = "Clientes VIP", isActive = true, version, filters = Filters(false), sampleContactId = chosen }, Ct);
            Assert.Equal((HttpStatusCode.BadRequest, FormCatalogErrors.SampleContactNotFoundCode), await CodeAsync(save));
        }

        // La pantalla reenvía el id que le dio el detalle: no es elegir otro.
        using (var resent = await manager.PutAsJsonAsync(path,
            new { name = "Clientes VIP editado", isActive = true, version, filters = Filters(true), sampleContactId = vipId }, Ct))
        {
            Assert.True(resent.StatusCode == HttpStatusCode.OK, await resent.Content.ReadAsStringAsync(Ct));
            using var body = JsonDocument.Parse(await resent.Content.ReadAsStringAsync(Ct));
            version = body.RootElement.GetProperty("version").GetUInt32();
        }
        using (var withoutSample = await manager.PutAsJsonAsync(path,
            new { name = "Clientes VIP editado", isActive = true, version, filters = Filters(true), sampleContactId = (Guid?)null }, Ct))
            Assert.True(withoutSample.StatusCode == HttpStatusCode.OK, await withoutSample.Content.ReadAsStringAsync(Ct));

        using (var created = await AccountJourney.PostAsync(manager, FormsTestData.Catalogs,
            new { name = "Clientes sin ejemplo", source = "Contacts", filters = Filters(false), sampleContactId = (Guid?)null }, Ct))
            Assert.True(created.StatusCode == HttpStatusCode.Created, await created.Content.ReadAsStringAsync(Ct));

        using var after = await withCustomers.GetFromJsonAsync<JsonDocument>(path, Ct);
        Assert.Equal(("Clientes VIP editado", true), (after!.RootElement.GetProperty("name").GetString(),
            after.RootElement.GetProperty("filters").GetProperty("excludeRecipient").GetBoolean()));
        Assert.Equal((vipId, "Juan Pérez", (string?)null), await SampleAsync(withCustomers, catalogId));
    }

    /// <summary>
    /// KAN-158: en un catálogo de contactos, <c>sample-contacts</c> y <c>previews</c> piden además <c>whatsapp.customers</c>; sin
    /// ese permiso responden 200 con la lista vacía y <c>restrictedReason</c>, sin 403. El detalle de un catálogo de contactos trae
    /// su cliente de ejemplo con la misma regla: sin ese permiso, con su id y sin su nombre.
    /// </summary>
    [Fact]
    public async Task Sample_contacts_and_contacts_preview_require_whatsapp_customers_or_return_empty_with_reason()
    {
        var (client, tenantId, _) = await FormsTestData.BusinessAsync(factory, "Permisos contactos");
        using var owner = client;
        using var onlyRead = await FormsTestData.MemberAsync(factory, tenantId, Read);

        // El permiso se mira aunque WhatsApp esté apagado: si se prendiera entre el chequeo y la lectura, no saldría ningún cliente.
        using (var noChannel = await onlyRead.GetAsync(FormsTestData.Catalogs + "/sample-contacts", Ct))
        {
            Assert.Equal(HttpStatusCode.OK, noChannel.StatusCode);
            using var body = JsonDocument.Parse(await noChannel.Content.ReadAsStringAsync(Ct));
            Assert.Equal(0, body.RootElement.GetProperty("items").GetArrayLength());
            Assert.Equal(FormCatalogSourceRestrictions.CustomersPermissionRequired, body.RootElement.GetProperty("restrictedReason").GetString());
        }

        await WhatsAppAttentionJourney.EnableAsync(factory, tenantId, Ct);
        Guid customerId;
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var services = scope.ServiceProvider;
            using var tenant = services.GetRequiredService<ITenantScope>().Enter(tenantId);
            var nowUtc = services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
            var customer = WhatsAppCustomer.Create(PhoneNumber.Create(WhatsAppAttentionJourney.NewPhone()).Value, nowUtc);
            customer.Rename("Cliente VIP");
            customer.ReplaceTags(["VIP"]);
            customerId = customer.Id;
            await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
            {
                services.GetRequiredService<IWhatsAppCustomerRepository>().Add(customer);
                return Task.FromResult(Result.Success());
            }, CommitPolicy.OnSuccess, Ct);
        }

        using var withCustomers = await FormsTestData.MemberAsync(factory, tenantId, Read, Permissions.WhatsApp.Customers);
        var contactFilters = new
        {
            sourceVersion = ContactsCatalogSource.Version,
            conditions = new[] { new { column = ContactsCatalogSource.Tags, @operator = FormCatalogOperators.HasAny, values = new[] { "VIP" } } },
            excludeRecipient = false,
        };
        object previewRequest = new { source = "Contacts", filters = contactFilters };

        // El detalle de un catálogo con ese cliente de ejemplo: sin whatsapp.customers, el id sin el nombre (KAN-158).
        var vip = await CreateAsync(owner, new { name = "Clientes VIP", source = "Contacts", filters = contactFilters, sampleContactId = customerId });
        Assert.Equal((customerId, "Cliente VIP", (string?)null), await SampleAsync(owner, vip));
        Assert.Equal((customerId, "Cliente VIP", (string?)null), await SampleAsync(withCustomers, vip));
        Assert.Equal((customerId, string.Empty, (string?)null), await SampleAsync(onlyRead, vip));

        using (var restrictedSamples = await onlyRead.GetAsync($"{FormsTestData.Catalogs}/sample-contacts?ids={customerId:D}", Ct))
        {
            Assert.Equal(HttpStatusCode.OK, restrictedSamples.StatusCode);
            using var body = JsonDocument.Parse(await restrictedSamples.Content.ReadAsStringAsync(Ct));
            Assert.Equal(0, body.RootElement.GetProperty("items").GetArrayLength());
            Assert.Equal(0, body.RootElement.GetProperty("totalCount").GetInt32());
            Assert.Equal(FormCatalogSourceRestrictions.CustomersPermissionRequired, body.RootElement.GetProperty("restrictedReason").GetString());
        }
        using (var restrictedPreview = await onlyRead.PostAsJsonAsync(FormsTestData.Catalogs + "/previews", previewRequest, Ct))
        {
            Assert.Equal(HttpStatusCode.OK, restrictedPreview.StatusCode);
            using var body = JsonDocument.Parse(await restrictedPreview.Content.ReadAsStringAsync(Ct));
            Assert.Equal(0, body.RootElement.GetProperty("options").GetArrayLength());
            Assert.Equal(0, body.RootElement.GetProperty("total").GetInt32());
            Assert.Equal(FormCatalogSourceRestrictions.CustomersPermissionRequired, body.RootElement.GetProperty("restrictedReason").GetString());
        }

        using (var allowedSamples = await withCustomers.GetAsync(FormsTestData.Catalogs + "/sample-contacts", Ct))
        {
            Assert.Equal(HttpStatusCode.OK, allowedSamples.StatusCode);
            using var body = JsonDocument.Parse(await allowedSamples.Content.ReadAsStringAsync(Ct));
            Assert.Equal("Cliente VIP", Assert.Single(body.RootElement.GetProperty("items").EnumerateArray()).GetProperty("name").GetString());
            Assert.Equal(JsonValueKind.Null, body.RootElement.GetProperty("restrictedReason").ValueKind);
        }
        using (var unrelated = await withCustomers.GetAsync($"{FormsTestData.Catalogs}/sample-contacts?ids={Guid.NewGuid():D}", Ct))
        {
            Assert.Equal(HttpStatusCode.OK, unrelated.StatusCode);
            using var body = JsonDocument.Parse(await unrelated.Content.ReadAsStringAsync(Ct));
            Assert.Empty(body.RootElement.GetProperty("items").EnumerateArray());
            Assert.Equal(0, body.RootElement.GetProperty("totalCount").GetInt32());
        }
        using (var allowedPreview = await withCustomers.PostAsJsonAsync(FormsTestData.Catalogs + "/previews", previewRequest, Ct))
        {
            Assert.Equal(HttpStatusCode.OK, allowedPreview.StatusCode);
            using var body = JsonDocument.Parse(await allowedPreview.Content.ReadAsStringAsync(Ct));
            Assert.Equal("Cliente VIP", Assert.Single(body.RootElement.GetProperty("options").EnumerateArray()).GetProperty("text").GetString());
            Assert.Equal(JsonValueKind.Null, body.RootElement.GetProperty("restrictedReason").ValueKind);
        }
    }

    /// <summary>
    /// KAN-159: en un catálogo de miembros, sin <c>users.read</c>, <c>sample-members</c> devuelve solo los nombres (sin roles ni
    /// empresas), y <c>previews</c> sin <c>users.read</c> ni <c>formcatalogs.manage</c> devuelve lista vacía con <c>restrictedReason</c>.
    /// El detalle de un catálogo de miembros trae su persona de ejemplo con la regla de <c>sample-members</c>: sin <c>users.read</c>,
    /// sin sus empresas.
    /// </summary>
    [Fact]
    public async Task Sample_members_strips_companies_and_roles_without_users_read_and_preview_requires_users_read_or_catalogs_manage()
    {
        var (client, tenantId, _) = await FormsTestData.BusinessAsync(factory, "Permisos miembros");
        using var owner = client;
        var companyId = await OrganizationJourney.CreateCompanyAsync(owner, "Delta S.A.", Ct);
        var anaId = await OrganizationJourney.AddNamedMemberAsync(factory, tenantId, "Ana Gómez", Ct);
        await OrganizationJourney.AddNamedMemberAsync(factory, tenantId, "Beto", Ct);
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var services = scope.ServiceProvider;
            using var tenant = services.GetRequiredService<ITenantScope>().Enter(tenantId);
            await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
            {
                var db = services.GetRequiredService<ApplicationDbContext>();
                var role = Role.Create("Vendedor", null, RoleScope.Organization, null, [Permissions.Companies.Read]).Value;
                db.Add(role);
                db.Add(RoleAssignment.Assign(anaId, role.Id, role.Scope, null, null).Value);
                db.Add(Domain.Tenancy.CompanyMembership.Create(companyId, anaId).Value);
                return Task.FromResult(Result.Success());
            }, CommitPolicy.OnSuccess, Ct);
        }

        using var onlyRead = await FormsTestData.MemberAsync(factory, tenantId, Read);
        using var withUsersRead = await FormsTestData.MemberAsync(factory, tenantId, Read, Permissions.Users.Read);
        using var withManage = await FormsTestData.MemberAsync(factory, tenantId, Manage);
        var memberFilters = new
        {
            sourceVersion = MembersCatalogSource.Version,
            conditions = Array.Empty<object>(),
            excludeRecipient = false,
        };
        object previewRequest = new { source = "Members", filters = memberFilters };

        // Con solo formcatalogs.read: sample-members trae los nombres, pero companies y roles vacíos; previews llega vacío con motivo.
        using (var stripped = await onlyRead.GetAsync($"{FormsTestData.Catalogs}/sample-members?ids={anaId:D}&ids={Guid.NewGuid():D}", Ct))
        {
            Assert.Equal(HttpStatusCode.OK, stripped.StatusCode);
            using var body = JsonDocument.Parse(await stripped.Content.ReadAsStringAsync(Ct));
            var ana = Assert.Single(body.RootElement.GetProperty("items").EnumerateArray());
            Assert.Equal(anaId, ana.GetProperty("memberId").GetGuid());
            Assert.Equal("Ana Gómez", ana.GetProperty("name").GetString());
            Assert.Equal(0, ana.GetProperty("companies").GetArrayLength());
            Assert.Equal(0, ana.GetProperty("roles").GetArrayLength());
        }
        using (var restrictedPreview = await onlyRead.PostAsJsonAsync(FormsTestData.Catalogs + "/previews", previewRequest, Ct))
        {
            Assert.Equal(HttpStatusCode.OK, restrictedPreview.StatusCode);
            using var body = JsonDocument.Parse(await restrictedPreview.Content.ReadAsStringAsync(Ct));
            Assert.Equal(0, body.RootElement.GetProperty("options").GetArrayLength());
            Assert.Equal(0, body.RootElement.GetProperty("total").GetInt32());
            Assert.Equal(FormCatalogSourceRestrictions.MembersPreviewPermissionRequired, body.RootElement.GetProperty("restrictedReason").GetString());
        }

        // Con users.read: sample-members trae empresas y roles, y previews devuelve los miembros.
        using (var fullSamples = await withUsersRead.GetAsync(FormsTestData.Catalogs + "/sample-members?pageSize=100", Ct))
        {
            Assert.Equal(HttpStatusCode.OK, fullSamples.StatusCode);
            using var body = JsonDocument.Parse(await fullSamples.Content.ReadAsStringAsync(Ct));
            var ana = Assert.Single(body.RootElement.GetProperty("items").EnumerateArray(),
                row => row.GetProperty("memberId").GetGuid() == anaId);
            Assert.Equal(["Delta S.A."], ana.GetProperty("companies").EnumerateArray().Select(item => item.GetString()));
            Assert.Equal(["Vendedor"], ana.GetProperty("roles").EnumerateArray().Select(item => item.GetString()));
        }
        foreach (var allowed in new[] { withUsersRead, withManage })
        {
            using var preview = await allowed.PostAsJsonAsync(FormsTestData.Catalogs + "/previews", previewRequest, Ct);
            Assert.Equal(HttpStatusCode.OK, preview.StatusCode);
            using var body = JsonDocument.Parse(await preview.Content.ReadAsStringAsync(Ct));
            Assert.Contains(body.RootElement.GetProperty("options").EnumerateArray(), option => option.GetProperty("text").GetString() == "Ana Gómez");
            Assert.Equal(JsonValueKind.Null, body.RootElement.GetProperty("restrictedReason").ValueKind);
        }

        // El detalle de un catálogo con Ana de ejemplo: sus empresas solo con users.read, como en sample-members (KAN-159).
        var team = await CreateAsync(owner, new { name = "Equipo", source = "Members", filters = memberFilters, sampleMemberId = anaId });
        (HttpClient Reader, string? Detail)[] readers = [(owner, "Delta S.A."), (withUsersRead, "Delta S.A."), (onlyRead, null), (withManage, null)];
        foreach (var (reader, detail) in readers)
            Assert.Equal((anaId, "Ana Gómez", detail), await SampleAsync(reader, team));
    }

    private static async Task<Guid> CreateAsync(HttpClient owner, object body)
    {
        using var create = new HttpRequestMessage(HttpMethod.Post, FormsTestData.Catalogs) { Content = JsonContent.Create(body) };
        create.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString("D"));
        using var created = await owner.SendAsync(create, Ct);
        var text = await created.Content.ReadAsStringAsync(Ct);
        Assert.True(created.StatusCode == HttpStatusCode.Created, text);
        using var json = JsonDocument.Parse(text);
        return json.RootElement.GetProperty("catalog").GetProperty("id").GetGuid();
    }

    /// <summary>La muestra del detalle de un catálogo como la recibe cada persona.</summary>
    private static async Task<(Guid Id, string? Name, string? Detail)> SampleAsync(HttpClient client, Guid catalogId)
    {
        using var response = await client.GetAsync($"{FormsTestData.Catalogs}/{catalogId:D}", Ct);
        var text = await response.Content.ReadAsStringAsync(Ct);
        Assert.True(response.StatusCode == HttpStatusCode.OK, text);
        using var json = JsonDocument.Parse(text);
        var sample = json.RootElement.GetProperty("sample");
        return (sample.GetProperty("id").GetGuid(), sample.GetProperty("name").GetString(),
            sample.TryGetProperty("detail", out var detail) ? detail.GetString() : null);
    }

    private static async Task<(HttpStatusCode Status, string? Code)> CodeAsync(HttpResponseMessage response)
    {
        using var problem = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Ct));
        return (response.StatusCode, problem.RootElement.GetProperty("code").GetString());
    }

    private static async Task<ItemsPage> ItemsAsync(HttpClient client, string url)
    {
        using var response = await client.GetAsync(url, Ct);
        Assert.True(response.StatusCode == HttpStatusCode.OK, $"{url}: {(int)response.StatusCode} {await response.Content.ReadAsStringAsync(Ct)}");
        return (await response.Content.ReadFromJsonAsync<ItemsPage>(Ct))!;
    }

    private sealed record ItemsPage(ItemRow[] Items, int TotalCount, int TotalPages);

    private sealed record ItemRow(Guid Id, string Code);

    // Cada pedido con un cuerpo vacío del tipo que acepta la ruta (las importaciones, multipart: con otro, el ruteo responde 415
    // antes de mirar el permiso) y su clave de idempotencia: el permiso se mira antes que el cuerpo.
    private static async Task<HttpResponseMessage> SendAsync(HttpClient client, string method, string path)
    {
        if (method == "DELETE") return await client.DeleteAsync(path, Ct);
        using var request = new HttpRequestMessage(new HttpMethod(method), path);
        if (method != "GET")
        {
            request.Content = path.Contains("/imports", StringComparison.Ordinal)
                ? new MultipartFormDataContent { { new StringContent("Replace"), "mode" } }
                : JsonContent.Create(new { });
            request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString("D"));
        }
        return await client.SendAsync(request, Ct);
    }
}
