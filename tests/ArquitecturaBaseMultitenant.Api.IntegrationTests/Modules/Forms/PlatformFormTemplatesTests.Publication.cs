using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Forms;

public sealed partial class PlatformFormTemplatesTests
{
    private static async Task RecordTemplatesAsync(HttpClient client, ContractExampleRecorder examples, PlatformFormTemplateCategoryResponse category)
    {
        using var create = await PlatformJourney.PostAsync(client, Templates, new { name = "Visita a cliente", categoryId = category.Id }, Ct);
        Assert.Equal(HttpStatusCode.Created, create.StatusCode);
        var created = await examples.RecordAsync("Crear plantilla", "POST", Templates, create, Ct);
        var id = created.GetProperty("id").GetGuid();
        var version = created.GetProperty("version").GetUInt32();
        var initialVersion = version;
        var path = $"{Templates}/{id}";

        using var inUseRequest = new HttpRequestMessage(HttpMethod.Delete, $"{Categories}/{category.Id}")
        {
            Content = JsonContent.Create(new { category.Version, reason = "Borrar en uso" }),
        };
        using var inUse = await client.SendAsync(inUseRequest, Ct);
        var problem = await examples.RecordAsync("Intentar borrar una categoría en uso", "DELETE", Category, inUse, Ct);
        Assert.Equal(HttpStatusCode.Conflict, inUse.StatusCode);
        Assert.Equal("Forms.TemplateCategory.InUse", problem.GetProperty("code").GetString());

        var incomplete = await PostAsync(client, examples, path, "/publish", new { version, reason = "Faltan datos" },
            "Publicar sin completar", HttpStatusCode.BadRequest);
        Assert.Equal("Forms.Template.Incomplete", incomplete.GetProperty("code").GetString());
        version = await SaveAsync(client, examples, path, category.Id, version,
            Draft([new { fieldId = Guid.NewGuid(), type = "ShortText", label = "Dirección", required = true }],
                [new { @event = "Received", conditions = Array.Empty<object>(), actions = Array.Empty<object>() }]),
            "Guardar una regla incompleta");
        var invalidRule = await PostAsync(client, examples, path, "/publish", new { version, reason = "Revisar regla" },
            "Publicar una regla sin acciones", HttpStatusCode.BadRequest);
        Assert.Equal("Forms.Template.Invalid", invalidRule.GetProperty("code").GetString());

        var location = Guid.NewGuid();
        var secondLocation = Guid.NewGuid();
        version = await SaveAsync(client, examples, path, category.Id, version, Draft([
            new { fieldId = location, type = "Location", label = "Origen", required = true },
            new { fieldId = secondLocation, type = "Location", label = "Destino", required = true },
        ]), "Guardar borrador con dos ubicaciones");
        var invalid = await PostAsync(client, examples, path, "/publication-checks", new { }, "Comprobar dos ubicaciones", HttpStatusCode.OK);
        Assert.False(invalid.GetProperty("canPublish").GetBoolean());
        Assert.Contains(invalid.GetProperty("issues").EnumerateArray(), issue =>
            issue.TryGetProperty("whatsApp", out var whatsapp) && whatsapp.GetBoolean() &&
            issue.GetProperty("path").GetString() == "questions.1" && issue.GetProperty("fieldId").TryGetGuid(out var field) && field == secondLocation);
        await PostAsync(client, examples, path, "/publish", new { version, reason = "No es compatible" },
            "Rechazar publicación por el canal", HttpStatusCode.BadRequest);

        var fieldId = Guid.NewGuid();
        version = await SaveAsync(client, examples, path, category.Id, version,
            Draft([new { fieldId, type = "ShortText", label = "Dirección", required = true }]), "Guardar borrador");
        var ready = await PostAsync(client, examples, path, "/publication-checks", new { }, "Comprobación lista", HttpStatusCode.OK);
        Assert.True(ready.GetProperty("canPublish").GetBoolean());
        Assert.Equal(1, ready.GetProperty("nextVersionNumber").GetInt32());
        Assert.Contains(ready.GetProperty("changes").EnumerateArray(), change =>
            change.GetProperty("kind").GetString() == "added" && change.GetProperty("ref").GetGuid() == fieldId);

        var first = await PostAsync(client, examples, path, "/publish", new { version, reason = "Publicar visita" },
            "Publicar la primera versión", HttpStatusCode.OK);
        Assert.Equal(1, first.GetProperty("versionNumber").GetInt32());
        version = first.GetProperty("version").GetUInt32();
        var detail = await GetAsync(client, examples, Template, path, "Ver plantilla publicada");
        Assert.Equal(fieldId, detail.GetProperty("draft").GetProperty("questions")[0].GetProperty("fieldId").GetGuid());

        await PostAsync(client, examples, path, "/publish", new { version, reason = "Sin cambios" },
            "Publicación sin cambios", HttpStatusCode.Conflict);
        var retired = await PostAsync(client, examples, path, "/retire", new { version, reason = "Revisar preguntas" }, "Retirar", HttpStatusCode.OK);
        version = retired.GetProperty("version").GetUInt32();
        var reactivated = await PostAsync(client, examples, path, "/publish", new { version, reason = "Reactivar la visita" },
            "Volver a publicar sin cambiar la versión", HttpStatusCode.OK);
        Assert.Equal(1, reactivated.GetProperty("versionNumber").GetInt32());
        var latest = await GetAsync(client, examples, Template, path, "Ver plantilla reactivada con la fecha de la última publicación");
        var sealedAtUtc = detail.GetProperty("publishedVersion").GetProperty("publishedAtUtc").GetDateTime();
        Assert.Equal(sealedAtUtc, latest.GetProperty("publishedVersion").GetProperty("publishedAtUtc").GetDateTime());
        Assert.True(latest.GetProperty("lastPublishedAtUtc").GetDateTime() > sealedAtUtc);

        version = await SaveAsync(client, examples, path, category.Id, reactivated.GetProperty("version").GetUInt32(),
            Draft([new { fieldId, type = "ShortText", label = "Domicilio visitado", required = true }]), "Guardar cambio de etiqueta");
        var checkedAgain = await PostAsync(client, examples, path, "/publication-checks", new { }, "Comprobar cambio", HttpStatusCode.OK);
        Assert.Contains(checkedAgain.GetProperty("changes").EnumerateArray(), change =>
            change.GetProperty("kind").GetString() == "changed" && change.GetProperty("ref").GetGuid() == fieldId);
        var second = await PostAsync(client, examples, path, "/publish", new { version, reason = "Actualizar etiqueta" },
            "Publicar segunda versión", HttpStatusCode.OK);
        Assert.Equal(2, second.GetProperty("versionNumber").GetInt32());

        var page = await GetAsync(client, examples, Template + "/versions", path + "/versions?limit=1", "Primera página de versiones");
        Assert.Equal(2, page.GetProperty("items")[0].GetProperty("number").GetInt32());
        var next = await GetAsync(client, examples, Template + "/versions",
            path + "/versions?limit=1&after=" + page.GetProperty("nextCursor").GetString(), "Segunda página de versiones");
        Assert.Equal(1, next.GetProperty("items")[0].GetProperty("number").GetInt32());

        using var another = await PlatformJourney.PostAsync(client, Templates, new { name = "Control de vehículo", categoryId = category.Id }, Ct);
        Assert.Equal(HttpStatusCode.Created, another.StatusCode);
        var other = await another.Content.ReadFromJsonAsync<JsonElement>(Ct);
        var secondId = other.GetProperty("id").GetGuid();
        var draftVersion = other.GetProperty("version").GetUInt32();
        foreach (var sort in new[] { "name", "category", "state", "usedByCount", "lastPublishedAtUtc", "-lastPublishedAtUtc" })
        {
            var listed = await GetAsync(client, examples, Templates, Templates + "?sort=" + sort, "Listar plantillas por " + sort);
            var items = listed.GetProperty("items");
            Assert.Equal(2, items.GetArrayLength());
            if (sort.EndsWith("lastPublishedAtUtc", StringComparison.Ordinal))
                Assert.Equal(secondId, items[1].GetProperty("id").GetGuid());
        }
        var counts = await GetAsync(client, examples, Templates + "/filter-counts", Templates + "/filter-counts", "Contar plantillas por estado");
        Assert.Equal(1, counts.GetProperty("draft").GetInt32());
        Assert.Equal(1, counts.GetProperty("published").GetInt32());
        await RecordTemplateErrorsAsync(client, examples, path, category.Id, initialVersion, secondId, draftVersion);
    }

