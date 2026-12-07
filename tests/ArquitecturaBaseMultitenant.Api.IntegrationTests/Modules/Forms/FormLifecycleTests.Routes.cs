using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Forms;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Forms;

/// <summary>
/// E17 · B12: las rutas del ciclo de vida. Sin sesión, 401; con Formularios apagado, 404; sin su permiso, 403 antes de mirar el
/// formulario, y con él, el 404 del que no existe. Ver lo que muestran los diálogos pide forms.read; dar de baja, forms.publish, y
/// borrar y copiar, forms.manage. Lo que dice el canal (envíos abiertos, último vencimiento y retiro) llega a los diálogos, a la lista
/// y al detalle, la cantidad de respuestas solo con formrecords.read, y un formulario borrado no rompe ninguna lectura (lección 2).
/// </summary>
public sealed partial class FormLifecycleTests
{
    /// <summary>La ruta, su permiso y un pedido válido; con un id que no existe, quien pasa el permiso recibe el 404 del formulario.</summary>
    private static readonly (string Method, string Route, string Permission)[] LifecycleRoutes =
    [
        ("GET", "/{id}/lifecycle", Permissions.Forms.Read),
        ("POST", "/{id}/deactivation", Permissions.Forms.Publish),
        ("DELETE", "/{id}?version=1", Permissions.Forms.Manage),
        ("GET", "/{id}/copy-proposal", Permissions.Forms.Manage),
        ("POST", "/{id}/copies", Permissions.Forms.Manage),
    ];

    [Fact]
    public async Task Each_lifecycle_route_answers_401_404_off_and_403_before_the_form_and_each_permission_opens_only_its_own()
    {
        var (owner, tenantId, _) = await FormsTestData.BusinessAsync(factory, "Rutas ciclo");
        using var ownerClient = owner;
        using var anonymous = FormsTestData.Client(factory);
        using var off = FormsTestData.Client(factory);
        var offOwner = await AccountJourney.RegisterAsync(factory, off, Ct);
        await AccountJourney.AuthorizeAsync(off, "business", Ct,
            await OrganizationJourney.StageAsync(factory, offOwner, "Sin ciclo " + Guid.NewGuid().ToString("N")[..8], Ct));
        using var without = await FormsTestData.MemberAsync(factory, tenantId, permission: null);
        using var records = await FormsTestData.MemberAsync(factory, tenantId, Permissions.Forms.RecordsRead);
        // Diseñar y publicar incluyen ver (260): los tres ven los diálogos, y cada uno hace solo lo suyo.
        var members = new Dictionary<string, HttpClient>
        {
            [Permissions.Forms.Read] = await FormsTestData.MemberAsync(factory, tenantId, Permissions.Forms.Read),
            [Permissions.Forms.Publish] = await FormsTestData.MemberAsync(factory, tenantId, Permissions.Forms.Publish),
            [Permissions.Forms.Manage] = await FormsTestData.MemberAsync(factory, tenantId, Permissions.Forms.Manage),
        };
        var missing = Guid.NewGuid();

        try
        {
            foreach (var (method, route, permission) in LifecycleRoutes)
            {
                var path = FormsTestData.Forms + route.Replace("{id}", missing.ToString("D"), StringComparison.Ordinal);
                var name = $"{method} {route}";
                await ExpectAsync(anonymous, HttpStatusCode.Unauthorized, "sin sesión");
                await ExpectAsync(off, HttpStatusCode.NotFound, "con Formularios apagado");
                await ExpectAsync(without, HttpStatusCode.Forbidden, "sin permisos");
                await ExpectAsync(records, HttpStatusCode.Forbidden, $"solo con {Permissions.Forms.RecordsRead}");
                foreach (var (granted, client) in members)
                {
                    var allowed = granted == permission || permission == Permissions.Forms.Read;
                    var code = await ExpectAsync(client, allowed ? HttpStatusCode.NotFound : HttpStatusCode.Forbidden, $"solo con {granted}");
                    if (allowed) Assert.Equal(FormDefinitionErrors.NotFoundCode, code);
                }

                Assert.Equal(FormDefinitionErrors.NotFoundCode, await ExpectAsync(ownerClient, HttpStatusCode.NotFound, "el dueño"));

                async Task<string?> ExpectAsync(HttpClient client, HttpStatusCode expected, string who)
                {
                    using var response = await SendLifecycleAsync(client, method, path);
                    var text = await response.Content.ReadAsStringAsync(Ct);
                    Assert.True(response.StatusCode == expected, $"{name} {who}: {(int)response.StatusCode}, se esperaba {(int)expected} {text}");
                    if (string.IsNullOrEmpty(text)) return null;
                    using var document = JsonDocument.Parse(text);
                    return document.RootElement.TryGetProperty("code", out var found) ? found.GetString() : null;
                }
            }
        }
        finally
        {
            foreach (var client in members.Values) client.Dispose();
        }
    }

