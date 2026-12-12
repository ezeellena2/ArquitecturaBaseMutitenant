using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Forms;

/// <summary>
/// E17 · B6: copiar. La copia nace en borrador con el borrador del original tal cual (identidades, catálogos, presentación, filtros
/// por destinatario, títulos, para quién es y botón) y su fila de estado en cero, sin versiones, publicaciones ni respuestas, también
/// de uno dado de baja. La propuesta es «&lt;nombre&gt; (copia)» en la cultura del pedido, cortada para entrar en 80, con el primer prefijo
/// libre desde el original, contando los borrados. Un mismo <c>FieldId</c> en dos formularios no mezcla la planilla, los conteos, el
/// tablero ni lo que usa una opción del catálogo.
/// </summary>
[Collection(ApiTestGroup.Name)]
public sealed class FormCopyTests(ApiFactory factory)
{
    private const string Forms = FormsTestData.Forms;
    private const string Catalogs = FormsTestData.Catalogs;
    private static readonly DateTime StartUtc = new(2026, 12, 6, 9, 0, 0, DateTimeKind.Utc);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_copy_of_a_deactivated_form_keeps_the_draft_identical_and_starts_without_versions_publications_or_records()
    {
        var (owner, tenantId, ownerId) = await FormsTestData.BusinessAsync(factory, "Copiar");
        var (zones, northId, _) = await ZonesAsync(owner, tenantId);
        var clients = await FormsTestData.CreateManualAsync(factory, tenantId, "Clientes",
            [
                new FormCatalogFieldInput(null, "f1", "zona", "Zona", FormCatalogFieldType.Catalog, zones.Id, false, false, null, null, null,
                    FormCatalogFieldRole.Filter),
                new FormCatalogFieldInput(null, "f2", "nota", "Nota", FormCatalogFieldType.Text, null, false, false, null, null, null),
            ],
            [("C1", "Acme")]);
        var original = await CreateAsync(owner, new
        {
            name = "Visitas",
            prefix = "VIS",
            audience = "Employees",
            submitLabel = "Mandar",
            questions = new object[]
            {
                new
                {
                    type = "Choice", label = "Cliente", required = true, catalogId = clients.Id,
                    presentation = new { title = new[] { "text" }, description = new[] { "field:" + clients.Fields[1].Id.ToString("D") } },
                    recipientFilters = new[] { new { fieldId = clients.Fields[0].Id, mode = "fixed", value = northId.ToString("D") } },
                },
                new { type = "ShortText", label = "Comentario", required = false, maxLength = 80 },
                new { type = "Choice", label = "¿Volvería?", required = true, options = new[] { new { label = "Sí" }, new { label = "No" } } },
            },
            titles = new[] { new { text = "Datos", start = 0 }, new { text = "Cierre", start = 2 } },
        });
        await FormsTestData.PublishWithRecordsAsync(factory, tenantId, original, ownerId, 2, StartUtc, (_, _) => []);
        using (var deactivation = await owner.PostAsync($"{Forms}/{original}/deactivation", content: null, Ct))
        {
            await ReadAsync(deactivation, HttpStatusCode.OK);
        }

        var proposal = await GetAsync(owner, $"{Forms}/{original}/copy-proposal");
        Assert.Equal("Visitas (copia)", proposal.GetProperty("name").GetString());
        Assert.Equal("VIS2", proposal.GetProperty("prefix").GetString());

        using var copied = await FormsTestData.PostIdempotentAsync(owner, $"{Forms}/{original}/copies",
            new { name = "Visitas (copia)", prefix = "VIS2" });
        var copy = await ReadAsync(copied, HttpStatusCode.Created);
        var copyId = copy.GetProperty("id").GetGuid();
        Assert.NotEqual(original, copyId);
        Assert.EndsWith($"{Forms}/{copyId}", copied.Headers.Location!.ToString(), StringComparison.OrdinalIgnoreCase);
        Assert.Equal("Visitas (copia)", copy.GetProperty("name").GetString());
        Assert.Equal("VIS2", copy.GetProperty("prefix").GetString());
        Assert.False(copy.GetProperty("prefixLocked").GetBoolean());
        Assert.False(copy.GetProperty("hasRecords").GetBoolean());
        Assert.Equal(JsonValueKind.Null, copy.GetProperty("deactivated").ValueKind);
        Assert.Equal(JsonValueKind.Null, copy.GetProperty("activeVersion").ValueKind);

        // El borrador, con sus identidades, sus catálogos, su presentación, sus filtros, sus títulos, para quién es y su botón.
        var (source, target) = await ReadInTenantAsync(tenantId, async db =>
            (await db.Set<FormDefinition>().AsNoTracking().SingleAsync(row => row.Id == original, Ct),
                await db.Set<FormDefinition>().AsNoTracking().SingleAsync(row => row.Id == copyId, Ct)));
        Assert.Equal(source.Draft, target.Draft);
        Assert.Equal(source.Audience, target.Audience);
        var draft = target.ReadDraft();
        Assert.Equal(source.ReadDraft().Questions.Select(question => question.FieldId), draft.Questions.Select(question => question.FieldId));
        Assert.Equal(clients.Id, draft.Questions[0].CatalogId);
        Assert.Equal(northId.ToString("D"), Assert.Single(draft.Questions[0].RecipientFilters!).Value);
        Assert.Equal(["Datos", "Cierre"], draft.Titles.Select(title => title.Text));
        Assert.Equal(("Mandar", FormAudience.Employees), (draft.SubmitLabel, draft.Audience));

        // Su fila de estado en cero, sin versiones, publicaciones ni respuestas; el original sigue dado de baja con las suyas.
        var (state, versions, publications, records) = await ReadInTenantAsync(tenantId, async db => (
            await db.Set<FormDefinitionState>().AsNoTracking().SingleAsync(row => row.DefinitionId == copyId, Ct),
            await db.Set<FormVersion>().CountAsync(row => row.DefinitionId == copyId, Ct),
            await db.Set<FormPublication>().CountAsync(row => row.DefinitionId == copyId, Ct),
            await db.Set<FormRecord>().CountAsync(row => row.DefinitionId == copyId, Ct)));
        Assert.Equal((0, (Guid?)null, (DateTime?)null, false), (state.LastRecordNumber, state.ActiveVersionId, state.DeactivatedAtUtc,
            state.IsPrefixLocked));
        Assert.Equal((0, 0, 0), (versions, publications, records));
        var detail = await GetAsync(owner, $"{Forms}/{original}");
        Assert.NotEqual(JsonValueKind.Null, detail.GetProperty("deactivated").ValueKind);
        Assert.True(detail.GetProperty("hasRecords").GetBoolean());
    }

