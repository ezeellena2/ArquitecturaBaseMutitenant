using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Files;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Files;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Forms;

public sealed partial class FormsContractExamplesTests
{
    private const string OrganizationFileSettings = FormsTestData.Forms + "/settings";
    private const string PlatformFileSettings = "/api/platform/forms/settings";
    private const string FormFilePath = FormsTestData.Forms + "/{id}/records/{recordId}/files/{fileId}";

    private async Task RecordFormFileSettingsAsync(WebApplicationFactory<Program> host, Guid tenantId)
    {
        using var platform = await FormFileSettingsTests.OperatorAsync(host, PlatformPermissions.Settings.Manage);
        using var platformReader = await FormFileSettingsTests.OperatorAsync(host, PlatformPermissions.Settings.Read);
        using var reader = await FormsTestData.MemberAsync(factory, tenantId, Permissions.Forms.Read);
        using var anonymous = FormsTestData.Client(factory);

        var organizationDefault = await RecordFileGetAsync(reader, "Tope de la organización sin cambios", OrganizationFileSettings);
        var platformDefault = await RecordFileGetAsync(platform, "Tope de Plataforma sin cambios", PlatformFileSettings);
        Assert.Equal(0u, organizationDefault.GetProperty("version").GetUInt32());
        Assert.Equal(0u, platformDefault.GetProperty("version").GetUInt32());

        await RecordFilePutAsync(reader, "Guardar el tope sin permiso de edición de Formularios", OrganizationFileSettings,
            new { maxFileMiB = 18, version = 0u }, HttpStatusCode.Forbidden, "Http.Forbidden");
        await RecordFileGetAsync(platformReader, "Leer el tope de Plataforma sin su permiso de administración", PlatformFileSettings,
            HttpStatusCode.Forbidden, "Http.Forbidden");
        await RecordFileGetAsync(anonymous, "Leer la configuración de Formularios sin ingresar", OrganizationFileSettings,
            HttpStatusCode.Unauthorized, "Http.Unauthorized");

        await RecordFilePutAsync(_client, "Cambiar el tope de la organización", OrganizationFileSettings,
            new { maxFileMiB = 18, version = 0u }, HttpStatusCode.OK);
        await RecordFilePutAsync(platform, "Bajar el tope de Plataforma", PlatformFileSettings,
            new { maxFileMiB = 7, version = 0u }, HttpStatusCode.OK);

        var organization = await RecordFileGetAsync(reader, "Preferencia de la organización por encima del nuevo máximo", OrganizationFileSettings);
        var platformSettings = await RecordFileGetAsync(platform, "Nuevo tope de Plataforma", PlatformFileSettings);
        Assert.Equal(18, organization.GetProperty("maxFileMiB").GetInt32());
        Assert.Equal(7, organization.GetProperty("platformMaxFileMiB").GetInt32());
        Assert.Equal(7, platformSettings.GetProperty("maxFileMiB").GetInt32());

        await RecordFilePutAsync(_client, "Guardar la configuración de la organización sin tamaño", OrganizationFileSettings,
            new { version = organization.GetProperty("version").GetUInt32() }, HttpStatusCode.BadRequest, "Validation.Failed");
        await RecordFilePutAsync(platform, "Guardar la configuración de Plataforma sin versión", PlatformFileSettings,
            new { maxFileMiB = 8 }, HttpStatusCode.BadRequest, "Validation.Failed");
        await RecordFilePutAsync(_client, "Guardar la configuración de la organización con una versión vieja", OrganizationFileSettings,
            new { maxFileMiB = 6, version = 0u }, HttpStatusCode.Conflict, "General.ConcurrencyConflict");
        await RecordFilePutAsync(platform, "Guardar la configuración de Plataforma con una versión vieja", PlatformFileSettings,
            new { maxFileMiB = 8, version = 0u }, HttpStatusCode.Conflict, "General.ConcurrencyConflict");

        var aboveOrganizationLimit = await RecordFilePutAsync(_client, "Guardar por encima del tope efectivo de Formularios",
            OrganizationFileSettings, new { maxFileMiB = 8, version = organization.GetProperty("version").GetUInt32() },
            HttpStatusCode.BadRequest, FormSettingsErrors.InvalidCode, "es-AR");
        Assert.Equal("Elegí un tamaño entre 1 y 7 MB.",
            aboveOrganizationLimit.GetProperty("errors").GetProperty("maxFileMiB")[0].GetString());
        var abovePlatformLimit = await RecordFilePutAsync(platform, "Guardar por encima del máximo de Plataforma",
            PlatformFileSettings, new { maxFileMiB = 26, version = platformSettings.GetProperty("version").GetUInt32() },
            HttpStatusCode.BadRequest, FormSettingsErrors.InvalidCode, "en");
        Assert.Equal("Choose a size between 1 and 25 MB.",
            abovePlatformLimit.GetProperty("errors").GetProperty("maxFileMiB")[0].GetString());

        await AssertProfileOmitsFormFilesAsync(platform);
        using var consumer = FormsTestData.Client(factory);
        await AccountJourney.RegisterAsync(factory, consumer, Ct);
        await AccountJourney.AuthorizeAsync(consumer, "consumer", Ct);
        await AssertProfileOmitsFormFilesAsync(consumer);
    }