    [Fact]
    public async Task The_dialogs_the_list_and_the_detail_say_the_open_sends_and_each_retirement_and_the_count_only_with_records_read()
    {
        var channel = new FormPublicationsTests.FakeFormChannel();
        using var host = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<IStructuredFormChannel>();
            services.AddScoped<IStructuredFormChannel>(_ => channel);
        }));
        var (client, tenantId, ownerId) = await FormsTestData.BusinessAsync(factory, host, "Retiro");
        var (active, _, _) = await FormsTestData.SeedPublishedFormAsync(factory, tenantId, ownerId, "Activo", "ACT", 2, StartUtc);
        var draft = await SeedDraftAsync(tenantId, "Borrador", "BRR");
        var retired = new Dictionary<string, Guid>();
        foreach (var (name, prefix) in new[] { ("Pending", "PEN"), ("Uncertain", "INC"), ("Deprecated", "DEP"), ("NeedsAttention", "ATN") })
        {
            var (formId, _, _) = await FormsTestData.SeedPublishedFormAsync(factory, tenantId, ownerId, "Baja " + prefix, prefix, 1, StartUtc);
            await DeactivateAsync(tenantId, formId, ownerId);
            retired[name] = formId;
        }

        // Lo que dice el canal de la versión activa de cada uno. Una dada de baja que el canal todavía no marcó, con un envío abierto,
        // espera (Pending); la activa de un formulario disponible no tiene retiro aunque tenga envíos.
        var states = new Dictionary<Guid, StructuredRetirementState>();
        async Task SayAsync(Guid formId, int openSends, DateTime? lastExpiresAtUtc, StructuredDeprecationState? state, DateTime? atUtc)
        {
            var versionId = await ActiveVersionIdAsync(tenantId, formId);
            states[versionId] = new StructuredRetirementState(versionId, openSends, lastExpiresAtUtc, state, atUtc);
        }

        await SayAsync(active, 2, StartUtc.AddDays(1), state: null, atUtc: null);
        await SayAsync(retired["Pending"], 1, StartUtc.AddHours(3), state: null, atUtc: null);
        await SayAsync(retired["Uncertain"], 0, null, StructuredDeprecationState.Uncertain, null);
        await SayAsync(retired["Deprecated"], 0, null, StructuredDeprecationState.Deprecated, StartUtc.AddHours(2));
        await SayAsync(retired["NeedsAttention"], 0, null, StructuredDeprecationState.NeedsAttention, null);
        channel.NextRetirement = ids => [.. ids.Where(states.ContainsKey).Select(id => states[id])];

        await AssertLifecycleAsync(active, 2, StartUtc.AddDays(1), 2, retirement: null);
        await AssertLifecycleAsync(draft, 0, null, 0, retirement: null);
        await AssertLifecycleAsync(retired["Pending"], 1, StartUtc.AddHours(3), 1, ("Pending", null));
        await AssertLifecycleAsync(retired["Uncertain"], 0, null, 1, ("Uncertain", null));
        await AssertLifecycleAsync(retired["Deprecated"], 0, null, 1, ("Deprecated", StartUtc.AddHours(2)));
        await AssertLifecycleAsync(retired["NeedsAttention"], 0, null, 1, ("NeedsAttention", null));

        // La lista, la de los activos y la de los dados de baja: openSends en una publicada o dada de baja (en un borrador no hay
        // envíos), y el retiro solo en una dada de baja.
        var rows = new Dictionary<Guid, JsonElement>();
        foreach (var query in new[] { "", "?status=Deactivated" })
        {
            using var list = await client.GetAsync(FormsTestData.Forms + query, Ct);
            foreach (var item in (await ReadAsync(list, HttpStatusCode.OK)).GetProperty("items").EnumerateArray())
                rows.Add(item.GetProperty("id").GetGuid(), item);
        }

        Assert.Equal(6, rows.Count);
        Assert.Equal(2, rows[active].GetProperty("openSends").GetInt32());
        Assert.Equal(JsonValueKind.Null, rows[active].GetProperty("retirement").ValueKind);
        Assert.Equal(JsonValueKind.Null, rows[draft].GetProperty("openSends").ValueKind);
        Assert.Equal(1, rows[retired["Pending"]].GetProperty("openSends").GetInt32());
        foreach (var (state, formId) in retired)
        {
            Assert.Equal(state, rows[formId].GetProperty("retirement").GetProperty("state").GetString());
            using var detail = await client.GetAsync($"{FormsTestData.Forms}/{formId}", Ct);
            Assert.Equal(state, (await ReadAsync(detail, HttpStatusCode.OK)).GetProperty("retirement").GetProperty("state").GetString());
        }

        using (var detail = await client.GetAsync($"{FormsTestData.Forms}/{active}", Ct))
        {
            Assert.Equal(JsonValueKind.Null, (await ReadAsync(detail, HttpStatusCode.OK)).GetProperty("retirement").ValueKind);
        }

        Assert.Equal(StartUtc.AddHours(2), rows[retired["Deprecated"]].GetProperty("retirement").GetProperty("deprecatedAtUtc")
            .GetDateTimeOffset().UtcDateTime);

        // Con solo forms.read los diálogos se ven, sin la cantidad de respuestas.
        using var reader = await FormsTestData.MemberAsync(factory, tenantId, Permissions.Forms.Read);
        using var withoutRecords = await reader.GetAsync($"{FormsTestData.Forms}/{active}/lifecycle", Ct);
        Assert.Equal(JsonValueKind.Null, (await ReadAsync(withoutRecords, HttpStatusCode.OK)).GetProperty("recordCount").ValueKind);

        async Task AssertLifecycleAsync(Guid formId, int openSends, DateTime? lastExpiresAtUtc, int recordCount,
            (string State, DateTime? AtUtc)? retirement)
        {
            using var response = await client.GetAsync($"{FormsTestData.Forms}/{formId}/lifecycle", Ct);
            var body = await ReadAsync(response, HttpStatusCode.OK);
            Assert.Equal(openSends, body.GetProperty("openSends").GetInt32());
            Assert.Equal(lastExpiresAtUtc, DateOf(body.GetProperty("lastExpiresAtUtc")));
            Assert.Equal(recordCount, body.GetProperty("recordCount").GetInt32());
            var said = body.GetProperty("retirement");
            if (retirement is null)
            {
                Assert.Equal(JsonValueKind.Null, said.ValueKind);
                return;
            }

            Assert.Equal(retirement.Value.State, said.GetProperty("state").GetString());
            Assert.Equal(retirement.Value.AtUtc, DateOf(said.GetProperty("deprecatedAtUtc")));
        }
    }

    [Fact]
    public async Task A_deleted_form_with_responses_breaks_no_read_and_answers_404_where_it_is_asked_for()
    {
        var (client, tenantId, ownerId) = await FormsTestData.BusinessAsync(factory, "Borrado sin romper");
        var (deleted, _, recordIds) = await FormsTestData.SeedPublishedFormAsync(factory, tenantId, ownerId, "Borrado", "BOR", 2, StartUtc);
        var (kept, _, _) = await FormsTestData.SeedPublishedFormAsync(factory, tenantId, ownerId, "Queda", "QUE", 1, StartUtc);
        // Borrar con respuestas no se puede por la API: se borra en la base, como lo dejaría una versión anterior o un arreglo a mano.
        await DeleteAsync(tenantId, deleted);

        foreach (var path in new[] { FormsTestData.Forms, FormsTestData.Forms + "/overview", FormsTestData.Forms + "/overview?sort=-recordCount",
                     FormsTestData.Forms + "?sort=status" })
        {
            using var response = await client.GetAsync(path, Ct);
            Assert.Equal([kept], (await ReadAsync(response, HttpStatusCode.OK)).GetProperty("items").EnumerateArray()
                .Select(item => item.GetProperty("id").GetGuid()));
        }

        using (var counts = await client.GetAsync(FormsTestData.Forms + "/filter-counts", Ct))
        {
            Assert.Equal(1, (await ReadAsync(counts, HttpStatusCode.OK)).GetProperty("all").GetInt32());
        }

        foreach (var (method, route) in new[]
                 {
                     ("GET", "/{id}"), ("GET", "/{id}/lifecycle"), ("GET", "/{id}/copy-proposal"), ("GET", "/{id}/records/columns"),
                     ("POST", "/{id}/records/search"), ("GET", "/{id}/records/{recordId}"), ("POST", "/{id}/records/dashboard"),
                     ("GET", "/{id}/dashboard-settings"), ("POST", "/{id}/deactivation"), ("DELETE", "/{id}?version=1"),
                 })
        {
            var path = FormsTestData.Forms + route.Replace("{id}", deleted.ToString("D"), StringComparison.Ordinal)
                .Replace("{recordId}", recordIds[0].ToString("D"), StringComparison.Ordinal);
            using var response = await SendLifecycleAsync(client, method, path);
            Assert.True(response.StatusCode == HttpStatusCode.NotFound,
                $"{method} {route}: {(int)response.StatusCode} {await response.Content.ReadAsStringAsync(Ct)}");
        }
    }

    private static DateTime? DateOf(JsonElement value) =>
        value.ValueKind == JsonValueKind.Null ? null : value.GetDateTimeOffset().UtcDateTime;

    private static Task<HttpResponseMessage> SendLifecycleAsync(HttpClient client, string method, string path) => method switch
    {
        "GET" => client.GetAsync(path, Ct),
        "DELETE" => client.DeleteAsync(path, Ct),
        _ when path.EndsWith("/copies", StringComparison.Ordinal) =>
            FormsTestData.PostIdempotentAsync(client, path, new { name = "Copia", prefix = "CPY" }),
        _ when path.EndsWith("/deactivation", StringComparison.Ordinal) => client.PostAsync(path, content: null, Ct),
        _ => client.PostAsJsonAsync(path, new { }, Ct),
    };
}