    [Fact]
    public async Task The_proposal_counts_deleted_prefixes_cuts_a_long_name_and_speaks_the_culture_of_the_request()
    {
        var (owner, tenantId, _) = await FormsTestData.BusinessAsync(factory, "Propuesta");
        var visits = await CreateDraftAsync(owner, "Visitas", "VIS");
        var reserved = await CreateDraftAsync(owner, "Visitas viejas", "VIS2");
        await DeleteAsync(owner, reserved);

        var proposal = await GetAsync(owner, $"{Forms}/{visits}/copy-proposal");
        Assert.Equal(("Visitas (copia)", "VIS3"), (proposal.GetProperty("name").GetString(), proposal.GetProperty("prefix").GetString()));

        using (var english = new HttpRequestMessage(HttpMethod.Get, $"{Forms}/{visits}/copy-proposal"))
        {
            english.Headers.AcceptLanguage.ParseAdd("en");
            using var response = await owner.SendAsync(english, Ct);
            Assert.Equal("Visitas (copy)", (await ReadAsync(response, HttpStatusCode.OK)).GetProperty("name").GetString());
        }

        // 80 caracteres con un emoji justo en el corte: no se parte y la propuesta entra en 80, con «…».
        var longName = new string('a', 70) + "😀" + new string('b', 8);
        var survey = await CreateDraftAsync(owner, longName, "ABCDEFGHIJKL");
        var cut = await GetAsync(owner, $"{Forms}/{survey}/copy-proposal");
        Assert.Equal(new string('a', 70) + "… (copia)", cut.GetProperty("name").GetString());
        Assert.Equal("ABCDEFGHIJK2", cut.GetProperty("prefix").GetString());

        var (_, otherTenantId, otherOwnerId) = await FormsTestData.BusinessAsync(factory, "Propuesta ajena");
        var (foreign, _, _) = await FormsTestData.SeedPublishedFormAsync(factory, otherTenantId, otherOwnerId, "Ajeno", "AJE", 0, StartUtc);
        foreach (var missing in new[] { reserved, foreign, Guid.NewGuid() })
        {
            using var response = await owner.GetAsync($"{Forms}/{missing}/copy-proposal", Ct);
            Assert.Equal(FormDefinitionErrors.NotFoundCode, (await ReadAsync(response, HttpStatusCode.NotFound)).GetProperty("code").GetString());
        }

        var reader = await FormsTestData.MemberAsync(factory, tenantId, Permissions.Forms.Read);
        using var forbidden = await reader.GetAsync($"{Forms}/{visits}/copy-proposal", Ct);
        Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);
    }

    [Fact]
    public async Task Copying_checks_the_name_and_the_prefix_and_a_retry_with_the_same_key_returns_the_same_copy()
    {
        var (owner, tenantId, _) = await FormsTestData.BusinessAsync(factory, "Copiar con reglas");
        var visits = await CreateDraftAsync(owner, "Visitas", "VIS");
        await CreateDraftAsync(owner, "Ventas", "VEN");
        var deleted = await CreateDraftAsync(owner, "Viejo", "OLD");
        await DeleteAsync(owner, deleted);

        foreach (var (body, status, code) in new (object Body, HttpStatusCode Status, string Code)[]
        {
            (new { name = "Copia", prefix = "VEN" }, HttpStatusCode.Conflict, FormDefinitionErrors.PrefixTakenCode),
            (new { name = "Copia", prefix = "OLD" }, HttpStatusCode.Conflict, FormDefinitionErrors.PrefixTakenCode),
            (new { name = "Copia", prefix = "VIS" }, HttpStatusCode.Conflict, FormDefinitionErrors.PrefixTakenCode),
            (new { name = "Copia", prefix = "vis2" }, HttpStatusCode.BadRequest, FormDefinitionErrors.PrefixInvalidCode),
            (new { name = "   ", prefix = "VIS2" }, HttpStatusCode.BadRequest, "Validation.Failed"),
            (new { name = "Copia", prefix = (string?)null }, HttpStatusCode.BadRequest, "Validation.Failed"),
            (new { name = new string('x', FormsTextLimits.FormName + 1), prefix = "VIS2" }, HttpStatusCode.BadRequest, "Validation.Failed"),
        })
        {
            using var response = await FormsTestData.PostIdempotentAsync(owner, $"{Forms}/{visits}/copies", body);
            var problem = await ReadAsync(response, status);
            Assert.Equal(code, problem.GetProperty("code").GetString());
        }

        var key = Guid.NewGuid();
        using var first = await FormsTestData.PostIdempotentAsync(owner, $"{Forms}/{visits}/copies", new { name = "Visitas 2", prefix = "VIS2" }, key);
        using var retry = await FormsTestData.PostIdempotentAsync(owner, $"{Forms}/{visits}/copies", new { name = "Visitas 2", prefix = "VIS2" }, key);
        var copyId = (await ReadAsync(first, HttpStatusCode.Created)).GetProperty("id").GetGuid();
        Assert.Equal(copyId, (await ReadAsync(retry, HttpStatusCode.Created)).GetProperty("id").GetGuid());
        Assert.Equal(1, await ReadInTenantAsync(tenantId, db => db.Set<FormDefinition>().CountAsync(row => row.Prefix == "VIS2", Ct)));

        using var again = await FormsTestData.PostIdempotentAsync(owner, $"{Forms}/{visits}/copies", new { name = "Visitas 2", prefix = "VIS2" });
        Assert.Equal(FormDefinitionErrors.PrefixTakenCode, (await ReadAsync(again, HttpStatusCode.Conflict)).GetProperty("code").GetString());

        var (_, otherTenantId, otherOwnerId) = await FormsTestData.BusinessAsync(factory, "Copiar ajeno");
        var (foreign, _, _) = await FormsTestData.SeedPublishedFormAsync(factory, otherTenantId, otherOwnerId, "Ajeno", "AJE", 0, StartUtc);
        foreach (var missing in new[] { deleted, foreign, Guid.NewGuid() })
        {
            using var response = await FormsTestData.PostIdempotentAsync(owner, $"{Forms}/{missing}/copies", new { name = "Copia", prefix = "CPY" });
            Assert.Equal(FormDefinitionErrors.NotFoundCode, (await ReadAsync(response, HttpStatusCode.NotFound)).GetProperty("code").GetString());
        }

        var reader = await FormsTestData.MemberAsync(factory, tenantId, Permissions.Forms.Read, Permissions.Forms.Publish);
        using var forbidden = await FormsTestData.PostIdempotentAsync(reader, $"{Forms}/{visits}/copies", new { name = "Copia", prefix = "CPY" });
        Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);
    }

    [Fact]
    public async Task Two_forms_with_the_same_field_ids_keep_their_sheet_counts_and_dashboard_apart()
    {
        var (owner, tenantId, ownerId) = await FormsTestData.BusinessAsync(factory, "Mismos campos");
        var (zones, northId, southId) = await ZonesAsync(owner, tenantId);
        var original = await CreateAsync(owner, new
        {
            name = "Recorridos",
            prefix = "REC",
            audience = "Employees",
            submitLabel = "Enviar",
            questions = new object[] { new { type = "Choice", label = "Zona", required = true, catalogId = zones.Id } },
        });
        using var copied = await FormsTestData.PostIdempotentAsync(owner, $"{Forms}/{original}/copies", new { name = "Recorridos 2", prefix = "REC2" });
        var copyId = (await ReadAsync(copied, HttpStatusCode.Created)).GetProperty("id").GetGuid();
        var fieldId = (await GetAsync(owner, $"{Forms}/{copyId}")).GetProperty("questions")[0].GetProperty("fieldId").GetGuid();

        await FormsTestData.PublishWithRecordsAsync(factory, tenantId, original, ownerId, 3, StartUtc,
            (recordId, _) => [Zone(recordId, fieldId, zones.Id, northId, "N", "Norte")]);
        await FormsTestData.PublishWithRecordsAsync(factory, tenantId, copyId, ownerId, 2, StartUtc,
            (recordId, _) => [Zone(recordId, fieldId, zones.Id, southId, "S", "Sur")]);

        var list = await GetAsync(owner, $"{Forms}?pageSize=50");
        var counts = list.GetProperty("items").EnumerateArray()
            .ToDictionary(row => row.GetProperty("id").GetGuid(), row => row.GetProperty("recordCount").GetInt32());
        Assert.Equal((3, 2), (counts[original], counts[copyId]));

        foreach (var (formId, total, mine, other) in new[] { (original, 3, "Norte", "Sur"), (copyId, 2, "Sur", "Norte") })
        {
            // La planilla.
            var sheet = await PostAsync(owner, $"{Forms}/{formId}/records/search", new { });
            Assert.Equal(total, sheet.GetProperty("totalCount").GetInt32());
            var values = sheet.GetProperty("items").GetRawText();
            Assert.Contains(mine, values, StringComparison.Ordinal);
            Assert.DoesNotContain(other, values, StringComparison.Ordinal);

            // Los conteos de los filtros.
            var facets = await PostAsync(owner, $"{Forms}/{formId}/records/facets", new { dimensions = new[] { $"field:{fieldId:D}" } });
            Assert.Equal(total, facets.GetProperty("total").GetInt32());
            var options = facets.GetProperty("dimensions").EnumerateArray()
                .SelectMany(dimension => dimension.GetProperty("options").EnumerateArray())
                .Where(option => option.GetProperty("label").GetString() is "Norte" or "Sur")
                .Select(option => (option.GetProperty("label").GetString(), option.GetProperty("count").GetInt32()));
            Assert.Equal([(mine, total)], options);

            // El tablero.
            var dashboard = await PostAsync(owner, $"{Forms}/{formId}/records/dashboard", new { period = "Month" });
            Assert.Equal(total, dashboard.GetProperty("total").GetInt32());
            var card = Assert.Single(dashboard.GetProperty("choices").EnumerateArray());
            Assert.Equal(total, card.GetProperty("answered").GetInt32());
            Assert.Equal([(mine, total)], card.GetProperty("options").EnumerateArray()
                .Select(option => (option.GetProperty("label").GetString(), option.GetProperty("count").GetInt32())));
        }
    }

    [Fact]
    public async Task A_copy_counts_on_its_own_for_ItemInUse_after_its_original_is_deleted()
    {
        var (owner, tenantId, _) = await FormsTestData.BusinessAsync(factory, "Copia en uso");
        var (zones, northId, _) = await ZonesAsync(owner, tenantId);
        var clients = await FormsTestData.CreateManualAsync(factory, tenantId, "Clientes",
            [
                new FormCatalogFieldInput(null, "f1", "zona", "Zona", FormCatalogFieldType.Catalog, zones.Id, false, false, null, null, null,
                    FormCatalogFieldRole.Filter),
            ],
            [("C1", "Acme")]);
        var original = await CreateAsync(owner, new
        {
            name = "Pedidos",
            prefix = "PED",
            audience = "Employees",
            submitLabel = "Enviar",
            questions = new object[]
            {
                new
                {
                    type = "Choice", label = "Cliente", required = true, catalogId = clients.Id,
                    recipientFilters = new[] { new { fieldId = clients.Fields[0].Id, mode = "fixed", value = northId.ToString("D") } },
                },
            },
        });
        using var copied = await FormsTestData.PostIdempotentAsync(owner, $"{Forms}/{original}/copies", new { name = "Pedidos 2", prefix = "PED2" });
        var copyId = (await ReadAsync(copied, HttpStatusCode.Created)).GetProperty("id").GetGuid();
        await DeleteAsync(owner, original);

        // Sin el original, el filtro fijo de la copia sigue frenando el borrado de «Norte».
        using (var held = await DeleteZoneAsync(owner, zones.Id, northId))
        {
            var problem = await ReadAsync(held, HttpStatusCode.Conflict);
            Assert.Equal(FormCatalogErrors.ItemInUseCode, problem.GetProperty("code").GetString());
            Assert.Equal([FormCatalogErrors.UsedByForms], problem.GetProperty("uses").EnumerateArray().Select(use => use.GetString()!));
        }

        await DeleteAsync(owner, copyId);
        using var removed = await DeleteZoneAsync(owner, zones.Id, northId);
        await ReadAsync(removed, HttpStatusCode.OK);
    }

    private static FormRecordValue Zone(Guid recordId, Guid fieldId, Guid catalogId, Guid itemId, string code, string text) =>
        FormRecordValue.ForChoice(recordId, fieldId, FormQuestionType.Choice, 0, itemId, text, catalogId, code);

    private async Task<(FormCatalogResponse Zones, Guid NorthId, Guid SouthId)> ZonesAsync(HttpClient owner, Guid tenantId)
    {
        var zones = await FormsTestData.CreateManualAsync(factory, tenantId, "Zonas", ("N", "Norte"), ("S", "Sur"));
        var items = (await GetAsync(owner, $"{Catalogs}/{zones.Id}/items")).GetProperty("items");
        return (zones, items[0].GetProperty("id").GetGuid(), items[1].GetProperty("id").GetGuid());
    }

    private static async Task<HttpResponseMessage> DeleteZoneAsync(HttpClient owner, Guid zonesId, Guid itemId)
    {
        var zones = await GetAsync(owner, $"{Catalogs}/{zonesId}");
        return await owner.PutAsJsonAsync($"{Catalogs}/{zonesId}", new
        {
            name = zones.GetProperty("name").GetString(),
            isActive = true,
            version = zones.GetProperty("version").GetUInt32(),
            deleteItems = new[] { itemId },
        }, Ct);
    }

    private static Task<Guid> CreateDraftAsync(HttpClient owner, string name, string prefix) => CreateAsync(owner, new
    {
        name,
        prefix,
        audience = "Both",
        submitLabel = "Enviar",
        questions = new object[] { new { type = "ShortText", label = "Nombre", required = false, maxLength = 80 } },
    });

    private static async Task<Guid> CreateAsync(HttpClient owner, object body)
    {
        using var created = await FormsTestData.PostIdempotentAsync(owner, Forms, body);
        return (await ReadAsync(created, HttpStatusCode.Created)).GetProperty("id").GetGuid();
    }

    private static async Task DeleteAsync(HttpClient owner, Guid formId)
    {
        var version = (await GetAsync(owner, $"{Forms}/{formId}")).GetProperty("version").GetUInt32();
        using var deleted = await owner.DeleteAsync($"{Forms}/{formId}?version={version}", Ct);
        Assert.True(deleted.StatusCode == HttpStatusCode.NoContent, await deleted.Content.ReadAsStringAsync(Ct));
    }

    private static async Task<JsonElement> GetAsync(HttpClient client, string url)
    {
        using var response = await client.GetAsync(url, Ct);
        return await ReadAsync(response, HttpStatusCode.OK);
    }

    private static async Task<JsonElement> PostAsync(HttpClient client, string url, object body)
    {
        using var response = await client.PostAsJsonAsync(url, body, Ct);
        return await ReadAsync(response, HttpStatusCode.OK);
    }

    private static async Task<JsonElement> ReadAsync(HttpResponseMessage response, HttpStatusCode expected)
    {
        var text = await response.Content.ReadAsStringAsync(Ct);
        Assert.True(response.StatusCode == expected, $"{(int)response.StatusCode} {text}");
        if (text.Length == 0) return default;
        using var document = JsonDocument.Parse(text);
        return document.RootElement.Clone();
    }

    private async Task<T> ReadInTenantAsync<T>(Guid tenantId, Func<ApplicationDbContext, Task<T>> read)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        using var tenant = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(tenantId);
        return await read(scope.ServiceProvider.GetRequiredService<ApplicationDbContext>());
    }
}