    private async Task<Guid> RecordFormFileChecksAsync(IServiceProvider services, Guid tenantId, FormPublicationsTests.SwitchingFileStorage storage)
    {
        var photo = new { type = "Photo", label = "Foto de la entrada", required = true, photoSource = "CameraOnly", minFiles = 1, maxFiles = 6 };
        var document = new { type = "Document", label = "Remito", required = false, minFiles = 0, maxFiles = 5 };
        var draft = await PostAsync("Guardar borrador con foto y documento", FormsTestData.Forms, FormsTestData.Forms,
            new { name = "Recepción con adjuntos", audience = "Both", submitLabel = "Enviar", questions = new object[] { photo, document } },
            idempotent: true);
        var fields = draft.GetProperty("questions").EnumerateArray().ToArray();
        Assert.Equal("CameraOnly", fields[0].GetProperty("photoSource").GetString());
        Assert.Equal("Document", fields[1].GetProperty("type").GetString());
        await RecordFilePublicationRejectionAsync(services, tenantId, draft.GetProperty("id").GetGuid(),
            "por pedir más de diez archivos", HttpStatusCode.BadRequest, FormDraftErrors.TooManyFilesCode);

        var photoForm = await CreateSilentFormAsync("Planilla con foto", photo);
        storage.IsConfigured = false;
        try
        {
            await RecordFilePublicationRejectionAsync(services, tenantId, photoForm, "sin almacenamiento",
                HttpStatusCode.ServiceUnavailable, FormPublicationErrors.FilesUnavailableCode);
        }
        finally
        {
            storage.IsConfigured = true;
        }

        return photoForm;
    }

    private async Task RecordFormFileRecordAsync(IServiceProvider services, FormPublicationsTests.FakeFormChannel channel,
        ControllableClock clock, Guid tenantId, Guid ownerId, Guid formId)
    {
        const string FormPath = FormsTestData.Forms + "/{id}";
        const string RecordsPath = FormPath + "/records";
        var formUrl = $"{FormsTestData.Forms}/{formId}";
        channel.ConnectedNumber = true;
        channel.NextCheck = _ => StructuredFormCheck.Valid;
        channel.NextPublish = _ => new StructuredPublicationResult(
            StructuredPublicationState.Published, RequiresReview: false, FlowName: "Planilla con foto", ErrorCode: null, Issues: []);
        var check = await PostEmptyAsync(null, FormPath + "/publication-checks", formUrl + "/publication-checks");
        var publicationId = await StartSilentPublicationAsync(formId, check.GetProperty("contentHash").GetString()!);
        await services.GetRequiredService<IFormPublicationRunner>().RunAsync(publicationId, Ct);
        var form = await _client.GetFromJsonAsync<JsonElement>(formUrl, Ct);
        var fieldId = Assert.Single(form.GetProperty("questions").EnumerateArray()).GetProperty("fieldId").GetGuid();
        var versionId = form.GetProperty("activeVersion").GetProperty("id").GetGuid();
        var file = await IntakeFormContractPhotoAsync(services, tenantId);
        var recordId = await CaptureAsync(services, clock, tenantId, formId, versionId, StructuredRecipient.Member(ownerId),
            FirstRecordUtc, [], [new StructuredCapturedFile(fieldId, 0, file)]);
        var recordsUrl = formUrl + "/records";
        var columns = await GetAsync("Columnas con pregunta de foto", RecordsPath + "/columns", recordsUrl + "/columns");
        Assert.False(Assert.Single(columns.GetProperty("columns").EnumerateArray()).GetProperty("sortable").GetBoolean());
        await PostAsync("Planilla con una respuesta que tiene foto", RecordsPath + "/search", recordsUrl + "/search", new { });
        var detail = await GetAsync("Respuesta con foto", RecordsPath + "/{recordId}", $"{recordsUrl}/{recordId}");
        var value = detail.GetProperty("values").GetProperty(fieldId.ToString("D"));
        Assert.Equal("files", value.GetProperty("kind").GetString());
        var actualFile = Assert.Single(value.GetProperty("files").EnumerateArray());
        Assert.Equal("entrada.png", actualFile.GetProperty("name").GetString());
        Assert.True(actualFile.GetProperty("hasThumbnail").GetBoolean());
        var lifecycle = await GetAsync("Ciclo de vida con archivos para conservar", FormPath + "/lifecycle", formUrl + "/lifecycle");
        Assert.True(lifecycle.GetProperty("hasFiles").GetBoolean());

        foreach (var variant in new[] { "thumbnail", "content" })
        {
            using var missing = await _client.GetAsync($"{recordsUrl}/{recordId}/files/{Guid.NewGuid()}/{variant}", Ct);
            await RecordFileResponseAsync($"Archivo inexistente de una respuesta ({variant})", "GET", FormFilePath + "/" + variant,
                missing, HttpStatusCode.NotFound, FormRecordErrors.FileNotFoundCode);
        }
    }

