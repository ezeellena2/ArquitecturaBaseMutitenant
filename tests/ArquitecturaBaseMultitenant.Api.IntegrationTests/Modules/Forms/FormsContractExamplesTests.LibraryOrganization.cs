using System.Net;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Domain.Forms;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Forms;

public sealed partial class FormsContractExamplesTests
{
    private async Task RecordLibraryOrganizationExamplesAsync()
    {
        const string templatesPath = FormsTestData.Forms + "/templates";
        const string categoriesPath = FormsTestData.Forms + "/template-categories";
        const string detailPath = templatesPath + "/{id}";
        // La biblioteca es de toda la plataforma: en la base compartida, la posición de la categoría y la búsqueda por nombre
        // dependen de qué otras clases corrieron antes en esa parte del CI, y el ejemplo grabado cambiaba (13/12).
        await using var isolated = new ApiFactory { BackgroundJobs = false };
        await isolated.InitializeAsync();
        var fixtures = await FormsTestData.BusinessAsync(isolated, "Biblioteca de la organización");
        using var owner = fixtures.Client;
        var templates = await FormTemplateLibraryVisibilityTests.SeedTemplatesAsync(isolated);
        await RecordAsync("Plantillas publicadas de una categoría", templatesPath,
            $"{templatesPath}?categoryId={templates.Published.CategoryId:D}", HttpStatusCode.OK);
        var invalidPage = await RecordAsync("Biblioteca con página fuera de rango", templatesPath, templatesPath + "?page=0", HttpStatusCode.BadRequest);
        AssertContractCode(invalidPage, "Validation.Failed");
        await RecordAsync("Categorías de la biblioteca publicadas", categoriesPath, categoriesPath + "?search=Inventario%20E22", HttpStatusCode.OK);
        var invalidSize = await RecordAsync("Categorías de la biblioteca con tamaño fuera de rango", categoriesPath,
            categoriesPath + "?pageSize=1", HttpStatusCode.BadRequest);
        AssertContractCode(invalidSize, "Validation.Failed");
        await RecordAsync("Versión publicada de una plantilla", detailPath, $"{templatesPath}/{templates.Published.Id:D}", HttpStatusCode.OK);
        var unavailable = await RecordAsync("Plantilla retirada de la biblioteca", detailPath,
            $"{templatesPath}/{templates.Retired.Id:D}", HttpStatusCode.NotFound);
        AssertContractCode(unavailable, FormTemplateErrors.NotFound.Code);

        async Task<JsonElement> RecordAsync(string name, string path, string url, HttpStatusCode expected)
        {
            using var response = await owner.GetAsync(url, Ct);
            var body = await _recorder.RecordAsync(name, "GET", path, response, Ct);
            Assert.True(response.StatusCode == expected, body.GetRawText());
            return body;
        }
    }
}
