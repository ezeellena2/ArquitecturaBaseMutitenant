using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Forms;

/// <summary>
/// Pruebas de integración de diseño de formularios (E14, B3): 401, 403, módulo apagado (404), organización ajena (404), alta idempotente
/// con prefijo propuesto o explícito, guardado de borrador con «elegir varias» y títulos, guardado sin cambios que solo escribe
/// <c>ModifiedAtUtc</c> sin emitir identidades ni auditar, ausencia de 409 falsos cuando cambia <see cref="FormDefinitionState"/>, y
/// listado paginado con búsqueda sin acentos, filtro de estado y orden por cada columna en los dos sentidos (262 y 264).
/// </summary>
[Collection(ApiTestGroup.Name)]
public sealed class FormDefinitionsTests(ApiFactory factory)
{
    private const string Root = FormsTestData.Forms;
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Create_and_update_resolve_new_questions_options_rows_and_formulas_in_one_request()
    {
        var (owner, _, _) = await FormsTestData.BusinessAsync(factory, "Identidades temporales del borrador");
        using var client = owner;
        var (questions, aliases) = LogicQuestions();
        using var post = await PostCreateAsync(client, new { name = "Pedido", prefix = "PED", audience = "Employees", questions });
        var created = await ReadSuccessfulAsync(post, HttpStatusCode.Created);
        AssertDraftLogic(created.GetProperty("questions"), aliases);

        var formId = created.GetProperty("id").GetGuid();
        var (nextQuestions, nextAliases) = LogicQuestions();
        using var put = await client.PutAsJsonAsync($"{Root}/{formId}/draft", new
        {
            name = "Pedido",
            prefix = "PED",
            audience = "Employees",
            questions = nextQuestions,
            version = created.GetProperty("version").GetUInt32(),
        }, Ct);
        var updated = await ReadSuccessfulAsync(put, HttpStatusCode.OK);
        AssertDraftLogic(updated.GetProperty("questions"), nextAliases);

        var read = await client.GetFromJsonAsync<JsonElement>($"{Root}/{formId}", Ct);
        Assert.Equal(updated.GetProperty("questions").GetRawText(), read.GetProperty("questions").GetRawText());
    }

    private static (object[] Questions, Guid[] Aliases) LogicQuestions()
    {
        var field = Guid.NewGuid();
        var option = Guid.NewGuid();
        var block = Guid.NewGuid();
        var item = Guid.NewGuid();
        return ([
            new
            {
                type = "Choice", label = "Estado", required = true, clientFieldId = field,
                options = new[] { new { label = "Elegida", clientChoiceId = option } },
            },
            new
            {
                type = "ShortText", label = "Observación", required = false,
                visibleIf = new[] { new { fieldId = field, @operator = "in", values = new[] { option.ToString("D") } } },
            },
            new { type = "Rows", label = "Productos", required = true, clientFieldId = block, rows = new { minRows = 1, maxRows = 3 } },
            new { type = "Number", label = "Cantidad", required = true, rowsOf = block, clientFieldId = item },
            new
            {
                type = "Calculation", label = "Total", required = false,
                calculation = new { tokens = new[] { new { kind = "rowSum", fieldId = item } }, decimals = 0 },
            },
        ], [field, option, block, item]);
    }

