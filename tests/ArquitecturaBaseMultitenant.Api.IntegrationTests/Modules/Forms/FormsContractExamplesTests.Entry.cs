using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Api.Modules.Forms;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Caching;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Files;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Security;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Infrastructure.Caching;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Forms;

public sealed partial class FormsContractExamplesTests
{
    private const string EntryForms = FormsTestData.Forms;
    private const string EntryList = EntryForms + "/entry";
    private const string EntryForm = EntryForms + "/{id}";
    private const string EntryDetail = EntryForm + "/entry";
    private const string EntryOptions = EntryDetail + "/questions/{fieldId}/options";
    private const string EntrySubmit = EntryForm + "/records";
    private const string DocumentRecordSubmit = EntryForms + "/documents/{id}/record";
    private const string EntryOwn = EntryForm + "/own-records";
    private const string EntryOwnRecord = EntryOwn + "/{recordId}";

    private async Task RecordFormEntryExamplesAsync()
    {
        var channel = new FormPublicationsTests.FakeFormChannel();
        var storage = new FormPublicationsTests.SwitchingFileStorage { IsConfigured = true };
        using var host = factory.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("Forms:Uploads:ConcurrencyLimit", "1");
            builder.UseSetting("Forms:Uploads:QueueLimit", "0");
            builder.UseSetting("Forms:Uploads:QueuePerOrganization", "1");
            builder.UseSetting("Forms:Uploads:BodyTimeout", "00:00:02");
            builder.ConfigureTestServices(services =>
            {
                services.AddSingleton<IStartupFilter>(new KestrelRequestFeatures());
                services.AddSingleton<IStartupFilter, EntryExampleUploadTimeout>();
                services.RemoveAll<IStructuredFormChannel>();
                services.AddScoped<IStructuredFormChannel>(_ => channel);
                services.Replace(ServiceDescriptor.Singleton<IFileStorageStatus>(storage));
                services.AddSingleton<EntryExamplePermissions>();
                services.AddScoped<RolePermissionCache>();
                services.Replace(ServiceDescriptor.Scoped<IRolePermissionCache, EntryExamplePermissionCache>());
            });
        });
        var (client, tenantId, ownerId) = await FormsTestData.BusinessAsync(factory, host, "Ejemplos de carga en la app");
        using var http = client;
        _client = client;
        using (var me = await client.GetFromJsonAsync<JsonDocument>("/api/me", Ct))
            if (me!.RootElement.GetProperty("displayName").GetString() is { Length: > 0 } ownerName) _recorder.Replace(ownerName, "Julia Reyes");

        var catalog = await FormsTestData.CreateManualAsync(factory, tenantId, "Proveedor", ("A", "Acme"), ("B", "Beta"));
        var catalogId = catalog.Id;
        var block = Guid.NewGuid();
        var quantity = Guid.NewGuid();
        var draft = await CreateEntryExampleFormAsync("Pedido en la app", "APW", "Employees",
            [
                new { type = "Choice", label = "Proveedor", catalogId, required = false },
                new { type = "Rows", label = "Productos", required = false, clientFieldId = block, rows = new { minRows = 1, maxRows = 2 } },
                new { type = "Number", label = "Cantidad", required = false, clientFieldId = quantity, rowsOf = block, decimals = 3 },
                new { type = "Calculation", label = "Importe", required = false, rowsOf = block,
                    calculation = new { decimals = 2, tokens = new[] { new { kind = "question", fieldId = quantity } } } },
                new { type = "Photo", label = "Remito", required = false, photoSource = "CameraOrGallery", minFiles = 0, maxFiles = 2 },
            ]);
        var formId = draft.GetProperty("id").GetGuid();
        var ids = draft.GetProperty("questions").EnumerateArray().Select(value => value.GetProperty("fieldId").GetGuid()).ToArray();
        var checkUrl = $"{EntryForms}/{formId:D}/publication-checks";
        channel.ConnectedNumber = false;
        var check = await PostEmptyAsync(null, EntryForm + "/publication-checks", checkUrl);
        var published = await PostAsync("Publicar un formulario en la app sin número", EntryForm + "/publications",
            $"{EntryForms}/{formId:D}/publications", new { contentHash = check.GetProperty("contentHash").GetString() }, idempotent: true);
        Assert.Equal("Published", published.GetProperty("state").GetString());
        var detail = await FormDetailAsync(formId);
        var version = detail.GetProperty("activeVersion").GetProperty("id").GetGuid();
        var draftOnly = await CreateEntryExampleFormAsync("Formulario sin publicar", "BAP", "Employees", [new { type = "ShortText", label = "Nota", required = false }]);
        var unpublished = draftOnly.GetProperty("id").GetGuid();
        var customers = await CreateEntryExampleFormAsync("Encuesta para clientes", "CAP", "Customers", [new { type = "ShortText", label = "Nota", required = false }]);
        var customer = customers.GetProperty("id").GetGuid();
        var customerCheck = await PostEmptyAsync(null, EntryForm + "/publication-checks", $"{EntryForms}/{customer:D}/publication-checks");
        var unavailable = await PostAsync("Un formulario solo para clientes requiere un número conectado", EntryForm + "/publications",
            $"{EntryForms}/{customer:D}/publications", new { contentHash = customerCheck.GetProperty("contentHash").GetString() }, idempotent: true);
        AssertContractCode(unavailable, FormPublicationErrors.ChannelUnavailableCode);
        channel.ConnectedNumber = true;
        customerCheck = await PostEmptyAsync(null, EntryForm + "/publication-checks", $"{EntryForms}/{customer:D}/publication-checks");
        var customerPublication = await StartSilentPublicationAsync(customer, customerCheck.GetProperty("contentHash").GetString()!);
        await FormPublicationsTests.RunPublicationAsync(host.Services, customerPublication);

        await RecordEntryDraftErrorsAsync(formId, catalogId, draft, ids[0], customers);
        await RecordEntryReadExamplesAsync(formId, ids[0], unpublished, customer);
        var record = await RecordEntrySubmitExamplesAsync(host.Services, tenantId, ownerId, formId, version, ids);
        await RecordOwnEntryExamplesAsync(formId, record);
        await RecordEntryCatalogErrorsAsync(host.Services, tenantId, ownerId, customer, channel);
        await RecordEntryLocationExamplesAsync(channel);

        var permissions = host.Services.GetRequiredService<EntryExamplePermissions>();
        permissions.RevokeAfterAuthorization = true;
        await RecordEntryAccessChangedAsync(formId, version, ids[0], record);
        permissions.RevokeAfterAuthorization = false;
        await RecordCorrectionExamplesAsync(host.Services, tenantId, ownerId, formId, version, record, ids);
        await RecordActionRetryExamplesAsync(host.Services, tenantId, ownerId, formId, version);
        await RecordCorrectionAccessErrorsAsync(host, tenantId, formId, version, ids[0]);
        await RecordEntryPresentationErrorAsync(host.Services, tenantId, ownerId, formId, version, ids[0]);
        await RecordEntryUnavailableExamplesAsync(unpublished, customer, formId, version, ids[0]);
        await RecordUnpublishedCorrectionExamplesAsync(host.Services, tenantId, ownerId, formId, version, ids[0]);
    }

    private async Task RecordEntryLocationExamplesAsync(FormPublicationsTests.FakeFormChannel channel)
    {
        channel.ConnectedNumber = false;
        var draft = await CreateEntryExampleFormAsync("Visita a cliente", "VAC", "Employees",
            [new { type = "Location", label = "Ubicación de la visita", required = true }]);
        var form = draft.GetProperty("id").GetGuid();
        var fieldId = draft.GetProperty("questions")[0].GetProperty("fieldId").GetGuid();
        var check = await PostEmptyAsync(null, EntryForm + "/publication-checks", $"{EntryForms}/{form:D}/publication-checks");
        await PostAsync("Publicar un formulario con ubicación en la app", EntryForm + "/publications",
            $"{EntryForms}/{form:D}/publications", new { contentHash = check.GetProperty("contentHash").GetString() }, idempotent: true);
        var version = (await FormDetailAsync(form)).GetProperty("activeVersion").GetProperty("id").GetGuid();
        var invalid = await SendEntryExampleAsync("Rechazar una ubicación fuera de rango", form, version,
            [new { fieldId, value = new { latitude = 90.01m, longitude = -58m } }]);
        AssertContractCode(invalid, FormRecordErrors.LocationInvalidCode);

        var submitted = await SendEntryExampleAsync("Cargar una ubicación desde la app", form, version,
            [new { fieldId, value = new { latitude = -34.6037225m, longitude = -58.3815925m, accuracyMeters = 25m } }]);
        var record = submitted.GetProperty("recordId").GetGuid();
        var detail = await GetAsync("Leer la ubicación sellada de una respuesta propia", EntryOwnRecord,
            $"{EntryForms}/{form:D}/own-records/{record:D}");
        var point = detail.GetProperty("values").GetProperty(fieldId.ToString("D"));
        Assert.Equal("location", point.GetProperty("kind").GetString());
        Assert.Equal(-34.603723m, point.GetProperty("latitude").GetDecimal());
        Assert.Equal(-58.381593m, point.GetProperty("longitude").GetDecimal());
        foreach (var own in new[] { true, false })
        {
            var malformed = await CorrectionExampleAsync(new WorkflowExample(form, record, own), "Corregir con una ubicación fuera de rango",
                version, detail.GetProperty("version").GetUInt32(), [new { fieldId, value = new { latitude = 90.01m, longitude = -58m } }]);
            AssertContractCode(malformed, FormRecordErrors.LocationInvalidCode);
        }
    }

    private async Task<JsonElement> CreateEntryExampleFormAsync(string name, string prefix, string audience, object[] questions)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, EntryForms)
        {
            Content = JsonContent.Create(new { name, prefix, audience, submitLabel = "Enviar", questions }),
        };
        request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString("D"));
        using var response = await _client.SendAsync(request, Ct);
        Assert.True(response.StatusCode == HttpStatusCode.Created, await response.Content.ReadAsStringAsync(Ct));
        return await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
    }

    private async Task RecordEntryDraftErrorsAsync(Guid formId, Guid catalogId, JsonElement draft, Guid field, JsonElement customers)
    {
        var error = await PutDraftAsync("Una lista dependiente no puede depender de sí misma", formId, EntryForm + "/draft",
            new
            {
                version = draft.GetProperty("version").GetUInt32(),
                name = "Pedido en la app",
                prefix = "APW",
                audience = "Employees",
                submitLabel = "Enviar",
                questions = new[] { new { fieldId = field, type = "Choice", label = "Proveedor", catalogId, required = false,
                    recipientFilters = new[] { new { fieldId = Guid.NewGuid(), mode = "answer", sourceFieldId = field } } } }
            });
        AssertContractCode(error, FormDraftErrors.DependentListInvalidCode);
        var customerForm = customers.GetProperty("id").GetGuid();
        var customerVersion = (await FormDetailAsync(customerForm)).GetProperty("version").GetUInt32();
        var customerName = customers.GetProperty("name").GetString();
        var appOnly = await PutDraftAsync("Un formulario solo para clientes no se publica en la app", customerForm, EntryForm + "/draft",
            new
            {
                version = customerVersion,
                name = customerName,
                prefix = "CAP",
                audience = "Customers",
                appOnly = true,
                submitLabel = "Enviar",
                questions = new[] { new { type = "ShortText", label = "Nota", required = false } }
            });
        AssertContractCode(appOnly, FormDraftErrors.AppOnlyForCustomersCode);
    }

    private async Task RecordEntryReadExamplesAsync(Guid formId, Guid field, Guid unpublished, Guid customer)
    {
        await GetAsync("Formularios que puedo cargar", EntryList, EntryList);
        await GetAsync("El listado de carga rechaza un tamaño de página inválido", EntryList, EntryList + "?pageSize=7");
        await GetAsync("Versión activa con bloque para cargar", EntryDetail, EntryDetailUrl(formId));
        await GetAsync("Versión para cargar de un formulario que no existe", EntryDetail, EntryDetailUrl(Guid.NewGuid()));
        await GetAsync("Opciones de catálogo para cargar", EntryOptions, EntryOptionsUrl(formId, field));
        await GetAsync("Opciones de un formulario que no existe", EntryOptions, EntryOptionsUrl(Guid.NewGuid(), field));
        await GetAsync("Un catálogo de carga exige páginas de 50", EntryOptions, EntryOptionsUrl(formId, field) + "?pageSize=7");
        await GetAsync("Opciones de una pregunta que no existe", EntryOptions, EntryOptionsUrl(formId, Guid.NewGuid()));
        foreach (var (name, unavailable) in new[] { ("sin publicar", unpublished), ("solo para clientes", customer) })
        {
            await GetAsync($"Carga de un formulario {name}", EntryDetail, EntryDetailUrl(unavailable));
            await GetAsync($"Opciones de un formulario {name}", EntryOptions, EntryOptionsUrl(unavailable, field));
        }
    }

    private async Task<Guid> RecordEntrySubmitExamplesAsync(IServiceProvider services, Guid tenantId, Guid ownerId, Guid form, Guid version, Guid[] fields)
    {
        object[] answers = [new { fieldId = fields[1], rows = new object[][] { [], [new { fieldId = fields[2], value = "2.205" }] } }];
        var key = Guid.NewGuid();
        var receipt = await SendEntryExampleAsync("Cargar una respuesta con ítems, cálculo y foto", form, version, answers, key,
            (fields[4], ContractExamplePhoto.Create(), "remito.png"));
        Assert.Equal(2, receipt.GetProperty("calculations").GetArrayLength());
        var record = receipt.GetProperty("recordId").GetGuid();
        await SendEntryExampleAsync("Cargar una respuesta con una versión anterior", form, Guid.NewGuid(), answers);
        await SendEntryExampleAsync("Cargar una respuesta con un dato de ítem inválido", form, version,
            new[] { new { fieldId = fields[1], rows = new object[][] { [new { fieldId = fields[2], value = "sin número" }] } } });
        await SendEntryExampleAsync("Cargar una respuesta con una foto inválida", form, version, answers,
            file: (fields[4], "texto"u8.ToArray(), "remito.png"));
        await SendEntryExampleAsync("Cargar una opción que no pertenece al catálogo", form, version,
            [new { fieldId = fields[0], value = Guid.NewGuid() }, .. answers]);
        await SendEntryExampleAsync("Cargar una respuesta de un formulario que no existe", Guid.NewGuid(), version, answers);

        using (var invalid = new MultipartFormDataContent { { new StringContent("no-es-un-id"), "versionId" }, { new StringContent("[]"), "answers" } })
            await SendEntryBodyAsync("Cargar una respuesta con versión mal formada", form, invalid);
        await RecordMultipartLimitsAsync(services, tenantId, ownerId, EntrySubmit, $"{EntryForms}/{form:D}/records", "versionId", version.ToString("D"));
        // La barrera rechaza el multipart antes de buscar el documento. Su identificador sólo tiene que ser válido para la ruta.
        await RecordMultipartLimitsAsync(services, tenantId, ownerId, DocumentRecordSubmit,
            $"{EntryForms}/documents/{Guid.NewGuid():D}/record", "version", "1");
        await using (var scope = services.CreateAsyncScope())
        {
            using var tenant = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(tenantId);
            var collision = Guid.NewGuid();
            var provider = scope.ServiceProvider;
            var db = provider.GetRequiredService<ApplicationDbContext>();
            var now = provider.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
            var work = provider.GetRequiredService<IUnitOfWork>();
            var old = FormRecord.CreateMember(form, version, 500, $"web:{ownerId:N}:{collision:N}", "web", ownerId, [], now, now);
            await work.ExecuteInTransactionAsync(_ =>
            {
                db.Add(old);
                return Task.FromResult(Result.Success());
            }, CommitPolicy.OnSuccess, Ct);
            await SendEntryExampleAsync("Reintentar una clave cuyo registro previo ya existe", form, version, answers, collision);

            var missingKey = Guid.NewGuid();
            var later = await SendEntryExampleAsync("Cargar otra respuesta sin adjuntos", form, version, answers, missingKey);
            var laterId = later.GetProperty("recordId").GetGuid();
            await work.ExecuteInTransactionAsync(async ct =>
            {
                db.Remove(old);
                db.Remove(await db.Set<FormRecord>().SingleAsync(item => item.Id == laterId, ct));
                return Result.Success();
            }, CommitPolicy.OnSuccess, Ct);
            await SendEntryExampleAsync("Reintentar una respuesta que ya no existe", form, version, answers, missingKey);
        }
        return record;
    }

    private async Task RecordEntryCatalogErrorsAsync(IServiceProvider services, Guid tenantId, Guid ownerId, Guid customer,
        FormPublicationsTests.FakeFormChannel channel)
    {
        var zones = await FormsTestData.CreateManualAsync(factory, tenantId, "Zonas", ("N", "Norte"));
        var providers = await FormsTestData.CreateManualAsync(factory, tenantId, "Proveedores por zona",
            [new(null, "zona", "zona", "Zona", FormCatalogFieldType.Catalog, zones.Id, false, false, null, null, null, FormCatalogFieldRole.Filter)],
            [("P", "Proveedor norte")]);
        await RecordCustomerDependentListErrorAsync(customer, zones.Id, providers.Id, providers.Fields[0].Id);
        var zone = await PostAsync("Crear el dato de zona para cargar", DataRoot, DataRoot,
            new { name = "Zona para cargas", type = "Catalog", catalogId = zones.Id }, idempotent: true);
        var zoneId = zone.GetProperty("id").GetGuid();
        var draft = await CreateEntryExampleFormAsync("Pedido por zona", "PAZ", "Employees",
            [
                new { type = "Choice", label = "Proveedor", catalogId = providers.Id, required = false,
                    recipientFilters = new[] { new { fieldId = providers.Fields[0].Id, mode = "recipient", personDataId = zoneId } } },
            ]);
        var form = draft.GetProperty("id").GetGuid();
        var field = draft.GetProperty("questions")[0].GetProperty("fieldId").GetGuid();
        channel.ConnectedNumber = false;
        var check = await PostEmptyAsync(null, EntryForm + "/publication-checks", $"{EntryForms}/{form:D}/publication-checks");
        await PostAsync("Publicar en la app con una lista filtrada por persona", EntryForm + "/publications",
            $"{EntryForms}/{form:D}/publications", new { contentHash = check.GetProperty("contentHash").GetString() }, idempotent: true);
        var version = (await FormDetailAsync(form)).GetProperty("activeVersion").GetProperty("id").GetGuid();
        var option = await GetAsync("Opciones de carga sin el dato de la persona", EntryOptions, EntryOptionsUrl(form, field));
        AssertContractCode(option, FormOfferErrors.RecipientDataMissingCode);
        await SendEntryExampleAsync("Enviar una opción sin el dato de la persona", form, version, [new { fieldId = field, value = Guid.NewGuid() }]);
        var record = await AddExampleRecordAsync(services, tenantId, ownerId, form, version);
        foreach (var own in new[] { true, false })
        {
            var sample = new WorkflowExample(form, record.Id, own);
            await WorkflowGetAsync(sample, "Opciones de corrección sin el dato de la persona", CorrectionsOptions, OptionsUrl(field));
            await CorrectionExampleAsync(sample, "Corregir una opción sin el dato de la persona", version, record.Version,
                [new { fieldId = field, value = Guid.NewGuid() }]);
        }

        await using var scope = services.CreateAsyncScope();
        var provider = scope.ServiceProvider;
        using var tenant = provider.GetRequiredService<ITenantScope>().Enter(tenantId);
        var db = provider.GetRequiredService<ApplicationDbContext>();
        var work = provider.GetRequiredService<IUnitOfWork>();
        await work.ExecuteInTransactionAsync(async ct =>
        {
            (await db.Set<FormPersonDataDefinition>().SingleAsync(item => item.Id == zoneId, ct)).Deactivate();
            return Result.Success();
        }, CommitPolicy.OnSuccess, Ct);
        await GetAsync("Opciones de carga con un filtro de persona retirado", EntryOptions, EntryOptionsUrl(form, field));
        foreach (var own in new[] { true, false })
            await WorkflowGetAsync(new WorkflowExample(form, record.Id, own), "Opciones de corrección con un filtro retirado",
                CorrectionsOptions, OptionsUrl(field));
        await work.ExecuteInTransactionAsync(async ct =>
        {
            (await db.Set<FormCatalog>().SingleAsync(item => item.Id == providers.Id, ct)).Deactivate();
            return Result.Success();
        }, CommitPolicy.OnSuccess, Ct);
        await GetAsync("Opciones de carga de un catálogo retirado", EntryOptions, EntryOptionsUrl(form, field));
        foreach (var own in new[] { true, false })
            await WorkflowGetAsync(new WorkflowExample(form, record.Id, own), "Opciones de corrección de un catálogo retirado",
                CorrectionsOptions, OptionsUrl(field));
    }

    private async Task RecordCustomerDependentListErrorAsync(Guid customer, Guid zones, Guid providers, Guid field)
    {
        var current = await FormDetailAsync(customer);
        var origin = Guid.NewGuid();
        var error = await PutDraftAsync("Un formulario solo para clientes no tiene listas dependientes", customer, EntryForm + "/draft",
            new
            {
                version = current.GetProperty("version").GetUInt32(),
                name = "Encuesta para clientes",
                prefix = "CAP",
                audience = "Customers",
                submitLabel = "Enviar",
                questions = new object[]
                {
                    new { type = "Choice", label = "Zona", catalogId = zones, required = false, clientFieldId = origin },
                    new { type = "Choice", label = "Proveedor", catalogId = providers, required = false,
                        recipientFilters = new[] { new { fieldId = field, mode = "answer", sourceFieldId = origin } } },
                },
            });
        AssertContractCode(error, FormDraftErrors.DependentListForCustomersCode);
    }

    private async Task RecordEntryPresentationErrorAsync(IServiceProvider services, Guid tenantId, Guid ownerId, Guid form, Guid version, Guid field)
    {
        await using var inner = services.CreateAsyncScope();
        var provider = inner.ServiceProvider;
        using var tenant = provider.GetRequiredService<ITenantScope>().Enter(tenantId);
        var db = provider.GetRequiredService<ApplicationDbContext>();
        var work = provider.GetRequiredService<IUnitOfWork>();
        await work.ExecuteInTransactionAsync(async ct =>
        {
            var published = await db.Set<FormVersion>().SingleAsync(item => item.Id == version, ct);
            // Simula una versión histórica cuya presentación apuntaba a un campo que ya no existe.
            var questions = JsonNode.Parse(published.QuestionsJson)!.AsArray();
            var question = questions.Single(item => item!["fieldId"]!.GetValue<string>() == field.ToString("D"))!.AsObject();
            question["presentation"] = JsonNode.Parse(new FormCatalogPresentation([FormCatalogPresentation.Field(Guid.NewGuid())], []).ToJson());
            db.Entry(published).Property(item => item.QuestionsJson).CurrentValue = questions.ToJsonString();
            return Result.Success();
        }, CommitPolicy.OnSuccess, Ct);
        var entry = await GetAsync("Opciones de carga con una presentación de catálogo anterior inválida", EntryOptions, EntryOptionsUrl(form, field));
        AssertContractCode(entry, FormOfferErrors.PresentationInvalidCode);
        var record = await AddExampleRecordAsync(services, tenantId, ownerId, form, version);
        foreach (var own in new[] { true, false })
            await WorkflowGetAsync(new WorkflowExample(form, record.Id, own), "Opciones de corrección con una presentación anterior inválida",
                CorrectionsOptions, OptionsUrl(field));
    }

    private async Task RecordOwnEntryExamplesAsync(Guid formId, Guid recordId)
    {
        var form = $"{EntryForms}/{formId:D}/own-records";
        var unknown = $"{EntryForms}/{Guid.NewGuid():D}/own-records";
        await GetAsync("Columnas de mis respuestas", EntryOwn + "/columns", form + "/columns");
        await GetAsync("Columnas propias de un formulario que no existe", EntryOwn + "/columns", unknown + "/columns");
        await GetAsync("Detalle de mi respuesta", EntryOwnRecord, $"{form}/{recordId:D}");
        await GetAsync("Detalle propio de un formulario que no existe", EntryOwnRecord, $"{unknown}/{recordId:D}");
        await GetAsync("Detalle de una respuesta que no es mía", EntryOwnRecord, $"{form}/{Guid.NewGuid():D}");
        foreach (var variant in new[] { "thumbnail", "content" })
            await GetAsync($"Archivo que no pertenece a mi respuesta ({variant})", EntryOwnRecord + "/files/{fileId}/" + variant,
                $"{form}/{recordId:D}/files/{Guid.NewGuid():D}/{variant}");

        foreach (var route in OwnEntryPosts(recordId))
        {
            await PostAsync(route.Name, EntryOwn + route.Template, form + route.Path, route.Body);
            await PostAsync($"{route.Name} de un formulario que no existe", EntryOwn + route.Template, unknown + route.Path, route.Body);
            await PostAsync($"{route.Name} con valores mal formados", EntryOwn + route.Template, form + route.Path, route.Invalid);
            await PostAsync($"{route.Name} para una pregunta que no existe", EntryOwn + route.Template, form + route.Path, route.UnknownField);
        }

        await PostAsync("Navegar desde una respuesta que no es mía", EntryOwnRecord + "/navigation", $"{form}/{Guid.NewGuid():D}/navigation", new { });
    }

    private static (string Name, string Template, string Path, object Body, object Invalid, object UnknownField)[] OwnEntryPosts(Guid record)
    {
        var unknown = new { conditions = new[] { new { fieldId = Guid.NewGuid(), @operator = FormConditionOperators.Answered } } };
        var tooLong = new { search = new string('a', 101) };
        return
        [
            ("Mi planilla", "/search", "/search", new { }, new { pageSize = 7 }, new { filters = unknown }),
            ("Conteos de mis respuestas", "/facets", "/facets", new { dimensions = new[] { "version" } },
                new { dimensions = new[] { "version" }, filters = tooLong }, new { dimensions = new[] { "version" }, filters = unknown }),
            ("Opciones de filtros de mis respuestas", "/facet-options", "/facet-options", new { dimension = "version" },
                new { dimension = "version", pageSize = 7 }, new { dimension = "version", filters = unknown }),
            ("Navegación de mis respuestas", "/{recordId}/navigation", $"/{record:D}/navigation", new { },
                new { filters = tooLong }, new { filters = unknown }),
        ];
    }

    private async Task RecordEntryUnavailableExamplesAsync(Guid unpublished, Guid customer, Guid formId, Guid version, Guid field)
    {
        await SendEntryExampleAsync("Enviar a un formulario sin publicar", unpublished, version, Array.Empty<object>());
        var customerDetail = await FormDetailAsync(customer);
        var customerVersion = customerDetail.GetProperty("activeVersion").GetProperty("id").GetGuid();
        await SendEntryExampleAsync("Enviar a un formulario solo para clientes", customer, customerVersion, Array.Empty<object>());
        await PostEmptyAsync(null, EntryForm + "/deactivation", $"{EntryForms}/{formId:D}/deactivation");
        await GetAsync("Carga de un formulario dado de baja", EntryDetail, EntryDetailUrl(formId));
        await GetAsync("Opciones de un formulario dado de baja", EntryOptions, EntryOptionsUrl(formId, field));
        await SendEntryExampleAsync("Enviar a un formulario dado de baja", formId, version, Array.Empty<object>());
        await GetAsync("Formularios dados de baja donde ya cargué", EntryList, EntryList + "?status=deactivated");
    }

    private async Task RecordEntryAccessChangedAsync(Guid form, Guid version, Guid field, Guid record)
    {
        await GetAsync("Se perdió el permiso antes de listar las cargas", EntryList, EntryList);
        await GetAsync("Se perdió el permiso antes de abrir la carga", EntryDetail, EntryDetailUrl(form));
        await GetAsync("Se perdió el permiso antes de abrir las opciones", EntryOptions, EntryOptionsUrl(form, field));
        await SendEntryExampleAsync("Se perdió el permiso antes de guardar la respuesta", form, version, Array.Empty<object>());
        var own = $"{EntryForms}/{form:D}/own-records";
        await GetAsync("Se perdió el permiso antes de leer mis columnas", EntryOwn + "/columns", own + "/columns");
        await GetAsync("Se perdió el permiso antes de leer mi respuesta", EntryOwnRecord, $"{own}/{record:D}");
        foreach (var route in OwnEntryPosts(record))
            await PostAsync($"Se perdió el permiso: {route.Name}", EntryOwn + route.Template, own + route.Path, route.Body);
    }

    private static string EntryDetailUrl(Guid form) => $"{EntryForms}/{form:D}/entry";
    private static string EntryOptionsUrl(Guid form, Guid field) => $"{EntryDetailUrl(form)}/questions/{field:D}/options";

    private async Task<JsonElement> SendEntryExampleAsync(string name, Guid form, Guid version, object[] answers, Guid? key = null,
        (Guid Field, byte[] Bytes, string Name)? file = null)
    {
        using var content = new MultipartFormDataContent
        {
            { new StringContent(version.ToString("D")), "versionId" },
            { new StringContent(JsonSerializer.Serialize(answers)), "answers" },
        };
        if (file is { } upload) content.Add(new ByteArrayContent(upload.Bytes), $"file.{upload.Field:D}", upload.Name);
        return await SendEntryBodyAsync(name, form, content, key);
    }

    private Task<JsonElement> SendEntryBodyAsync(string name, Guid form, MultipartFormDataContent content, Guid? key = null) =>
        SendMultipartExampleAsync(name, EntrySubmit, $"{EntryForms}/{form:D}/records", content, key);

    private async Task<JsonElement> SendMultipartExampleAsync(string name, string template, string path, MultipartFormDataContent content,
        Guid? key = null, bool slowBody = false)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, path) { Content = content };
        request.Headers.Add("Idempotency-Key", (key ?? Guid.NewGuid()).ToString("D"));
        if (slowBody) request.Headers.Add(EntryExampleUploadTimeout.RequestHeader, "1");
        using var response = await _client.SendAsync(request, Ct);
        return await _recorder.RecordAsync(name, "POST", template, response, Ct);
    }

    private async Task RecordMultipartLimitsAsync(IServiceProvider services, Guid tenantId, Guid ownerId, string template, string path,
        string versionField, string version)
    {
        MultipartFormDataContent Body() => new()
        {
            { new StringContent(version), versionField },
            { new StringContent(JsonSerializer.Serialize(Array.Empty<object>())), "answers" },
        };

        using (var large = new MultipartFormDataContent())
        {
            large.Headers.ContentLength = FormsEntryUploadSlotAttribute.MaxMultipartBytes + 1;
            var oversized = await SendMultipartExampleAsync("Cargar un cuerpo multipart demasiado grande", template, path, large);
            AssertContractCode(oversized, FormEntryErrors.TooLarge.Code);
        }
        await using (var busy = await services.GetRequiredService<IExclusiveSlots>().TryTakeAsync(FormsEntryUploadSlotAttribute.Scope, ownerId, Ct))
        {
            Assert.NotNull(busy);
            using var content = Body();
            var running = await SendMultipartExampleAsync("Intentar cargar mientras un envío propio está en curso", template, path, content);
            AssertContractCode(running, FormEntryErrors.UploadBusy(1).Code);
        }
        using (var full = await services.GetRequiredService<FormsEntryUploadQueue>().TryAcquireAsync(tenantId, Ct))
        {
            Assert.NotNull(full);
            using var content = Body();
            var exhausted = await SendMultipartExampleAsync("Cargar cuando la cola de envíos está llena", template, path, content);
            AssertContractCode(exhausted, FormEntryErrors.UploadQueueFull(1).Code);
        }
        using var delayed = Body();
        var timedOut = await SendMultipartExampleAsync("Carga cuyo cuerpo no llega dentro del plazo", template, path, delayed, slowBody: true);
        AssertContractCode(timedOut, FormEntryErrors.UploadTimedOut.Code);
    }

    private sealed class EntryExamplePermissions
    {
        public bool RevokeAfterAuthorization { get; set; }
        public Guid? StaleRecordPermissionsFor { get; set; }
    }

    private sealed class EntryExampleUploadTimeout : IStartupFilter
    {
        internal const string RequestHeader = "X-Test-Slow-Contract-Upload";

        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            app.Use(async (context, following) =>
            {
                if (!context.Request.Headers.ContainsKey(RequestHeader))
                {
                    await following();
                    return;
                }
                var original = context.Request.Body;
                await using var body = new UnavailableEntryBody();
                context.Request.Body = body;
                try
                {
                    await following();
                }
                finally
                {
                    context.Request.Body = original;
                }
            });
            next(app);
        };
    }

    private sealed class UnavailableEntryBody : MemoryStream
    {
        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
            return 0;
        }
    }

    private sealed class EntryExamplePermissionCache(RolePermissionCache inner, EntryExamplePermissions probe) : IRolePermissionCache
    {
        private int _reads;

        public async Task<IReadOnlyList<string>> GetOrganizationPermissionsAsync(Guid tenantId, Guid userId, CancellationToken ct)
        {
            var permissions = await inner.GetOrganizationPermissionsAsync(tenantId, userId, ct);
            if (probe.StaleRecordPermissionsFor == userId)
                return [.. permissions, Permissions.Forms.RecordsCreate, Permissions.Forms.RecordsRead, Permissions.Forms.RecordsCorrect];
            return probe.RevokeAfterAuthorization && ++_reads > 1
                ? [.. permissions.Where(permission => permission != Permissions.Forms.RecordsCreate)]
                : permissions;
        }

        public Task<IReadOnlyDictionary<Guid, IReadOnlyList<string>>> GetCompanyPermissionsAsync(Guid tenantId, Guid userId, CancellationToken ct) =>
            inner.GetCompanyPermissionsAsync(tenantId, userId, ct);
    }
}
