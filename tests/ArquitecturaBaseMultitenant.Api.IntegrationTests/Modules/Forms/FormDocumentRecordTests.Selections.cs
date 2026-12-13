using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Forms;

public sealed partial class FormDocumentRecordTests
{
    [Fact]
    public async Task Passing_a_document_revalidates_the_sender_permission_and_catalog_selections()
    {
        var contract = new ContractExampleRecorder("forms-document-record-selections.json");
        using var host = Factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            services.RemoveAll<IStructuredInboxAccess>().AddSingleton<IStructuredInboxAccess>(new InboxAccess())));
        var (browser, tenantId, reviewerId) = await FormsTestData.BusinessAsync(Factory, host, "Permisos y opciones del pase a respuesta");
        using var client = browser;

        using var sender = FormsTestData.Client(Factory);
        var senderId = (await AccountJourney.RegisterAsync(Factory, sender, Ct)).UserId;
        await OrganizationJourney.AddActiveMemberAsync(Factory, tenantId, senderId, Ct);
        var ordinary = await SeedFormAsync(tenantId, reviewerId);
        var forbidden = await SeedDocumentAsync(tenantId, senderId, ordinary, '1', "Informe de visita", null);
        using var denied = await FormsTestData.PostIdempotentAsync(client, Route(forbidden), new { forbidden.Version });
        await AssertAndRecordSelectionFailureAsync(contract, denied, HttpStatusCode.Forbidden, FormRecordErrors.NotAllowedCode,
            "Pasar a respuesta cuando el remitente no tiene permiso para responder");

        var zones = await FormsTestData.CreateManualAsync(Factory, tenantId, "Zonas del servicio", ("N", "Norte"));
        var providers = await FormsTestData.CreateManualAsync(Factory, tenantId, "Proveedores del servicio",
            [new(null, "zona", "zona", "Zona", FormCatalogFieldType.Catalog, zones.Id, false, false, null, null, null, FormCatalogFieldRole.Filter)],
            [("A", "Proveedor en actividad"), ("B", "Proveedor retirado")]);
        var (active, withdrawn, personalDataId) = await PrepareDocumentSelectionsAsync(tenantId, zones.Id, providers.Id);

        var (unfiltered, unfilteredChoice) = await SeedDocumentChoiceFormAsync(tenantId, reviewerId, "Acta sin filtro", "ASF",
            providers.Id, []);
        var staleChoice = await SeedDocumentAsync(tenantId, reviewerId, unfiltered, '2', "Acta de servicio", null);
        using var obsolete = await PostDocumentCatalogChoiceAsync(client, staleChoice, unfiltered.FieldId, unfilteredChoice, withdrawn);
        await AssertAndRecordSelectionFailureAsync(contract, obsolete, HttpStatusCode.Conflict, FormRecordErrors.OptionWithdrawnCode,
            "Pasar a respuesta con una opción del catálogo que fue retirada");

        var (filtered, filteredChoice) = await SeedDocumentChoiceFormAsync(tenantId, reviewerId, "Acta por zona", "APZ",
            providers.Id, [FormRecipientFilter.Recipient(providers.Fields[0].Id, personalDataId)]);
        var pending = await SeedDocumentAsync(tenantId, reviewerId, filtered, '3', "Acta por zona", null);
        using var missing = await PostDocumentCatalogChoiceAsync(client, pending, filtered.FieldId, filteredChoice, active);
        await AssertAndRecordSelectionFailureAsync(contract, missing, HttpStatusCode.Conflict, FormOfferErrors.RecipientDataMissingCode,
            "Pasar a respuesta sin el dato personal exigido por el filtro");
        contract.Publish();
    }

    private async Task<(Guid Active, Guid Withdrawn, Guid Data)> PrepareDocumentSelectionsAsync(Guid tenantId, Guid zones, Guid providers)
    {
        await using var scope = Factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        using var tenant = services.GetRequiredService<ITenantScope>().Enter(tenantId);
        var db = services.GetRequiredService<ApplicationDbContext>();
        var saved = await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
        {
            var options = await db.Set<FormCatalogItem>().Where(item => item.CatalogId == providers).ToListAsync(ct);
            var active = options.Single(item => item.Code == "A");
            var withdrawn = options.Single(item => item.Code == "B");
            withdrawn.Deactivate();
            var data = FormPersonDataDefinition.Create("Zona de servicio", null, FormPersonDataType.Catalog, zones, []).Value;
            db.Add(data);
            return Result.Success((active.Id, withdrawn.Id, data.Id));
        }, CommitPolicy.OnSuccess, Ct);
        Assert.True(saved.IsSuccess, saved.Error.Code);
        return saved.Value;
    }

    private async Task<((Guid DefinitionId, Guid VersionId, Guid FieldId, Guid AttachmentId, Guid EmailFieldId) Form, Guid Choice)>
        SeedDocumentChoiceFormAsync(Guid tenantId, Guid publisher, string name, string prefix, Guid catalogId,
            IReadOnlyList<FormRecipientFilter> filters)
    {
        await using var scope = Factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        using var tenant = services.GetRequiredService<ITenantScope>().Enter(tenantId);
        var nowUtc = services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
        var draft = FormDefinition.Create(name, prefix, FormAudience.Employees, "Registrar",
            [new(null, FormQuestionType.ShortText, "Resumen", null, true, 80, null, null, null, null, null, []),
             new(null, FormQuestionType.Document, "Original", null, true, null, null, null, null, null, null, Options: [], MinFiles: 1, MaxFiles: 1),
             new(null, FormQuestionType.Choice, "Proveedor", null, false, null, null, null, null, catalogId, null, [], RecipientFilters: filters)], [])
            .Value.ReadDraft();
        var field = draft.Questions[0].FieldId;
        var file = draft.Questions[1].FieldId;
        var choice = draft.Questions[2].FieldId;
        var reading = new FormReading(name, false, [new(field, "Resumen de la visita", [], null)], [field], file);
        var definition = FormDefinition.CreateCopy(name, prefix, draft with { Reading = reading }).Value;
        var version = FormVersion.Seal(definition, 1, publisher, nowUtc).Value;
        var state = FormDefinitionState.Create(definition.Id);
        state.LockPrefix(nowUtc);
        var publication = FormPublication.Create(definition.Id, version.Id, publisher, nowUtc);
        Assert.True(publication.BeginPreparing().IsSuccess);
        Assert.True(publication.PublishAndActivate(state, nowUtc).IsSuccess);
        var saved = await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
        {
            services.GetRequiredService<ApplicationDbContext>().AddRange(definition, version, state, publication);
            return Task.FromResult(Result.Success());
        }, CommitPolicy.OnSuccess, Ct);
        Assert.True(saved.IsSuccess, saved.Error.Code);
        return ((definition.Id, version.Id, field, file, Guid.Empty), choice);
    }

    private static async Task<HttpResponseMessage> PostDocumentCatalogChoiceAsync(HttpClient client, FormDocument document,
        Guid summaryField, Guid choiceField, Guid option)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, Route(document));
        request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString("D"));
        object[] answers = [new { fieldId = summaryField, value = "Acta de servicio" }, new { fieldId = choiceField, value = option }];
        request.Content = new MultipartFormDataContent
        {
            { new StringContent(document.Version.ToString(CultureInfo.InvariantCulture)), "version" },
            { new StringContent(JsonSerializer.Serialize(answers, Json)), "answers" },
        };
        return await client.SendAsync(request, Ct);
    }

    private static async Task AssertAndRecordSelectionFailureAsync(ContractExampleRecorder contract, HttpResponseMessage response,
        HttpStatusCode status, string code, string description)
    {
        Assert.True(response.StatusCode == status, await response.Content.ReadAsStringAsync(Ct));
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
        Assert.Equal(code, problem.GetProperty("code").GetString());
        await contract.RecordAsync(description, "POST", DocumentRecord, response, Ct);
    }
}