    private static object Draft(object[] questions, object[]? rules = null, int format = 1) => new
    {
        format,
        name = "Visita a cliente",
        description = "Registra datos de una visita",
        suggestedPrefix = "VIS",
        submitLabel = "Cargar visita",
        audience = "Employees",
        questions,
        titles = Array.Empty<object>(),
        catalogs = Array.Empty<object>(),
        rules = rules ?? [],
    };

    private static async Task<uint> SaveAsync(HttpClient client, ContractExampleRecorder examples, string path, Guid categoryId,
        uint version, object draft, string label)
    {
        using var response = await client.PutAsJsonAsync(path + "/draft", new { categoryId, version, draft }, Ct);
        var data = await examples.RecordAsync(label, "PUT", Template + "/draft", response, Ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return data.GetProperty("version").GetUInt32();
    }

    private static async Task<JsonElement> PostAsync(HttpClient client, ContractExampleRecorder examples, string path,
        string action, object payload, string label, HttpStatusCode expected)
    {
        using var response = await PlatformJourney.PostAsync(client, path + action, payload, Ct);
        var data = await examples.RecordAsync(label, "POST", Template + action, response, Ct);
        Assert.Equal(expected, response.StatusCode);
        return data;
    }

    private static async Task<JsonElement> GetAsync(HttpClient client, ContractExampleRecorder examples, string route, string path, string label)
    {
        using var response = await client.GetAsync(path, Ct);
        var data = await examples.RecordAsync(label, "GET", route, response, Ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return data;
    }
}
