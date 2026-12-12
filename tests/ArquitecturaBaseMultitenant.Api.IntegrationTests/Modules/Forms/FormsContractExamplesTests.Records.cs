using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.WhatsApp;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Auditing;
using ArquitecturaBaseMultitenant.Domain.Features;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Forms;

/// <summary>
/// E15 · B11: los ejemplos de las respuestas. «Visita a cliente» recibe tres, en días fijos para que el tablero y sus fechas civiles no
/// cambien entre corridas: dos de Laura Ríos y una de una clienta. Se graban la lista de quien ve respuestas, las columnas, la planilla,
/// los conteos y sus opciones, el detalle y su navegación, los errores del Excel (el archivo no es JSON y no se graba) y el tablero con
/// sus ajustes, cada uno con su vacío y sus errores. Más de 10.000 respuestas van en un formulario aparte, al final, para no cambiar la
/// lista ni los conteos.
/// </summary>
public sealed partial class FormsContractExamplesTests
{
    private static readonly DateTime FirstRecordUtc = new(2026, 11, 2, 13, 0, 0, DateTimeKind.Utc);

    private async Task RecordFormRecordExamplesAsync(IServiceProvider hostServices, ControllableClock clock, Guid tenantId,
        Guid ownerId, Guid suppliersId, Guid acmeId, Guid deltaId, Guid plazoFieldId)
    {
        const string FormsRoot = FormsTestData.Forms;
        const string OverviewPath = FormsRoot + "/overview";
        const string RecordsPath = FormsRoot + "/{id}/records";
        const string ColumnsPath = RecordsPath + "/columns";
        const string SearchPath = RecordsPath + "/search";
        const string FacetsPath = RecordsPath + "/facets";
        const string FacetOptionsPath = RecordsPath + "/facet-options";
        const string RecordPath = RecordsPath + "/{recordId}";
        const string NavigationPath = RecordPath + "/navigation";
        const string ExportPath = RecordsPath + "/export";
        const string DashboardPath = RecordsPath + "/dashboard";
        const string SettingsPath = FormsRoot + "/{id}/dashboard-settings";
        static string Url(Guid formId, string suffix) => $"{FormsRoot}/{formId}/records{suffix}";
        static string Settings(Guid formId) => $"{FormsRoot}/{formId}/dashboard-settings";

        // Las preguntas de la versión activa: Cliente, Fecha de la visita, Fallas (Frío y Luz) y Proveedor, del catálogo.
        var formId = await FindFormAsync("Visita a cliente");
        var neverPublishedId = await FindFormAsync("Control de flota");
        JsonElement form;
        using (var detail = await _client.GetFromJsonAsync<JsonDocument>($"{FormsRoot}/{formId}", Ct))
            form = detail!.RootElement.Clone();
        var versionId = form.GetProperty("activeVersion").GetProperty("id").GetGuid();
        var questions = form.GetProperty("questions");
        Guid Field(int index) => questions[index].GetProperty("fieldId").GetGuid();
        Guid Option(int index) => questions[2].GetProperty("options")[index].GetProperty("choiceId").GetGuid();
        var (customer, visitDate, faults, supplier) = (Field(0), Field(1), Field(2), Field(3));
        var (cold, light) = (Option(0), Option(1));
        // Quién cargó, con nombre: la dueña se llama Laura Ríos, y el nombre de una clienta sale de WhatsApp, prendido acá, con el host
        // que atiende, después de los ejemplos que lo graban apagado.
        await NameOwnerAndTurnOnWhatsAppAsync(hostServices, tenantId, ownerId);
        var contactId = await AddCustomerAsync(hostServices, tenantId, "Marta Díaz");

        var first = await CaptureAsync(hostServices, clock, tenantId, formId, versionId, StructuredRecipient.Member(ownerId), FirstRecordUtc,
        [
            new StructuredCapturedValue(customer, Text: "Almacén Don Pepe"),
            new StructuredCapturedValue(visitDate, Date: new DateOnly(2026, 11, 2)),
            new StructuredCapturedValue(faults, Choices: [new StructuredChosenOption(cold, "Frío"), new StructuredChosenOption(light, "Luz")]),
            new StructuredCapturedValue(supplier, Choices: [new StructuredChosenOption(acmeId, "Acme", suppliersId, "P1")]),
        ]);
        var second = await CaptureAsync(hostServices, clock, tenantId, formId, versionId, StructuredRecipient.Contact(contactId),
            FirstRecordUtc.AddDays(1).AddHours(1),
        [
            new StructuredCapturedValue(customer, Text: "Kiosco La Esquina"),
            new StructuredCapturedValue(faults, Choices: [new StructuredChosenOption(cold, "Frío")]),
            new StructuredCapturedValue(supplier, Choices: [new StructuredChosenOption(deltaId, "Delta", suppliersId, "P2")]),
        ]);
        await CaptureAsync(hostServices, clock, tenantId, formId, versionId, StructuredRecipient.Member(ownerId),
            FirstRecordUtc.AddDays(2).AddHours(2), [new StructuredCapturedValue(customer, Text: "Panadería Sol")]);

        // La lista de quien ve respuestas (B10), con un vacío y un tamaño de página que no existe.
        await GetAsync("Formularios con sus respuestas", OverviewPath, OverviewPath);
        await GetAsync("Formularios con sus respuestas sin coincidencias", OverviewPath, OverviewPath + "?search=Inventario");
        await GetAsync("Formularios con sus respuestas con un tamaño de página inválido", OverviewPath, OverviewPath + "?pageSize=7");

        await GetAsync("Columnas de las respuestas", ColumnsPath, Url(formId, "/columns"));
        await GetAsync("Columnas de un formulario que nunca se publicó", ColumnsPath, Url(neverPublishedId, "/columns"));
        await GetAsync("Columnas de un formulario que no existe", ColumnsPath, Url(Guid.NewGuid(), "/columns"));

        // Los filtros van en el cuerpo: una opción de Fallas, un rango sin respuestas, una pregunta que no existe y una búsqueda larga.
        var withCold = new { conditions = new[] { new { fieldId = faults, @operator = FormConditionOperators.AnyOf, values = new[] { cold.ToString("D") } } } };
        var october = new { received = new { fromUtc = new DateTime(2026, 10, 1, 3, 0, 0, DateTimeKind.Utc), toUtc = new DateTime(2026, 11, 1, 3, 0, 0, DateTimeKind.Utc) } };
        var november = new { received = new { fromUtc = new DateTime(2026, 11, 2, 3, 0, 0, DateTimeKind.Utc), toUtc = new DateTime(2026, 11, 5, 3, 0, 0, DateTimeKind.Utc) } };
        var unknown = new { conditions = new[] { new { fieldId = Guid.NewGuid(), @operator = FormConditionOperators.Answered } } };
        var tooLong = new { search = new string('b', 101) };

        await PostAsync("Planilla de respuestas", SearchPath, Url(formId, "/search"), new { });
        await PostAsync("Planilla filtrada por una opción y ordenada por un dato del catálogo", SearchPath, Url(formId, "/search"),
            new { filters = withCold, sort = "-catalogField", sortFieldId = supplier, sortCatalogFieldId = plazoFieldId });
        await PostAsync("Planilla sin respuestas en el rango", SearchPath, Url(formId, "/search"), new { filters = october });
        await PostAsync("Planilla con un tamaño de página inválido", SearchPath, Url(formId, "/search"), new { pageSize = 7 });
        await PostAsync("Planilla con una condición sobre una pregunta que no existe", SearchPath, Url(formId, "/search"),
            new { filters = unknown });
        await PostAsync("Planilla de un formulario que no existe", SearchPath, Url(Guid.NewGuid(), "/search"), new { });

        await PostAsync("Conteos de los filtros", FacetsPath, Url(formId, "/facets"),
            new { dimensions = new[] { "company", "respondent", "version", $"field:{faults:D}", $"field:{supplier:D}" } });
        await PostAsync("Conteos de los filtros con una búsqueda demasiado larga", FacetsPath, Url(formId, "/facets"),
            new { filters = tooLong, dimensions = new[] { "respondent" } });
        await PostAsync("Conteos de los filtros con una condición sobre una pregunta que no existe", FacetsPath, Url(formId, "/facets"),
            new { filters = unknown, dimensions = new[] { "respondent" } });
        await PostAsync("Conteos de los filtros de un formulario que no existe", FacetsPath, Url(Guid.NewGuid(), "/facets"),
            new { dimensions = new[] { "respondent" } });

        await PostAsync("Opciones de un filtro", FacetOptionsPath, Url(formId, "/facet-options"), new { dimension = "respondent" });
        await PostAsync("Opciones de un filtro con un tamaño de página inválido", FacetOptionsPath, Url(formId, "/facet-options"),
            new { dimension = "respondent", pageSize = 7 });
        await PostAsync("Opciones de un filtro con una condición sobre una pregunta que no existe", FacetOptionsPath,
            Url(formId, "/facet-options"), new { dimension = "respondent", filters = unknown });
        await PostAsync("Opciones de un filtro de un formulario que no existe", FacetOptionsPath, Url(Guid.NewGuid(), "/facet-options"),
            new { dimension = "respondent" });

        await GetAsync("Detalle de una respuesta", RecordPath, Url(formId, $"/{first}"));
        await GetAsync("Detalle de una respuesta de un formulario que no existe", RecordPath, Url(Guid.NewGuid(), $"/{first}"));
        await GetAsync("Detalle de una respuesta que no existe", RecordPath, Url(formId, $"/{Guid.NewGuid()}"));

        await PostAsync("Anterior y siguiente de una respuesta", NavigationPath, Url(formId, $"/{second}/navigation"), new { });
        await PostAsync("Anterior y siguiente con una búsqueda demasiado larga", NavigationPath, Url(formId, $"/{second}/navigation"),
            new { filters = tooLong });
        await PostAsync("Anterior y siguiente con una condición sobre una pregunta que no existe", NavigationPath,
            Url(formId, $"/{second}/navigation"), new { filters = unknown });
        await PostAsync("Anterior y siguiente de un formulario que no existe", NavigationPath, Url(Guid.NewGuid(), $"/{second}/navigation"),
            new { });
        await PostAsync("Anterior y siguiente de una respuesta que no existe", NavigationPath,
            Url(formId, $"/{Guid.NewGuid()}/navigation"), new { });

        await PostAsync("Tablero de respuestas por día", DashboardPath, Url(formId, "/dashboard"), new { filters = november, period = "Day" });
        await PostAsync("Tablero sin respuestas en el rango", DashboardPath, Url(formId, "/dashboard"), new { filters = october, period = "Week" });
        await PostAsync("Tablero con una versión inválida", DashboardPath, Url(formId, "/dashboard"),
            new { filters = new { versions = new[] { 0 } } });
        await PostAsync("Tablero con una condición sobre una pregunta que no existe", DashboardPath, Url(formId, "/dashboard"),
            new { filters = unknown });
        await PostAsync("Tablero de un formulario que no existe", DashboardPath, Url(Guid.NewGuid(), "/dashboard"), new { });

        await GetAsync("Ajustes del tablero sin guardar", SettingsPath, Settings(formId));
        await PutJsonAsync("Guardar los ajustes del tablero", SettingsPath, Settings(formId),
            new { hiddenCards = new[] { "received" }, countBy = new Dictionary<string, string> { [$"choice:{faults:D}"] = "count" } });
        await GetAsync("Ajustes del tablero guardados", SettingsPath, Settings(formId));
        await PutJsonAsync("Guardar los ajustes del tablero sin sus listas", SettingsPath, Settings(formId), new { });
        await PutJsonAsync("Guardar más de 100 tarjetas ocultas", SettingsPath, Settings(formId), new
        {
            hiddenCards = Enumerable.Range(0, FormDashboardSettings.MaxKeys + 1).Select(index => $"choice:{index}").ToArray(),
            countBy = new Dictionary<string, string>(),
        });
        await GetAsync("Ajustes del tablero de un formulario que no existe", SettingsPath, Settings(Guid.NewGuid()));
        await PutJsonAsync("Guardar los ajustes del tablero de un formulario que no existe", SettingsPath, Settings(Guid.NewGuid()),
            new { hiddenCards = Array.Empty<string>(), countBy = new Dictionary<string, string>() });

        // El Excel: sus errores sí se graban.
        await PostAsync("Exportar las columnas visibles sin nombrarlas", ExportPath, Url(formId, "/export"), new { columns = "Visible" });
        await PostAsync("Exportar con una condición sobre una pregunta que no existe", ExportPath, Url(formId, "/export"),
            new { filters = unknown });
        await PostAsync("Exportar las respuestas de un formulario que no existe", ExportPath, Url(Guid.NewGuid(), "/export"), new { });
        await using (await TakeAsync(tenantId, ownerId, FormWorkLeaseKind.RecordExport))
            await PostAsync("Exportar con otra exportación propia en curso", ExportPath, Url(formId, "/export"), new { });
        await using (await TakeAsync(tenantId, Guid.NewGuid(), FormWorkLeaseKind.Preview))
        await using (await TakeAsync(tenantId, Guid.NewGuid(), FormWorkLeaseKind.RecordExport))
            await PostAsync("Exportar respuestas con la organización sin lugar", ExportPath, Url(formId, "/export"), new { });
        clock.Stall(TimeSpan.FromMinutes(1));
        try
        {
            await PostAsync("Exportar pasado el plazo", ExportPath, Url(formId, "/export"), new { });
        }
        finally
        {
            clock.Resume();
        }
        using (var file = await _client.PostAsJsonAsync(Url(formId, "/export"), new { }, Ct))
        {
            Assert.True(file.StatusCode == HttpStatusCode.OK, await file.Content.ReadAsStringAsync(Ct));
            Assert.Equal("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", file.Content.Headers.ContentType?.MediaType);
        }

        var readings = await FormsTestData.SeedPublishedFormAsync(factory, tenantId, ownerId, "Lecturas", "LEC",
            FormLimits.MaxExportRecords + 1, FirstRecordUtc);
        await PostAsync("Exportar más de 10.000 respuestas", ExportPath, Url(readings.FormId, "/export"), new { });
    }

