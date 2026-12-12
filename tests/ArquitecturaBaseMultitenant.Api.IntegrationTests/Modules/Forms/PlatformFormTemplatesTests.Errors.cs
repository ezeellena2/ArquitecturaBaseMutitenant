using System.Net.Http.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Forms;

public sealed partial class PlatformFormTemplatesTests
{
    private const string MissingTemplate = "Forms.Template.NotFound";
    private const string MissingCategory = "Forms.TemplateCategory.NotFound";
    private const string MissingReason = "Forms.Template.ReasonRequired";
    private const string Validation = "Validation.Failed";
    private const string Conflict = "General.ConcurrencyConflict";

    private static async Task RecordTemplateErrorsAsync(HttpClient client, ContractExampleRecorder examples, string path,
        Guid categoryId, uint initialVersion, Guid draftId, uint draftVersion)
    {
        var missing = Guid.NewGuid();
        var missingPath = $"{Templates}/{missing}";
        var validDraft = Draft([new { fieldId = Guid.NewGuid(), type = "ShortText", label = "Observación", required = true }]);
        await ErrorAsync(client, examples, HttpMethod.Get, Templates, Templates + "?sort=inexistente", Validation);
        await ErrorAsync(client, examples, HttpMethod.Get, Templates + "/filter-counts",
            Templates + "/filter-counts?search=" + new string('o', 101), Validation);
        await ErrorAsync(client, examples, HttpMethod.Post, Templates, Templates, Validation, new { name = "", categoryId });
        await ErrorAsync(client, examples, HttpMethod.Post, Templates, Templates, MissingCategory, new { name = "Patrón", categoryId = missing });
        await ErrorAsync(client, examples, HttpMethod.Get, Template, missingPath, MissingTemplate);
        await ErrorAsync(client, examples, HttpMethod.Get, Template + "/versions", missingPath + "/versions", MissingTemplate);
        await ErrorAsync(client, examples, HttpMethod.Get, Template + "/versions", path + "/versions?limit=0", Validation);
        await ErrorAsync(client, examples, HttpMethod.Put, Template + "/draft", missingPath + "/draft", MissingTemplate,
            new { categoryId, version = initialVersion, draft = validDraft });
        await ErrorAsync(client, examples, HttpMethod.Put, Template + "/draft", $"{Templates}/{draftId}/draft", MissingCategory,
            new { categoryId = missing, version = draftVersion, draft = validDraft });
        await ErrorAsync(client, examples, HttpMethod.Put, Template + "/draft", path + "/draft", Validation,
            new { categoryId, version = 0, draft = validDraft });
        await ErrorAsync(client, examples, HttpMethod.Put, Template + "/draft", path + "/draft", "Forms.Template.Invalid",
            new { categoryId, version = initialVersion, draft = Draft([], format: 2) });
        await ErrorAsync(client, examples, HttpMethod.Put, Template + "/draft", path + "/draft", Conflict,
            new { categoryId, version = initialVersion, draft = validDraft });
        await ErrorAsync(client, examples, HttpMethod.Post, Template + "/publication-checks", missingPath + "/publication-checks",
            MissingTemplate, new { });

        foreach (var action in new[] { "/publish", "/retire" })
        {
            await ErrorAsync(client, examples, HttpMethod.Post, Template + action, missingPath + action, MissingTemplate,
                new { version = initialVersion, reason = "Corregir" });
            await ErrorAsync(client, examples, HttpMethod.Post, Template + action, path + action, MissingReason,
                new { version = initialVersion });
            await ErrorAsync(client, examples, HttpMethod.Post, Template + action, path + action, Validation,
                new { version = 0, reason = "Corregir" });
            await ErrorAsync(client, examples, HttpMethod.Post, Template + action, path + action, Conflict,
                new { version = initialVersion, reason = "Corregir" });
        }
        await ErrorAsync(client, examples, HttpMethod.Post, Template + "/retire", $"{Templates}/{draftId}/retire",
            "Forms.Template.NotPublished", new { version = draftVersion, reason = "Abandonar el borrador" });
    }

    private static async Task RecordCategoryErrorsAsync(HttpClient client, ContractExampleRecorder examples,
        Guid category, uint staleVersion)
    {
        var missing = Guid.NewGuid();
        await ErrorAsync(client, examples, HttpMethod.Get, Categories, Categories + "?page=0", Validation);
        await ErrorAsync(client, examples, HttpMethod.Post, Categories, Categories, Validation, new { name = "", reason = "Ejemplo" });
        (HttpMethod Method, string Action)[] writes = [(HttpMethod.Put, ""), (HttpMethod.Post, "/move"), (HttpMethod.Delete, "")];
        foreach (var (method, action) in writes)
        {
            var route = Category + action;
            var current = $"{Categories}/{category}{action}";
            await ErrorAsync(client, examples, method, route, $"{Categories}/{missing}{action}", MissingCategory,
                new { name = "Logística", direction = "Down", version = staleVersion, reason = "Actualizar" });
            await ErrorAsync(client, examples, method, route, current, MissingReason,
                new { name = "Logística", direction = "Down", version = staleVersion });
            await ErrorAsync(client, examples, method, route, current, Validation,
                new { name = "Logística", direction = "Down", version = 0, reason = "Actualizar" });
            await ErrorAsync(client, examples, method, route, current, Conflict,
                new { name = "Logística", direction = "Down", version = staleVersion, reason = "Actualizar" });
        }
    }

    private static async Task ErrorAsync(HttpClient client, ContractExampleRecorder examples, HttpMethod method, string route,
        string path, string code, object? payload = null)
    {
        using var request = new HttpRequestMessage(method, path);
        if (payload is not null) request.Content = JsonContent.Create(payload);
        if (method == HttpMethod.Post) request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString("D"));
        using var response = await client.SendAsync(request, Ct);
        var body = await examples.RecordAsync($"Error {code} en {method} {route}", method.Method, route, response, Ct);
        Assert.False(response.IsSuccessStatusCode);
        Assert.Equal(code, body.GetProperty("code").GetString());
    }
}
