using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Users;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Forms;

public sealed partial class FormDocumentRecordTests
{
    [Fact]
    public async Task Document_recording_returns_public_validation_errors_for_multipart_answers()
    {
        var contract = new ContractExampleRecorder("forms-document-multipart-errors.json");
        using var host = Factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            services.RemoveAll<IStructuredInboxAccess>().AddSingleton<IStructuredInboxAccess>(new InboxAccess())));
        var (browser, tenantId, reviewer) = await FormsTestData.BusinessAsync(Factory, host, "Errores de carga de documentos");
        using var client = browser;
        var form = await SeedFormAsync(tenantId, reviewer, includeLocation: true);
        var document = await SeedDocumentAsync(tenantId, reviewer, form, 'f', "Acta revisada", null);
        var detail = await client.GetFromJsonAsync<JsonElement>($"{FormsTestData.Forms}/{form.DefinitionId:D}", Ct);
        var location = Assert.Single(detail.GetProperty("questions").EnumerateArray(), question => question.GetProperty("type").GetString() == "Location")
            .GetProperty("fieldId").GetGuid();

        await RecordMultipartDocumentErrorAsync(contract, client, document, "No se puede pasar el documento con una respuesta repetida",
            [new { fieldId = form.FieldId, value = "Primera" }, new { fieldId = form.FieldId, value = "Segunda" }], FormEntryErrors.AnswersInvalid.Code);
        await RecordMultipartDocumentErrorAsync(contract, client, document, "La ubicación corregida del documento queda fuera del rango",
            [new { fieldId = form.FieldId, value = "Acta revisada" }, new { fieldId = location, value = new { latitude = 90.01m, longitude = -58m } }],
            FormRecordErrors.LocationInvalidCode);
        await RecordMultipartDocumentErrorAsync(contract, client, document, "El correo corregido del documento no tiene formato de correo",
            [new { fieldId = form.FieldId, value = "Acta revisada" }, new { fieldId = form.EmailFieldId, value = "sin arroba" }], EmailErrors.InvalidCode);
        contract.Publish();
    }

    private static async Task RecordMultipartDocumentErrorAsync(ContractExampleRecorder contract, HttpClient client, FormDocument document,
        string name, object[] answers, string code)
    {
        using var content = new MultipartFormDataContent
        {
            { new StringContent(document.Version.ToString(CultureInfo.InvariantCulture)), "version" },
            { new StringContent(JsonSerializer.Serialize(answers, Json)), "answers" },
        };
        using var request = new HttpRequestMessage(HttpMethod.Post, Route(document)) { Content = content };
        request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString("D"));
        using var response = await client.SendAsync(request, Ct);
        await CaptureDocumentResultAsync(contract, name, "POST", DocumentRecord, response, HttpStatusCode.BadRequest, code);
    }
}