    private async Task<Guid> FindFormAsync(string name)
    {
        using var listed = await _client.GetFromJsonAsync<JsonDocument>($"{FormsTestData.Forms}?search={Uri.EscapeDataString(name)}", Ct);
        return listed!.RootElement.GetProperty("items").EnumerateArray()
            .Single(item => item.GetProperty("name").GetString() == name).GetProperty("id").GetGuid();
    }

    /// <summary>Una respuesta que entra por el puerto del canal, recibida en <paramref name="receivedUtc"/>.</summary>
    private static async Task<Guid> CaptureAsync(IServiceProvider services, ControllableClock clock, Guid tenantId, Guid formId,
        Guid versionId, StructuredRecipient respondent, DateTime receivedUtc, IReadOnlyList<StructuredCapturedValue> values,
        IReadOnlyList<StructuredCapturedFile>? files = null)
    {
        clock.Freeze(new DateTimeOffset(receivedUtc));
        try
        {
            await using var scope = services.CreateAsyncScope();
            scope.ServiceProvider.GetRequiredService<ITenantAccessInitializer>().SetFromAccess(tenantId, TenantKind.Business);
            var captured = await scope.ServiceProvider.GetRequiredService<IStructuredRecordSink>().CaptureAsync(
                new StructuredRecordCapture($"whatsapp:{Guid.CreateVersion7():D}", formId, versionId, respondent,
                    receivedUtc.AddMinutes(-2), values, "es-AR")
                { Files = files ?? [] }, Ct);
            Assert.True(captured.IsSuccess, captured.IsFailure ? captured.Error.Code : null);
            return captured.Value.RecordId;
        }
        finally
        {
            clock.Unfreeze();
        }
    }

