using System.Net.Http.Json;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Forms;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Forms;

/// <summary>
/// E16 · B12: los ejemplos de los datos de las personas, al final de la corrida para no cambiar los de antes. Se graban el listado
/// vacío y con datos, el alta de uno de catálogo y uno de texto, guardar un dato, la tabla de valores, las listas para elegir, la
/// pestaña «Datos» de Ana Gómez y guardar sus valores, cada uno con sus errores; el dato en uso lo deja un borrador que lo filtra, y
/// el tope de 20 se llena sin grabar.
/// </summary>
public sealed partial class FormsContractExamplesTests
{
    private const string DataRoot = FormsTestData.Forms + "/person-data";
    private const string DataWithId = DataRoot + "/{id}";
    private const string DataMember = DataRoot + "/members/{memberId}";

    private async Task RecordPersonDataExamplesAsync(Guid tenantId, Guid ownerId, Guid memberId)
    {
        var zones = await FormsTestData.CreateManualAsync(factory, tenantId, "Zonas de venta", ("N", "Norte"), ("S", "Sur"));
        await GetAsync("Datos de las personas sin ninguno", DataRoot, DataRoot);
        await GetAsync("Datos de las personas con un tamaño de página que no existe", DataRoot, DataRoot + "?pageSize=7");
        await GetAsync("Catálogos para la fuente de un dato", DataRoot + "/catalogs", DataRoot + "/catalogs?search=Zonas");
        await GetAsync("Catálogos para la fuente con un tamaño de página que no existe", DataRoot + "/catalogs", DataRoot + "/catalogs?pageSize=7");

        // El alta, con sus errores.
        var zone = await PostAsync("Crear un dato de catálogo", DataRoot, DataRoot,
            new { name = "Zona", type = "Catalog", catalogId = zones.Id }, idempotent: true);
        var zoneId = zone.GetProperty("id").GetGuid();
        var zoneVersion = zone.GetProperty("version").GetUInt32();
        var file = await PostAsync("Crear un dato de texto", DataRoot, DataRoot,
            new { name = "Número de legajo", key = "legajo", type = "Text" }, idempotent: true);
        var fileId = file.GetProperty("id").GetGuid();
        Expect(await PostAsync("Crear un dato sin nombre", DataRoot, DataRoot, new { type = "Text" }, idempotent: true), "Validation.Failed");
        Expect(await PostAsync("Crear un dato con un nombre repetido", DataRoot, DataRoot, new { name = "Zona", type = "Text" }, idempotent: true),
            FormPersonDataErrors.NameDuplicateCode);
        Expect(await PostAsync("Crear un dato con una clave fuera de formato", DataRoot, DataRoot,
            new { name = "Turno", key = "Turno mañana", type = "Text" }, idempotent: true), FormPersonDataErrors.KeyInvalidCode);
        Expect(await PostAsync("Crear un dato con una clave repetida", DataRoot, DataRoot,
            new { name = "Zona comercial", key = "zona", type = "Text" }, idempotent: true), FormPersonDataErrors.KeyDuplicateCode);
        Expect(await PostAsync("Crear un dato con un catálogo que no sirve", DataRoot, DataRoot,
            new { name = "Región", type = "Catalog", catalogId = Guid.NewGuid() }, idempotent: true), FormPersonDataErrors.SourceInvalidCode);

        // Guardar un dato, con sus errores.
        var fileUrl = $"{DataRoot}/{fileId}";
        var renamed = await PutDataAsync("Guardar un dato", DataWithId, fileUrl,
            new { name = "Legajo", type = "Text", isActive = true, version = file.GetProperty("version").GetUInt32() });
        var fileVersion = renamed.GetProperty("version").GetUInt32();
        Expect(await PutDataAsync("Guardar un dato sin su versión", DataWithId, fileUrl, new { name = "Legajo", type = "Text", isActive = true }),
            "Validation.Failed");
        Expect(await PutDataAsync("Guardar un dato con una versión vieja", DataWithId, fileUrl,
            new { name = "Legajo", type = "Text", isActive = true, version = file.GetProperty("version").GetUInt32() }), "General.ConcurrencyConflict");
        Expect(await PutDataAsync("Guardar un dato que no está", DataWithId, $"{DataRoot}/{Guid.NewGuid()}",
            new { name = "Legajo", type = "Text", isActive = true, version = fileVersion }), FormPersonDataErrors.NotFoundCode);
        Expect(await PutDataAsync("Guardar un dato con un nombre repetido", DataWithId, fileUrl,
            new { name = "Zona", type = "Text", isActive = true, version = fileVersion }), FormPersonDataErrors.NameDuplicateCode);
        Expect(await PutDataAsync("Guardar un dato con un catálogo que no sirve", DataWithId, $"{DataRoot}/{zoneId}",
            new { name = "Zona", type = "Catalog", catalogId = Guid.NewGuid(), isActive = true, version = zoneVersion }),
            FormPersonDataErrors.SourceInvalidCode);
        await GetAsync("Datos de las personas", DataRoot, DataRoot);

        // Las listas para elegir.
        await GetAsync("Datos para un filtro", DataRoot + "/options", DataRoot + "/options");
        await GetAsync("Datos para un filtro con un tamaño de página que no existe", DataRoot + "/options", DataRoot + "/options?pageSize=7");
        var choices = await GetAsync("Opciones de un dato", DataWithId + "/options", $"{DataRoot}/{zoneId}/options");
        var north = choices.GetProperty("items")[0].GetProperty("id").GetGuid();
        await GetAsync("Opciones de un dato con un tamaño de página que no existe", DataWithId + "/options", $"{DataRoot}/{zoneId}/options?pageSize=7");
        await GetAsync("Opciones de un dato de texto", DataWithId + "/options", $"{DataRoot}/{fileId}/options");

        // La pestaña «Datos» de una persona y guardar sus valores, con sus errores.
        var memberUrl = $"{DataRoot}/members/{memberId}";
        await GetAsync("Datos de una persona sin valores", DataMember, memberUrl);
        await GetAsync("Datos de una persona que no está", DataMember, $"{DataRoot}/members/{Guid.NewGuid()}");
        var saved = await PutDataAsync("Guardar los datos de una persona", DataMember, memberUrl,
            new { values = new Dictionary<Guid, string?> { [zoneId] = north.ToString("D"), [fileId] = "A-1024" }, version = (uint?)null });
        var valuesVersion = saved.GetProperty("version").GetUInt32();
        Expect(await PutDataAsync("Guardar los datos de una persona sin el cambio", DataMember, memberUrl, new { version = valuesVersion }),
            "Validation.Failed");
        Expect(await PutDataAsync("Guardar una opción que no es de su fuente", DataMember, memberUrl,
            new { values = new Dictionary<Guid, string?> { [zoneId] = Guid.NewGuid().ToString("D") }, version = valuesVersion }),
            FormPersonDataErrors.ValueInvalidCode);
        Expect(await PutDataAsync("Guardar los datos de una persona con una versión vieja", DataMember, memberUrl,
            new { values = new Dictionary<Guid, string?> { [fileId] = "A-2048" }, version = (uint?)null }), "General.ConcurrencyConflict");
        Expect(await PutDataAsync("Guardar los datos de una persona que no está", DataMember, $"{DataRoot}/members/{Guid.NewGuid()}",
            new { values = new Dictionary<Guid, string?>(), version = (uint?)null }), FormPersonDataErrors.MemberNotFoundCode);
        await GetAsync("Datos de una persona", DataMember, memberUrl);
        await GetAsync("Tabla de los datos de las personas", DataRoot + "/values", $"{DataRoot}/values?sort=attribute&sortAttributeId={zoneId}");
        await GetAsync("Tabla ordenada por un dato que no está", DataRoot + "/values", $"{DataRoot}/values?sort=attribute&sortAttributeId={Guid.NewGuid()}");

        // Cambiar el tipo de un dato con valores pide confirmarlo; uno que filtra un borrador no cambia de tipo.
        object ToText() => new { name = "Zona", type = "Text", isActive = true, version = zoneVersion };
        Expect(await PutDataAsync("Cambiar el tipo de un dato con valores sin confirmarlo", DataWithId, $"{DataRoot}/{zoneId}", ToText()),
            FormPersonDataErrors.ValueRemovalNotConfirmedCode);
        var (formId, _, _) = await FormsTestData.SeedPublishedFormAsync(factory, tenantId, ownerId, "Visitas por zona", "ZON", 0,
            FirstRecordUtc);
        await FormsTestData.UseInDraftAsync(factory, tenantId, formId, zoneId);
        Expect(await PutDataAsync("Cambiar el tipo de un dato en uso", DataWithId, $"{DataRoot}/{zoneId}", ToText()), FormPersonDataErrors.InUseCode);

        // El tope de 20 activos, al crear y al reactivar: uno dado de baja y los que faltan, sin grabar.
        var shift = await FormsTestData.PersonDataAsync(factory, tenantId, ownerId, service => service.CreateAsync(
            new CreateFormPersonDataRequest("Turno", null, FormPersonDataType.Text, null), Ct));
        var shiftVersion = (await FormsTestData.PersonDataAsync(factory, tenantId, ownerId, service => service.UpdateAsync(
            new UpdateFormPersonDataRequest(shift.Id, "Turno", FormPersonDataType.Text, null, false, shift.Version, null), Ct))).Version;
        for (var index = 3; index <= FormPersonDataLimits.MaxActive; index++)
            await FormsTestData.PersonDataAsync(factory, tenantId, ownerId, service => service.CreateAsync(
                new CreateFormPersonDataRequest($"Dato {index}", null, FormPersonDataType.Text, null), Ct));
        Expect(await PostAsync("Crear un dato con 20 activos", DataRoot, DataRoot, new { name = "Turno tarde", type = "Text" }, idempotent: true),
            FormPersonDataErrors.TooManyCode);
        Expect(await PutDataAsync("Reactivar un dato con 20 activos", DataWithId, $"{DataRoot}/{shift.Id}",
            new { name = "Turno", type = "Text", isActive = true, version = shiftVersion }), FormPersonDataErrors.TooManyCode);
    }

    private async Task<JsonElement> PutDataAsync(string name, string path, string url, object body)
    {
        using var response = await _client.PutAsJsonAsync(url, body, Ct);
        return await _recorder.RecordAsync(name, "PUT", path, response, Ct);
    }

    /// <summary>El ejemplo grabado es el error que dice su nombre.</summary>
    private static void Expect(JsonElement problem, string code) =>
        Assert.Equal(code, problem.ValueKind == JsonValueKind.Object && problem.TryGetProperty("code", out var actual) ? actual.GetString() : null);
}
