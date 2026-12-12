using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Domain.Authorization;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Forms;

public sealed class FormTemplatePublishedCategoryTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private const string PlatformTemplates = "/api/platform/forms/templates";
    private const string PlatformCategories = "/api/platform/forms/template-categories";
    private const string Library = "/api/organization/forms/templates";
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Draft_category_is_private_and_the_previous_category_stays_in_use_until_publication()
    {
        using var platform = FormsTestData.Client(factory);
        var account = await AccountJourney.RegisterAsync(factory, platform, Ct);
        await PlatformOperators.GrantAsync(factory.Services, account.UserId, [PlatformPermissions.Forms.ManageTemplates], Ct);
        await AccountJourney.AuthorizeAsync(platform, "platform", Ct);
        var (business, _, _) = await FormsTestData.BusinessAsync(factory, "Organización lectora de categorías publicadas");
        using var organization = business;
        var previous = await CreateCategoryAsync(platform, "Local anterior");
        var replacement = await CreateCategoryAsync(platform, "Local nuevo");
        var previousId = previous.GetProperty("id").GetGuid();
        var replacementId = replacement.GetProperty("id").GetGuid();
        const string name = "Registro de visita";
        using var created = await PlatformJourney.PostAsync(platform, PlatformTemplates, new { name, categoryId = previousId }, Ct);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var template = await created.Content.ReadFromJsonAsync<JsonElement>(Ct);
        var templateId = template.GetProperty("id").GetGuid();
        var path = $"{PlatformTemplates}/{templateId:D}";
        var draft = new
        {
            format = 1,
            name,
            suggestedPrefix = "VIS",
            submitLabel = "Enviar",
            audience = "Employees",
            questions = new[] { new { fieldId = Guid.NewGuid(), type = "ShortText", label = "Comentario", required = true } },
            catalogs = Array.Empty<object>(),
            titles = Array.Empty<object>(),
            rules = Array.Empty<object>(),
        };

        var saved = await SaveAsync(platform, path, previousId, template.GetProperty("version").GetUInt32(), draft);
        var first = await PublishAsync(platform, path, saved);
        Assert.Equal(1, first.GetProperty("versionNumber").GetInt32());
        saved = await SaveAsync(platform, path, replacementId, first.GetProperty("version").GetUInt32(), draft);

        var editor = await platform.GetFromJsonAsync<JsonElement>(path, Ct);
        Assert.True(editor.GetProperty("hasUnpublishedChanges").GetBoolean());
        Assert.Equal(replacementId, editor.GetProperty("category").GetProperty("id").GetGuid());
        var detail = await organization.GetFromJsonAsync<JsonElement>($"{Library}/{templateId:D}", Ct);
        Assert.Equal(previousId, detail.GetProperty("category").GetProperty("id").GetGuid());
        var oldGroup = await organization.GetFromJsonAsync<JsonElement>($"{Library}?categoryId={previousId:D}", Ct);
        Assert.Equal(templateId, Assert.Single(oldGroup.GetProperty("items").EnumerateArray()).GetProperty("id").GetGuid());
        var newGroup = await organization.GetFromJsonAsync<JsonElement>($"{Library}?categoryId={replacementId:D}", Ct);
        Assert.Empty(newGroup.GetProperty("items").EnumerateArray());

        var categories = await platform.GetFromJsonAsync<JsonElement>($"{PlatformCategories}?search=Local", Ct);
        var originalCategory = Assert.Single(categories.GetProperty("items").EnumerateArray(), item => item.GetProperty("id").GetGuid() == previousId);
        Assert.Equal(1, originalCategory.GetProperty("templateCount").GetInt32());
        using var blocked = await DeleteCategoryAsync(platform, previous);
        Assert.Equal(HttpStatusCode.Conflict, blocked.StatusCode);
        Assert.Equal("Forms.TemplateCategory.InUse", (await blocked.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("code").GetString());

        var second = await PublishAsync(platform, path, saved);
        Assert.Equal(2, second.GetProperty("versionNumber").GetInt32());
        detail = await organization.GetFromJsonAsync<JsonElement>($"{Library}/{templateId:D}", Ct);
        Assert.Equal(replacementId, detail.GetProperty("category").GetProperty("id").GetGuid());
        using var deleted = await DeleteCategoryAsync(platform, previous);
        Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);
    }

    private static async Task<JsonElement> CreateCategoryAsync(HttpClient client, string name)
    {
        using var response = await PlatformJourney.PostAsync(client, PlatformCategories, new { name, reason = "Categoría de prueba" }, Ct);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
    }

    private static async Task<uint> SaveAsync(HttpClient client, string path, Guid categoryId, uint version, object draft)
    {
        using var response = await client.PutAsJsonAsync(path + "/draft", new { categoryId, version, draft }, Ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("version").GetUInt32();
    }

    private static async Task<JsonElement> PublishAsync(HttpClient client, string path, uint version)
    {
        using var response = await PlatformJourney.PostAsync(client, path + "/publish", new { version, reason = "Publicar la asignación" }, Ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
    }

    private static async Task<HttpResponseMessage> DeleteCategoryAsync(HttpClient client, JsonElement category)
    {
        var id = category.GetProperty("id").GetGuid();
        var version = category.GetProperty("version").GetUInt32();
        using var request = new HttpRequestMessage(HttpMethod.Delete, $"{PlatformCategories}/{id:D}")
        {
            Content = JsonContent.Create(new { version, reason = "Borrar categoría anterior" }),
        };
        return await client.SendAsync(request, Ct);
    }
}