    private static async Task NameOwnerAndTurnOnWhatsAppAsync(IServiceProvider services, Guid tenantId, Guid ownerId)
    {
        await using var scope = services.CreateAsyncScope();
        var provider = scope.ServiceProvider;
        var saved = await provider.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
        {
            await provider.GetRequiredService<IUserRepository>().FillMissingProfileNamesAsync(ownerId, "Laura", "Ríos", ct);
            provider.GetRequiredService<ITenantFeatureRepository>().Add(
                TenantFeature.Create(tenantId, WhatsAppFeature.Key, true, TenantFeatureSource.Manual, null).Value);
            provider.GetRequiredService<ISecurityEventRepository>().Add(SecurityEvent.ForTenantFeatures(AuditActorKind.System, Guid.Empty,
                tenantId, "Forms examples fixture", provider.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime));
            return Result.Success();
        }, CommitPolicy.OnSuccess, Ct);
        Assert.True(saved.IsSuccess, saved.IsFailure ? saved.Error.Code : null);
    }

    private static async Task<Guid> AddCustomerAsync(IServiceProvider services, Guid tenantId, string name)
    {
        await using var scope = services.CreateAsyncScope();
        using var tenant = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(tenantId);
        var customer = WhatsAppCustomer.Create(PhoneNumber.Create(WhatsAppAttentionJourney.NewPhone()).Value, FirstRecordUtc);
        customer.Rename(name);
        var saved = await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
        {
            scope.ServiceProvider.GetRequiredService<IWhatsAppCustomerRepository>().Add(customer);
            return Task.FromResult(Result.Success());
        }, CommitPolicy.OnSuccess, Ct);
        Assert.True(saved.IsSuccess, saved.IsFailure ? saved.Error.Code : null);
        return customer.Id;
    }

    private async Task PutJsonAsync(string name, string path, string url, object body)
    {
        using var response = await _client.PutAsJsonAsync(url, body, Ct);
        await _recorder.RecordAsync(name, "PUT", path, response, Ct);
    }
}