    private static void AssertDraftLogic(JsonElement questions, Guid[] aliases)
    {
        var choice = questions[0].GetProperty("options")[0].GetProperty("choiceId").GetGuid();
        var condition = questions[1].GetProperty("visibleIf")[0];
        Assert.Equal(questions[0].GetProperty("fieldId").GetGuid(), condition.GetProperty("fieldId").GetGuid());
        Assert.Equal(choice, condition.GetProperty("values")[0].GetGuid());
        Assert.Equal(questions[2].GetProperty("fieldId").GetGuid(), questions[3].GetProperty("rowsOf").GetGuid());
        var token = questions[4].GetProperty("calculation").GetProperty("tokens")[0];
        Assert.Equal("rowSum", token.GetProperty("kind").GetString());
        Assert.Equal(questions[3].GetProperty("fieldId").GetGuid(), token.GetProperty("fieldId").GetGuid());
        foreach (var alias in aliases)
            Assert.DoesNotContain(alias.ToString("D"), questions.GetRawText(), StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("clientFieldId", questions.GetRawText(), StringComparison.Ordinal);
        Assert.DoesNotContain("clientChoiceId", questions.GetRawText(), StringComparison.Ordinal);
    }

    private static async Task<JsonElement> ReadSuccessfulAsync(HttpResponseMessage response, HttpStatusCode expected)
    {
        var json = await response.Content.ReadAsStringAsync(Ct);
        Assert.True(response.StatusCode == expected, json);
        return JsonSerializer.Deserialize<JsonElement>(json);
    }

    [Fact]
    public async Task Access_permissions_feature_gate_and_tenant_isolation_are_enforced_across_all_definition_routes()
    {
        var (ownerClient, tenantId, _) = await FormsTestData.BusinessAsync(factory, "Permisos formularios");
        using var owner = ownerClient;

        // 1. Anónimo -> 401.
        using var anonymous = FormsTestData.Client(factory);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync(Root, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync(Root + "/filter-counts", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await PostCreateAsync(anonymous, new { name = "A", audience = "Employees" })).StatusCode);

        // 2. Organización sin forms habilitado -> 404.
        using var moduleOffClient = FormsTestData.Client(factory);
        var offOwner = await AccountJourney.RegisterAsync(factory, moduleOffClient, Ct);
        var offTenantId = await OrganizationJourney.StageAsync(factory, offOwner, "Sin Forms " + Guid.NewGuid().ToString("N")[..6], Ct);
        await AccountJourney.AuthorizeAsync(moduleOffClient, "business", Ct, offTenantId);
        Assert.Equal(HttpStatusCode.NotFound, (await moduleOffClient.GetAsync(Root, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await PostCreateAsync(moduleOffClient, new { name = "A", audience = "Employees" })).StatusCode);

        // Crear un formulario como dueño.
        using var createdRes = await PostCreateAsync(owner, new
        {
            name = "Visita a cliente",
            audience = "Both",
            submitLabel = "Enviar",
            questions = new object[]
            {
                new { type = "ShortText", label = "Cliente", required = true, maxLength = 80 },
            },
        });
        Assert.Equal(HttpStatusCode.Created, createdRes.StatusCode);
        var created = await createdRes.Content.ReadFromJsonAsync<JsonElement>(Ct);
        var formId = created.GetProperty("id").GetGuid();
        var version = created.GetProperty("version").GetUInt32();
        Assert.True(created.GetProperty("canManage").GetBoolean());
        Assert.True(created.GetProperty("canPublish").GetBoolean());

        // 3. Miembro sin permisos -> 403 en las 5 rutas.
        using var noPerm = await FormsTestData.MemberAsync(factory, tenantId, permission: null);
        Assert.Equal(HttpStatusCode.Forbidden, (await noPerm.GetAsync(Root, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await noPerm.GetAsync(Root + "/filter-counts", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await noPerm.GetAsync($"{Root}/{formId}", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await PostCreateAsync(noPerm, new { name = "Otro", audience = "Employees" })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await noPerm.PutAsJsonAsync($"{Root}/{formId}/draft",
            new { name = "Visita", prefix = "VIS", audience = "Both", submitLabel = "Enviar", questions = Array.Empty<object>(), version }, Ct)).StatusCode);

        // 4. Miembro con forms.read -> lee lista, conteo y detalle (canManage=false, canPublish=false), y recibe 403 al escribir.
        using var reader = await FormsTestData.MemberAsync(factory, tenantId, Permissions.Forms.Read);
        Assert.Equal(HttpStatusCode.OK, (await reader.GetAsync(Root, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await reader.GetAsync(Root + "/filter-counts", Ct)).StatusCode);
        var readDetail = await reader.GetFromJsonAsync<JsonElement>($"{Root}/{formId}", Ct);
        Assert.False(readDetail.GetProperty("canManage").GetBoolean());
        Assert.False(readDetail.GetProperty("canPublish").GetBoolean());
        Assert.Equal(HttpStatusCode.Forbidden, (await PostCreateAsync(reader, new { name = "Otro", audience = "Employees" })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await reader.PutAsJsonAsync($"{Root}/{formId}/draft",
            new { name = "Visita", prefix = "VIS", audience = "Both", submitLabel = "Enviar", questions = Array.Empty<object>(), version }, Ct)).StatusCode);

        // 5. Otra organización -> 404 en GET y PUT, conteo 0 y el mismo prefijo VIS está libre allá.
        var (otherOwner, _, _) = await FormsTestData.BusinessAsync(factory, "Otra organización");
        using var other = otherOwner;
        Assert.Equal(HttpStatusCode.NotFound, (await other.GetAsync($"{Root}/{formId}", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await other.PutAsJsonAsync($"{Root}/{formId}/draft",
            new { name = "Visita", prefix = "VIS", audience = "Both", submitLabel = "Enviar", questions = Array.Empty<object>(), version }, Ct)).StatusCode);
        var otherCounts = await other.GetFromJsonAsync<JsonElement>(Root + "/filter-counts", Ct);
        Assert.Equal(0, otherCounts.GetProperty("all").GetInt32());
        using var samePrefixOtherOrg = await PostCreateAsync(other, new { name = "Visita propia", prefix = "VIS", audience = "Employees" });
        Assert.Equal(HttpStatusCode.Created, samePrefixOtherOrg.StatusCode);
    }

    [Fact]
    public async Task Create_suggests_free_prefixes_handles_concurrent_collisions_and_replays_idempotently()
    {
        var (ownerClient, _, _) = await FormsTestData.BusinessAsync(factory, "Alta e idempotencia");
        using var client = ownerClient;

        // Sin Idempotency-Key -> 400 Request.IdempotencyKeyRequired.
        using (var missingKey = await client.PostAsJsonAsync(Root, new { name = "Visita", audience = "Employees" }, Ct))
        {
            Assert.Equal(HttpStatusCode.BadRequest, missingKey.StatusCode);
            var problem = await missingKey.Content.ReadFromJsonAsync<JsonElement>(Ct);
            Assert.Equal("Request.IdempotencyKeyRequired", problem.GetProperty("code").GetString());
        }

        // Idempotencia: misma clave repite el 201 sin duplicar; misma clave con otro cuerpo -> 422.
        var key = Guid.NewGuid().ToString("D");
        var body = new
        {
            name = "Árboles del sur",
            audience = "Employees",
            submitLabel = "Confirmar",
            questions = new object[] { new { type = "YesNo", label = "¿Podado?", required = true } },
            titles = new object[] { new { text = "Estado", start = 0 } },
        };
        using var first = await PostCreateAsync(client, body, key);
        Assert.Equal(HttpStatusCode.Created, first.StatusCode);
        Assert.NotNull(first.Headers.Location);
        var firstBody = await first.Content.ReadFromJsonAsync<JsonElement>(Ct);
        Assert.Equal("ARB", firstBody.GetProperty("prefix").GetString());

        using var replayed = await PostCreateAsync(client, body, key);
        Assert.Equal(HttpStatusCode.Created, replayed.StatusCode);
        Assert.Contains("true", replayed.Headers.GetValues("Idempotent-Replayed"));
        var replayedBody = await replayed.Content.ReadFromJsonAsync<JsonElement>(Ct);
        Assert.Equal(firstBody.GetProperty("id").GetGuid(), replayedBody.GetProperty("id").GetGuid());

        using var reused = await PostCreateAsync(client, new { name = "Distinto", audience = "Employees" }, key);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, reused.StatusCode);

        // Dos altas simultáneas sin prefix con el mismo nombre obtienen prefijos libres distintos (INS e INS2).
        var tasks = await Task.WhenAll(
            PostCreateAsync(client, new { name = "Inspección", audience = "Employees" }),
            PostCreateAsync(client, new { name = "Inspección", audience = "Customers" }));
        Assert.All(tasks, response => Assert.Equal(HttpStatusCode.Created, response.StatusCode));
        var prefixes = new List<string>();
        foreach (var response in tasks)
        {
            using (response)
            {
                var doc = await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
                prefixes.Add(doc.GetProperty("prefix").GetString()!);
            }
        }
        Assert.Equal(["INS", "INS2"], prefixes.Order(StringComparer.Ordinal));

        // Prefijo explícito ocupado -> 409 Forms.Definition.PrefixTaken; inválido -> 400 Forms.Definition.PrefixInvalid.
        using var taken = await PostCreateAsync(client, new { name = "Otra", prefix = "ARB", audience = "Employees" });
        Assert.Equal(HttpStatusCode.Conflict, taken.StatusCode);
        Assert.Equal(FormDefinitionErrors.PrefixTakenCode, (await taken.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("code").GetString());

        using var invalidPrefix = await PostCreateAsync(client, new { name = "Otra", prefix = "1ARB", audience = "Employees" });
        Assert.Equal(HttpStatusCode.BadRequest, invalidPrefix.StatusCode);
        Assert.Equal(FormDefinitionErrors.PrefixInvalidCode, (await invalidPrefix.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("code").GetString());
    }

    [Fact]
    public async Task Draft_preserves_order_and_identities_supports_unchanged_save_without_audit_and_avoids_false_409_from_state_row()
    {
        var (ownerClient, tenantId, ownerId) = await FormsTestData.BusinessAsync(factory, "Borrador y estado");
        using var client = ownerClient;
        var catA = await FormsTestData.CreateManualAsync(factory, tenantId, "Catálogo A", ("A", "Uno"));
        var catB = await FormsTestData.CreateManualAsync(factory, tenantId, "Catálogo B", ("B", "Dos"));
        var catC = await FormsTestData.CreateManualAsync(factory, tenantId, "Catálogo C", ("C", "Tres"));

        // Crear con «elegir varias», una pregunta de catálogo y dos títulos de sección.
        using var createRes = await PostCreateAsync(client, new
        {
            name = "Control de vehículo",
            audience = "Employees",
            submitLabel = "Enviar control",
            questions = new object[]
            {
                new { type = "ShortText", label = "Patente", required = true, maxLength = 20 },
                new
                {
                    type = "MultiChoice",
                    label = "Fallas detectadas",
                    help = "Marcá hasta 3",
                    required = true,
                    minSelections = 1,
                    maxSelections = 3,
                    options = new object[]
                    {
                        new { label = "Motor" },
                        new { label = "Frenos" },
                        new { label = "Luces" },
                    },
                },
                new { type = "Choice", label = "Sucursal", required = true, catalogId = catA.Id },
            },
            titles = new object[]
            {
                new { text = "Datos del vehículo", start = 0 },
                new { text = "Revisión mecánica", start = 1 },
            },
        });
        Assert.Equal(HttpStatusCode.Created, createRes.StatusCode);
        var detail = await createRes.Content.ReadFromJsonAsync<JsonElement>(Ct);
        var formId = detail.GetProperty("id").GetGuid();
        var v1 = detail.GetProperty("version").GetUInt32();
        var q0Id = detail.GetProperty("questions")[0].GetProperty("fieldId").GetGuid();
        var q1Id = detail.GetProperty("questions")[1].GetProperty("fieldId").GetGuid();
        var qCatId = detail.GetProperty("questions")[2].GetProperty("fieldId").GetGuid();
        var opt0Id = detail.GetProperty("questions")[1].GetProperty("options")[0].GetProperty("choiceId").GetGuid();
        var opt1Id = detail.GetProperty("questions")[1].GetProperty("options")[1].GetProperty("choiceId").GetGuid();
        var opt2Id = detail.GetProperty("questions")[1].GetProperty("options")[2].GetProperty("choiceId").GetGuid();
        var t0Id = detail.GetProperty("titles")[0].GetProperty("titleId").GetGuid();
        var t1Id = detail.GetProperty("titles")[1].GetProperty("titleId").GetGuid();

        Assert.Equal(1, await CountFormAuditsAsync(tenantId, formId));

        // 1. Guardar sin cambios: escribe solo ModifiedAtUtc, sube xmin, conserva todas las identidades y NO audita preguntas ni definición.
        var samePayload = new
        {
            name = "Control de vehículo",
            prefix = "CON",
            audience = "Employees",
            submitLabel = "Enviar control",
            questions = new object[]
            {
                new { fieldId = q0Id, type = "ShortText", label = "Patente", required = true, maxLength = 20 },
                new
                {
                    fieldId = q1Id,
                    type = "MultiChoice",
                    label = "Fallas detectadas",
                    help = "Marcá hasta 3",
                    required = true,
                    minSelections = 1,
                    maxSelections = 3,
                    options = new object[]
                    {
                        new { choiceId = opt0Id, label = "Motor" },
                        new { choiceId = opt1Id, label = "Frenos" },
                        new { choiceId = opt2Id, label = "Luces" },
                    },
                },
                new { fieldId = qCatId, type = "Choice", label = "Sucursal", required = true, catalogId = catA.Id },
            },
            titles = new object[]
            {
                new { titleId = t0Id, text = "Datos del vehículo", start = 0 },
                new { titleId = t1Id, text = "Revisión mecánica", start = 1 },
            },
            version = v1,
        };

        using var unchangedRes = await client.PutAsJsonAsync($"{Root}/{formId}/draft", samePayload, Ct);
        Assert.Equal(HttpStatusCode.OK, unchangedRes.StatusCode);
        var unchanged = await unchangedRes.Content.ReadFromJsonAsync<JsonElement>(Ct);
        var v2 = unchanged.GetProperty("version").GetUInt32();
        Assert.NotEqual(v1, v2);
        Assert.Equal(q0Id, unchanged.GetProperty("questions")[0].GetProperty("fieldId").GetGuid());
        Assert.Equal(q1Id, unchanged.GetProperty("questions")[1].GetProperty("fieldId").GetGuid());
        Assert.Equal(qCatId, unchanged.GetProperty("questions")[2].GetProperty("fieldId").GetGuid());
        Assert.Equal(opt0Id, unchanged.GetProperty("questions")[1].GetProperty("options")[0].GetProperty("choiceId").GetGuid());
        Assert.Equal(t0Id, unchanged.GetProperty("titles")[0].GetProperty("titleId").GetGuid());
        Assert.Equal(1, await CountFormAuditsAsync(tenantId, formId));

        // La versión vieja v1 ahora da 409 General.ConcurrencyConflict.
        using var staleRes = await client.PutAsJsonAsync($"{Root}/{formId}/draft", samePayload, Ct);
        Assert.Equal(HttpStatusCode.Conflict, staleRes.StatusCode);
        Assert.Equal("General.ConcurrencyConflict", (await staleRes.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("code").GetString());

        // Antes de publicar, cambiar catalogId de una pregunta conserva su fieldId.
        using var unpublishedCatSwap = await client.PutAsJsonAsync($"{Root}/{formId}/draft", new
        {
            name = "Control de vehículo",
            prefix = "CON",
            audience = "Employees",
            submitLabel = "Enviar control",
            questions = new object[]
            {
                new { fieldId = q0Id, type = "ShortText", label = "Patente", required = true, maxLength = 20 },
                new
                {
                    fieldId = q1Id,
                    type = "MultiChoice",
                    label = "Fallas detectadas",
                    help = "Marcá hasta 3",
                    required = true,
                    minSelections = 1,
                    maxSelections = 3,
                    options = new object[]
                    {
                        new { choiceId = opt0Id, label = "Motor" },
                        new { choiceId = opt1Id, label = "Frenos" },
                        new { choiceId = opt2Id, label = "Luces" },
                    },
                },
                new { fieldId = qCatId, type = "Choice", label = "Sucursal", required = true, catalogId = catB.Id },
            },
            titles = new object[]
            {
                new { titleId = t0Id, text = "Datos del vehículo", start = 0 },
                new { titleId = t1Id, text = "Revisión mecánica", start = 1 },
            },
            version = v2,
        }, Ct);
        Assert.Equal(HttpStatusCode.OK, unpublishedCatSwap.StatusCode);
        var swappedBeforePub = await unpublishedCatSwap.Content.ReadFromJsonAsync<JsonElement>(Ct);
        v2 = swappedBeforePub.GetProperty("version").GetUInt32();
        Assert.Equal(qCatId, swappedBeforePub.GetProperty("questions")[2].GetProperty("fieldId").GetGuid());

        // 2. Cambiar FormDefinitionState en el medio (una publicación que se activa y bloquea el prefijo + numeración de respuesta)
        // NO invalida v2 al editar el borrador (T7). Y después de publicada la versión, cambiar catalogId re-emite fieldId.
        await SimulatePublicationAndRecordOnStateAsync(tenantId, formId, ownerId);

        using var afterStateRes = await client.PutAsJsonAsync($"{Root}/{formId}/draft", new
        {
            name = "Control de vehículo",
            prefix = "CON",
            audience = "Both",
            submitLabel = "Enviar control",
            questions = new object[]
            {
                // Cambiar el rango de MultiChoice conserva la identidad; sumar una pregunta nueva al medio devuelve las identidades en el mismo orden.
                new { fieldId = q0Id, type = "ShortText", label = "Patente", required = true, maxLength = 20 },
                new { type = "Date", label = "Fecha de control", required = false },
                new
                {
                    fieldId = q1Id,
                    type = "MultiChoice",
                    label = "Fallas detectadas",
                    help = "Marcá hasta 2",
                    required = false,
                    minSelections = 0,
                    maxSelections = 2,
                    options = new object[]
                    {
                        new { choiceId = opt0Id, label = "Motor" },
                        new { label = "Dirección" },
                        new { choiceId = opt2Id, label = "Luces" },
                    },
                },
                new { fieldId = qCatId, type = "Choice", label = "Sucursal", required = true, catalogId = catC.Id },
            },
            titles = new object[]
            {
                new { titleId = t0Id, text = "Datos del vehículo", start = 0 },
                new { titleId = t1Id, text = "Revisión mecánica", start = 2 },
                new { text = "Al cierre sin preguntas", start = 4 },
            },
            version = v2,
        }, Ct);
        Assert.Equal(HttpStatusCode.OK, afterStateRes.StatusCode);
        var updated = await afterStateRes.Content.ReadFromJsonAsync<JsonElement>(Ct);
        var v3 = updated.GetProperty("version").GetUInt32();
        Assert.Equal(q0Id, updated.GetProperty("questions")[0].GetProperty("fieldId").GetGuid());
        var newDateId = updated.GetProperty("questions")[1].GetProperty("fieldId").GetGuid();
        Assert.NotEqual(Guid.Empty, newDateId);
        Assert.Equal(q1Id, updated.GetProperty("questions")[2].GetProperty("fieldId").GetGuid());
        Assert.NotEqual(qCatId, updated.GetProperty("questions")[3].GetProperty("fieldId").GetGuid());
        Assert.Equal(opt0Id, updated.GetProperty("questions")[2].GetProperty("options")[0].GetProperty("choiceId").GetGuid());
        Assert.NotEqual(opt1Id, updated.GetProperty("questions")[2].GetProperty("options")[1].GetProperty("choiceId").GetGuid());
        Assert.Equal(opt2Id, updated.GetProperty("questions")[2].GetProperty("options")[2].GetProperty("choiceId").GetGuid());
        Assert.Equal(3, await CountFormAuditsAsync(tenantId, formId));

        // Intentar cambiar el prefijo bloqueado devuelve 409 Forms.Definition.PrefixLocked (no conflicto de edición).
        using var lockedPrefixRes = await client.PutAsJsonAsync($"{Root}/{formId}/draft", new
        {
            name = "Control de vehículo",
            prefix = "NUEVO",
            audience = "Both",
            submitLabel = "Enviar control",
            questions = Array.Empty<object>(),
            version = v3,
        }, Ct);
        Assert.Equal(HttpStatusCode.Conflict, lockedPrefixRes.StatusCode);
        Assert.Equal(FormDefinitionErrors.PrefixLockedCode,
            (await lockedPrefixRes.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("code").GetString());
    }

    [Fact]
    public async Task List_and_filter_counts_support_accent_insensitive_search_status_filter_pagination_and_all_sorts()
    {
        var (ownerClient, tenantId, ownerId) = await FormsTestData.BusinessAsync(factory, "Listado y orden");
        using var client = ownerClient;

        var f1 = await CreateFormAsync(client, "Camión de reparto", 3);
        var f2 = await CreateFormAsync(client, "Árboles urbanos", 1);
        var f3 = await CreateFormAsync(client, "Balance_mensual%2026", 2);
        await SimulatePublicationAndRecordOnStateAsync(tenantId, f2, ownerId);

        // filter-counts devuelve { all: 3 }.
        var counts = await client.GetFromJsonAsync<JsonElement>(Root + "/filter-counts", Ct);
        Assert.Equal(3, counts.GetProperty("all").GetInt32());

        // Búsqueda sin acentos y escape de comodines % y _.
        var accentPage = await client.GetFromJsonAsync<JsonElement>(Root + "?search=arboles", Ct);
        Assert.Equal(1, accentPage.GetProperty("totalCount").GetInt32());
        Assert.Equal(f2, accentPage.GetProperty("items")[0].GetProperty("id").GetGuid());

        var wildcardPage = await client.GetFromJsonAsync<JsonElement>(Root + "?search=%252026", Ct);
        Assert.Equal(1, wildcardPage.GetProperty("totalCount").GetInt32());
        Assert.Equal(f3, wildcardPage.GetProperty("items")[0].GetProperty("id").GetGuid());

        // Filtro por estado: published (1) y drafts (2). Si después se abre una segunda publicación aún en curso, activeVersionNumber sigue en 1 y publication muestra la última (2).
        await SimulateSecondOpenPublicationAsync(tenantId, f2, ownerId);
        var published = await client.GetFromJsonAsync<JsonElement>(Root + "?status=Published", Ct);
        Assert.Equal([f2], IdsOf(published));
        Assert.Equal("Published", published.GetProperty("items")[0].GetProperty("status").GetString());
        Assert.Equal(1, published.GetProperty("items")[0].GetProperty("activeVersionNumber").GetInt32());
        Assert.Equal("Accepted", published.GetProperty("items")[0].GetProperty("publication").GetProperty("state").GetString());
        Assert.Equal(2, published.GetProperty("items")[0].GetProperty("publication").GetProperty("versionNumber").GetInt32());

        var drafts = await client.GetFromJsonAsync<JsonElement>(Root + "?status=Drafts&sort=name", Ct);
        Assert.Equal([f3, f1], IdsOf(drafts));

        // Orden por cada columna en los dos sentidos (264).
        Assert.Equal([f2, f3, f1], IdsOf(await client.GetFromJsonAsync<JsonElement>(Root + "?sort=name", Ct)));
        Assert.Equal([f1, f3, f2], IdsOf(await client.GetFromJsonAsync<JsonElement>(Root + "?sort=-name", Ct)));
        Assert.Equal([f2, f3, f1], IdsOf(await client.GetFromJsonAsync<JsonElement>(Root + "?sort=questionCount", Ct)));
        Assert.Equal([f1, f3, f2], IdsOf(await client.GetFromJsonAsync<JsonElement>(Root + "?sort=-questionCount", Ct)));
        Assert.Equal(f2, IdsOf(await client.GetFromJsonAsync<JsonElement>(Root + "?sort=status", Ct))[0]);
        Assert.Equal(f2, IdsOf(await client.GetFromJsonAsync<JsonElement>(Root + "?sort=-status", Ct))[^1]);
        Assert.Equal(3, IdsOf(await client.GetFromJsonAsync<JsonElement>(Root + "?sort=updatedAtUtc", Ct)).Length);
        Assert.Equal(3, IdsOf(await client.GetFromJsonAsync<JsonElement>(Root + "?sort=-updatedAtUtc", Ct)).Length);

        // Página fuera de rango devuelve items vacío y conserva totalCount.
        var outOfRange = await client.GetFromJsonAsync<JsonElement>(Root + "?page=5&pageSize=10", Ct);
        Assert.Equal(3, outOfRange.GetProperty("totalCount").GetInt32());
        Assert.Equal(0, outOfRange.GetProperty("items").GetArrayLength());
    }

    [Fact]
    public async Task A_deleted_form_leaves_the_reads_but_keeps_its_prefix_reserved()
    {
        var (ownerClient, tenantId, _) = await FormsTestData.BusinessAsync(factory, "Prefijo de un borrado");
        using var client = ownerClient;
        var deleted = await CreateFormAsync(client, "Visita", 1);
        var kept = await CreateFormAsync(client, "Control", 1);
        await SoftDeleteAsync(tenantId, deleted);

        // E17 (B1): el borrado lógico lo saca de la lista, de los conteos y del detalle.
        var page = await client.GetFromJsonAsync<JsonElement>(Root, Ct);
        Assert.Equal([kept], IdsOf(page));
        var counts = await client.GetFromJsonAsync<JsonElement>(Root + "/filter-counts", Ct);
        Assert.Equal(1, counts.GetProperty("all").GetInt32());
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"{Root}/{deleted}", Ct)).StatusCode);

        // Su prefijo sigue ocupado: pedido a mano es PrefixTaken, y el propuesto lo saltea.
        using var taken = await PostCreateAsync(client, new { name = "Otra visita", prefix = "VIS", audience = "Employees" });
        Assert.Equal(HttpStatusCode.Conflict, taken.StatusCode);
        Assert.Equal(FormDefinitionErrors.PrefixTakenCode, (await taken.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("code").GetString());
        using var suggested = await PostCreateAsync(client, new { name = "Visita", audience = "Employees" });
        Assert.Equal(HttpStatusCode.Created, suggested.StatusCode);
        Assert.Equal("VIS2", (await suggested.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("prefix").GetString());
    }

    [Fact]
    public async Task Linking_a_question_to_a_catalog_needs_formcatalogs_read_but_keeping_an_existing_link_does_not()
    {
        var (ownerClient, tenantId, _) = await FormsTestData.BusinessAsync(factory, "Vínculo con catálogo");
        using var owner = ownerClient;
        var branches = await FormsTestData.CreateManualAsync(factory, tenantId, "Sucursales", ("S1", "Centro"));
        var zones = await FormsTestData.CreateManualAsync(factory, tenantId, "Zonas", ("Z1", "Norte"));
        using var editor = await FormsTestData.MemberAsync(factory, tenantId, Permissions.Forms.Manage);

        // 1. Sin formcatalogs.read no puede crear un formulario con una pregunta «De un catálogo».
        using (var created = await PostCreateAsync(editor, new
        {
            name = "Visita",
            audience = "Employees",
            submitLabel = "Enviar",
            questions = new object[] { new { type = "Choice", label = "Sucursal", required = true, catalogId = branches.Id } },
        }))
        {
            Assert.Equal(HttpStatusCode.BadRequest, created.StatusCode);
            var problem = await created.Content.ReadFromJsonAsync<JsonElement>(Ct);
            Assert.Equal(FormDraftErrors.CatalogUnavailableCode, problem.GetProperty("code").GetString());
        }

        // 2. Quien sí lo tiene vincula la pregunta; el editor guarda el borrador con ese vínculo y otro nombre.
        Guid formId;
        using (var created = await PostCreateAsync(owner, new
        {
            name = "Visita",
            audience = "Employees",
            submitLabel = "Enviar",
            questions = new object[] { new { type = "Choice", label = "Sucursal", required = true, catalogId = branches.Id } },
        }))
        {
            Assert.Equal(HttpStatusCode.Created, created.StatusCode);
            formId = (await created.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("id").GetGuid();
        }

        var detail = await editor.GetFromJsonAsync<JsonElement>($"{Root}/{formId}", Ct);
        var fieldId = detail.GetProperty("questions")[0].GetProperty("fieldId").GetGuid();
        object Draft(string name, uint version, params object[] questions) => new
        {
            name,
            prefix = detail.GetProperty("prefix").GetString(),
            audience = "Employees",
            submitLabel = "Enviar",
            questions,
            titles = Array.Empty<object>(),
            version,
        };

        uint version;
        using (var kept = await editor.PutAsJsonAsync($"{Root}/{formId}/draft",
            Draft("Visita técnica", detail.GetProperty("version").GetUInt32(),
                new { fieldId, type = "Choice", label = "Sucursal", required = true, catalogId = branches.Id }), Ct))
        {
            Assert.Equal(HttpStatusCode.OK, kept.StatusCode);
            version = (await editor.GetFromJsonAsync<JsonElement>($"{Root}/{formId}", Ct)).GetProperty("version").GetUInt32();
        }

        // 3. Copiar un catalogId a una pregunta nueva, o cambiárselo a la que ya estaba, no se guarda.
        using (var added = await editor.PutAsJsonAsync($"{Root}/{formId}/draft", Draft("Visita técnica", version,
            new { fieldId, type = "Choice", label = "Sucursal", required = true, catalogId = branches.Id },
            new { type = "Choice", label = "Zona", required = true, catalogId = zones.Id }), Ct))
        {
            Assert.Equal(HttpStatusCode.BadRequest, added.StatusCode);
            Assert.Equal(FormDraftErrors.CatalogUnavailableCode,
                (await added.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("code").GetString());
        }

        using (var swapped = await editor.PutAsJsonAsync($"{Root}/{formId}/draft", Draft("Visita técnica", version,
            new { fieldId, type = "Choice", label = "Sucursal", required = true, catalogId = zones.Id }), Ct))
        {
            Assert.Equal(HttpStatusCode.BadRequest, swapped.StatusCode);
        }

        var after = await owner.GetFromJsonAsync<JsonElement>($"{Root}/{formId}", Ct);
        Assert.Single(after.GetProperty("questions").EnumerateArray());
        Assert.Equal(branches.Id, after.GetProperty("questions")[0].GetProperty("catalogId").GetGuid());
    }

    private static Guid[] IdsOf(JsonElement page) =>
        [.. page.GetProperty("items").EnumerateArray().Select(item => item.GetProperty("id").GetGuid())];

    private static async Task<Guid> CreateFormAsync(HttpClient client, string name, int questionCount)
    {
        var questions = Enumerable.Range(1, questionCount)
            .Select(i => (object)new { type = "ShortText", label = $"P{i}", required = false })
            .ToArray();
        using var response = await PostCreateAsync(client, new { name, audience = "Both", submitLabel = "Enviar", questions });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("id").GetGuid();
    }

    private static Task<HttpResponseMessage> PostCreateAsync(HttpClient client, object body, string? idempotencyKey = null)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, Root) { Content = JsonContent.Create(body) };
        request.Headers.Add("Idempotency-Key", idempotencyKey ?? Guid.NewGuid().ToString("D"));
        return client.SendAsync(request, Ct);
    }

    private async Task<long> CountFormAuditsAsync(Guid tenantId, Guid formId)
    {
        await using var connection = new NpgsqlConnection(factory.AdminConnectionString);
        await connection.OpenAsync(Ct);
        await using var setTenant = new NpgsqlCommand($"SELECT set_config('app.tenant_id', '{tenantId:D}', false);", connection);
        await setTenant.ExecuteNonQueryAsync(Ct);
        await using var command = new NpgsqlCommand(
            """SELECT count(*) FROM tenant."AuditEntries" WHERE "TenantId" = @tenantId AND "EntityType" = 'FormDefinition' AND "EntityId" = @id""",
            connection);
        command.Parameters.AddWithValue("tenantId", tenantId);
        command.Parameters.AddWithValue("id", formId);
        return (long)(await command.ExecuteScalarAsync(Ct))!;
    }

    private async Task SimulatePublicationAndRecordOnStateAsync(Guid tenantId, Guid formId, Guid actorUserId)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        using var tenant = services.GetRequiredService<ITenantScope>().Enter(tenantId);
        var nowUtc = services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
        var saved = await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async token =>
        {
            var db = services.GetRequiredService<ApplicationDbContext>();
            var definition = await db.Set<FormDefinition>().AsNoTracking()
                .SingleAsync(row => row.TenantId == tenantId && row.Id == formId, token);
            var state = await db.Set<FormDefinitionState>()
                .SingleAsync(row => row.TenantId == tenantId && row.DefinitionId == formId, token);
            var sealedVersion = FormVersion.Seal(definition, 1, actorUserId, nowUtc).Value;
            var publication = FormPublication.Create(formId, sealedVersion.Id, actorUserId, nowUtc);
            state.LockPrefix(nowUtc);
            Assert.True(publication.BeginPreparing().IsSuccess);
            Assert.True(publication.PublishAndActivate(state, nowUtc).IsSuccess);
            state.IssueNextNumber();
            db.Add(sealedVersion);
            db.Add(publication);
            db.Entry(state).State = EntityState.Modified;
            return Result.Success();
        }, CommitPolicy.OnSuccess, Ct);
        Assert.True(saved.IsSuccess, saved.IsFailure ? saved.Error.Code : null);
    }

    // Hasta que B6 sume el borrado, el test borra como lo hará el servicio: Remove y el interceptor lo vuelve una marca.
    private async Task SoftDeleteAsync(Guid tenantId, Guid formId)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        using var tenant = services.GetRequiredService<ITenantScope>().Enter(tenantId);
        var saved = await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async token =>
        {
            var db = services.GetRequiredService<ApplicationDbContext>();
            db.Remove(await db.Set<FormDefinition>().SingleAsync(row => row.TenantId == tenantId && row.Id == formId, token));
            return Result.Success();
        }, CommitPolicy.OnSuccess, Ct);
        Assert.True(saved.IsSuccess, saved.IsFailure ? saved.Error.Code : null);

        await using var connection = new NpgsqlConnection(factory.AdminConnectionString);
        await connection.OpenAsync(Ct);
        await using var setTenant = new NpgsqlCommand($"SELECT set_config('app.tenant_id', '{tenantId:D}', false);", connection);
        await setTenant.ExecuteNonQueryAsync(Ct);
        await using var command = new NpgsqlCommand(
            """SELECT "IsDeleted" AND "DeletedAtUtc" IS NOT NULL FROM tenant."FormDefinitions" WHERE "TenantId" = @tenantId AND "Id" = @id""",
            connection);
        command.Parameters.AddWithValue("tenantId", tenantId);
        command.Parameters.AddWithValue("id", formId);
        Assert.True((bool)(await command.ExecuteScalarAsync(Ct))!);
    }

    private async Task SimulateSecondOpenPublicationAsync(Guid tenantId, Guid formId, Guid actorUserId)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        using var tenant = services.GetRequiredService<ITenantScope>().Enter(tenantId);
        var nowUtc = services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime.AddMinutes(1);
        var saved = await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async token =>
        {
            var db = services.GetRequiredService<ApplicationDbContext>();
            var definition = await db.Set<FormDefinition>().AsNoTracking()
                .SingleAsync(row => row.TenantId == tenantId && row.Id == formId, token);
            var sealedV2 = FormVersion.Seal(definition, 2, actorUserId, nowUtc).Value;
            db.Add(sealedV2);
            db.Add(FormPublication.Create(formId, sealedV2.Id, actorUserId, nowUtc));
            return Result.Success();
        }, CommitPolicy.OnSuccess, Ct);
        Assert.True(saved.IsSuccess, saved.IsFailure ? saved.Error.Code : null);
    }
}