    private static async Task<VerifiedFile> IntakeFormContractPhotoAsync(IServiceProvider services, Guid tenantId)
    {
        await using var scope = services.CreateAsyncScope();
        var tenant = scope.ServiceProvider;
        tenant.GetRequiredService<ITenantAccessInitializer>().SetFromAccess(tenantId, TenantKind.Business);
        return await ContractExamplePhoto.StageAsync(tenant.GetRequiredService<IFileIntake>(), StructuredAnswerRules.RecordFileUse,
            "entrada.png", Ct);
    }

    private async Task RecordFilePublicationRejectionAsync(IServiceProvider services, Guid tenantId, Guid formId, string reason,
        HttpStatusCode status, string code)
    {
        const string FormPath = FormsTestData.Forms + "/{id}";
        var url = $"{FormsTestData.Forms}/{formId}";
        using var check = await _client.PostAsync(url + "/publication-checks", content: null, Ct);
        await RecordFileResponseAsync("Revisión de publicación " + reason, "POST", FormPath + "/publication-checks", check, status, code);

        await using var scope = services.CreateAsyncScope();
        using var tenant = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(tenantId);
        var definition = await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>()
            .Set<FormDefinition>().AsNoTracking().SingleAsync(row => row.Id == formId, Ct);
        using var request = new HttpRequestMessage(HttpMethod.Post, url + "/publications")
        {
            Content = JsonContent.Create(new { contentHash = definition.ComputeContentHash() }),
        };
        request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString("D"));
        using var publication = await _client.SendAsync(request, Ct);
        await RecordFileResponseAsync("Publicación " + reason, "POST", FormPath + "/publications", publication, status, code);
    }

    private async Task<JsonElement> RecordFileGetAsync(HttpClient client, string name, string path,
        HttpStatusCode status = HttpStatusCode.OK, string? code = null)
    {
        using var response = await client.GetAsync(path, Ct);
        return await RecordFileResponseAsync(name, "GET", path, response, status, code);
    }

    private async Task<JsonElement> RecordFilePutAsync(HttpClient client, string name, string path, object input,
        HttpStatusCode status, string? code = null, string? language = null)
    {
        using var request = new HttpRequestMessage(HttpMethod.Put, path) { Content = JsonContent.Create(input) };
        if (language is not null) request.Headers.AcceptLanguage.ParseAdd(language);
        using var response = await client.SendAsync(request, Ct);
        return await RecordFileResponseAsync(name, "PUT", path, response, status, code);
    }

    private async Task<JsonElement> RecordFileResponseAsync(string name, string method, string path, HttpResponseMessage response,
        HttpStatusCode status, string? code)
    {
        Assert.True(status == response.StatusCode, $"{name}: {(int)response.StatusCode} {await response.Content.ReadAsStringAsync(Ct)}");
        var body = await _recorder.RecordAsync(name, method, path, response, Ct);
        if (code is not null) Assert.Equal(code, body.GetProperty("code").GetString());
        return body;
    }

    private static async Task AssertProfileOmitsFormFilesAsync(HttpClient client)
    {
        var profile = await client.GetFromJsonAsync<JsonElement>("/api/me", Ct);
        Assert.DoesNotContain(profile.GetProperty("moduleCapabilities").EnumerateArray(),
            item => item.GetProperty("key").GetString() == "form-files");
    }
}
