using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace ArquitecturaBaseMultitenant.ArchitectureTests;

/// <summary>
/// La guarda de los ejemplos de una corrida real (api-http, desde la E12) para Formularios: cada respuesta JSON de éxito de cada ruta
/// y cada error de negocio que documenta openapi.json en <c>x-error-codes</c> tienen su ejemplo en
/// <c>docs/contracts/examples/forms.json</c>, que graba <c>FormsContractExamplesTests</c> y el front valida con zod estricto. Los
/// errores del núcleo que dan todas las rutas igual (401, 403, el 404 del módulo apagado, la idempotencia y el 500) no piden ejemplo.
/// Un error declarado con su campo que corta el validador (más de 20 campos, KAN-163) llega como <c>Validation.Failed</c> con su
/// texto en ese campo: ese ejemplo también cuenta como el suyo.
/// </summary>
public sealed class FormsContractExamplesCoverageTests
{
    private const string Prefix = "/api/organization/forms";
    private const string PlatformSettings = "/api/platform/forms/settings";
    private const string ExamplesFile = "forms.json";
    private const string Entry = "GET " + Prefix + "/{id}/entry";
    private const string EntryOptions = Entry + "/questions/{fieldId}/options";
    private const string E20EntryExample = "E20 B8: graba los ejemplos de lectura conectados en B2.";
    private const string EntrySubmit = "POST " + Prefix + "/{id}/records";
    private const string E20SubmitExample = "E20 B8: graba los ejemplos del envío multipart conectado en B4.";

    private const string E20OwnExample = "E20 B8: graba los ejemplos del listado y las respuestas propias conectados en B6.";

    /// <summary>
    /// Lo que ninguna corrida puede dar todavía, con su motivo: un código en todas sus rutas, o una sola respuesta con la forma
    /// «MÉTODO ruta status código». La tarea que lo produce graba su ejemplo y lo saca de acá.
    /// </summary>
    private static readonly Dictionary<string, string> NotReachableYet = new(StringComparer.Ordinal)
    {
        ["POST /api/organization/forms 400 Forms.Draft.RecipientFilterInvalid"] = "E16 B7: filtro de una pregunta que no sirve, en questions.{i}.recipientFilters.{j} (K1 publica el código)",
        ["PUT /api/organization/forms/{id}/draft 400 Forms.Draft.RecipientFilterInvalid"] = "E16 B7: filtro de una pregunta que no sirve, en questions.{i}.recipientFilters.{j} (K1 publica el código)",
        ["POST /api/organization/forms/{id}/publications 400 Forms.Draft.RecipientFilterInvalid"] = "E16 B7: filtro de una pregunta que no sirve, en questions.{i}.recipientFilters.{j} (K1 publica el código)",
        ["Forms.Draft.RecipientFilterForCustomers"] = "E16 B7: filtro según quien lo recibe en un formulario solo para clientes (K1 publica el código)",
        ["Forms.Draft.DependentListInvalid"] = "E20 B8: ejemplo de una dependencia inválida.",
        ["Forms.Draft.DependentListForCustomers"] = "E20 B8: ejemplo de dependencia en formulario solo para clientes.",
        ["Forms.Draft.AppOnlyForCustomers"] = "E20 B8: ejemplo de publicación en la app para clientes.",
        ["POST /api/organization/forms/{id}/publications 200"] = "E20 B8: publicación local sin trabajo en WhatsApp.",
        ["Forms.Record.LocationInvalid"] = "E20 B9: ejemplo de ubicación rechazada al enviar.",
        [Entry + " 200"] = E20EntryExample,
        [Entry + " 404 Forms.Definition.NotFound"] = E20EntryExample,
        [Entry + " 403 Forms.Record.NotAllowed"] = E20EntryExample,
        [Entry + " 409 Forms.Definition.NotPublished"] = E20EntryExample,
        [Entry + " 409 Forms.Entry.Deactivated"] = E20EntryExample,
        [Entry + " 409 Forms.Entry.NotForEmployees"] = E20EntryExample,
        [EntryOptions + " 200"] = E20EntryExample,
        [EntryOptions + " 404 Forms.Definition.NotFound"] = E20EntryExample,
        [EntryOptions + " 400 Validation.Failed"] = E20EntryExample,
        [EntryOptions + " 403 Forms.Record.NotAllowed"] = E20EntryExample,
        [EntryOptions + " 409 Forms.Definition.NotPublished"] = E20EntryExample,
        [EntryOptions + " 409 Forms.Entry.Deactivated"] = E20EntryExample,
        [EntryOptions + " 409 Forms.Entry.NotForEmployees"] = E20EntryExample,
        [EntryOptions + " 404 Forms.Entry.QuestionNotFound"] = E20EntryExample,
        [EntryOptions + " 409 Forms.Offer.CatalogUnavailable"] = E20EntryExample,
        [EntryOptions + " 409 Forms.Offer.PresentationInvalid"] = E20EntryExample,
        [EntryOptions + " 409 Forms.Offer.FilterUnavailable"] = E20EntryExample,
        [EntryOptions + " 409 Forms.Offer.RecipientDataMissing"] = E20EntryExample,
        [EntrySubmit + " 201"] = E20SubmitExample,
        [EntrySubmit + " 404 Forms.Definition.NotFound"] = E20SubmitExample,
        [EntrySubmit + " 400 Validation.Failed"] = E20SubmitExample,
        [EntrySubmit + " 403 Forms.Record.NotAllowed"] = E20SubmitExample,
        [EntrySubmit + " 409 Forms.Definition.NotPublished"] = E20SubmitExample,
        [EntrySubmit + " 409 Forms.Entry.Deactivated"] = E20SubmitExample,
        [EntrySubmit + " 409 Forms.Entry.NotForEmployees"] = E20SubmitExample,
        [EntrySubmit + " 409 Forms.Entry.VersionChanged"] = E20SubmitExample,
        [EntrySubmit + " 409 Forms.Record.ReplayConflict"] = E20SubmitExample,
        [EntrySubmit + " 404 Forms.Record.NotFound"] = E20SubmitExample,
        [EntrySubmit + " 409 Forms.Record.OptionWithdrawn"] = E20SubmitExample,
        [EntrySubmit + " 409 Forms.Offer.RecipientDataMissing"] = E20SubmitExample,
        [EntrySubmit + " 413 Forms.Entry.TooLarge"] = E20SubmitExample,
        [EntrySubmit + " 429 Forms.Entry.UploadBusy"] = E20SubmitExample,
        [EntrySubmit + " 429 Forms.Entry.UploadQueueFull"] = E20SubmitExample,
        [EntrySubmit + " 400 Forms.Entry.UploadTimedOut"] = E20SubmitExample,
        [EntrySubmit + " 400 Forms.Entry.AnswersInvalid"] = E20SubmitExample,
        ["GET " + Prefix + "/entry 200"] = E20OwnExample,
        ["GET " + Prefix + "/entry 400 Validation.Failed"] = E20OwnExample,
        ["GET " + Prefix + "/entry 403 Forms.Record.NotAllowed"] = E20OwnExample,
        ["GET " + Prefix + "/{id}/own-records/columns 200"] = E20OwnExample,
        ["GET " + Prefix + "/{id}/own-records/columns 404 Forms.Definition.NotFound"] = E20OwnExample,
        ["GET " + Prefix + "/{id}/own-records/columns 403 Forms.Record.NotAllowed"] = E20OwnExample,
        ["POST " + Prefix + "/{id}/own-records/search 200"] = E20OwnExample,
        ["POST " + Prefix + "/{id}/own-records/search 400 Validation.Failed"] = E20OwnExample,
        ["POST " + Prefix + "/{id}/own-records/search 404 Forms.Definition.NotFound"] = E20OwnExample,
        ["POST " + Prefix + "/{id}/own-records/search 400 Forms.RecordFilter.Invalid"] = E20OwnExample,
        ["POST " + Prefix + "/{id}/own-records/search 403 Forms.Record.NotAllowed"] = E20OwnExample,
        ["POST " + Prefix + "/{id}/own-records/facets 200"] = E20OwnExample,
        ["POST " + Prefix + "/{id}/own-records/facets 400 Validation.Failed"] = E20OwnExample,
        ["POST " + Prefix + "/{id}/own-records/facets 404 Forms.Definition.NotFound"] = E20OwnExample,
        ["POST " + Prefix + "/{id}/own-records/facets 400 Forms.RecordFilter.Invalid"] = E20OwnExample,
        ["POST " + Prefix + "/{id}/own-records/facets 403 Forms.Record.NotAllowed"] = E20OwnExample,
        ["POST " + Prefix + "/{id}/own-records/facet-options 200"] = E20OwnExample,
        ["POST " + Prefix + "/{id}/own-records/facet-options 400 Validation.Failed"] = E20OwnExample,
        ["POST " + Prefix + "/{id}/own-records/facet-options 404 Forms.Definition.NotFound"] = E20OwnExample,
        ["POST " + Prefix + "/{id}/own-records/facet-options 400 Forms.RecordFilter.Invalid"] = E20OwnExample,
        ["POST " + Prefix + "/{id}/own-records/facet-options 403 Forms.Record.NotAllowed"] = E20OwnExample,
        ["GET " + Prefix + "/{id}/own-records/{recordId} 200"] = E20OwnExample,
        ["GET " + Prefix + "/{id}/own-records/{recordId} 404 Forms.Definition.NotFound"] = E20OwnExample,
        ["GET " + Prefix + "/{id}/own-records/{recordId} 404 Forms.Record.NotFound"] = E20OwnExample,
        ["GET " + Prefix + "/{id}/own-records/{recordId} 403 Forms.Record.NotAllowed"] = E20OwnExample,
        ["POST " + Prefix + "/{id}/own-records/{recordId}/navigation 200"] = E20OwnExample,
        ["POST " + Prefix + "/{id}/own-records/{recordId}/navigation 400 Validation.Failed"] = E20OwnExample,
        ["POST " + Prefix + "/{id}/own-records/{recordId}/navigation 404 Forms.Definition.NotFound"] = E20OwnExample,
        ["POST " + Prefix + "/{id}/own-records/{recordId}/navigation 400 Forms.RecordFilter.Invalid"] = E20OwnExample,
        ["POST " + Prefix + "/{id}/own-records/{recordId}/navigation 404 Forms.Record.NotFound"] = E20OwnExample,
        ["POST " + Prefix + "/{id}/own-records/{recordId}/navigation 403 Forms.Record.NotAllowed"] = E20OwnExample,
        ["GET " + Prefix + "/{id}/own-records/{recordId}/files/{fileId}/thumbnail 404 Forms.Record.FileNotFound"] = E20OwnExample,
        ["GET " + Prefix + "/{id}/own-records/{recordId}/files/{fileId}/content 404 Forms.Record.FileNotFound"] = E20OwnExample,
    };

    [Fact]
    public void Every_forms_response_and_business_error_has_an_example_of_a_real_run()
    {
        if (HarnessStage.ClosedStages.Contains(20))
            Assert.DoesNotContain(NotReachableYet, entry => entry.Value.StartsWith("E20 ", StringComparison.Ordinal));

        using var openApi = Read("openapi.json");
        using var examples = Read("examples", ExamplesFile);

        var missing = Missing(openApi.RootElement, examples.RootElement);

        Assert.True(missing.Length == 0, $"Sin ejemplo en docs/contracts/examples/{ExamplesFile} (correr FormsContractExamplesTests):\n"
            + string.Join('\n', missing));
    }

    [Fact]
    public void Every_forms_example_answers_a_response_that_openapi_declares()
    {
        using var openApi = Read("openapi.json");
        using var examples = Read("examples", ExamplesFile);
        var paths = openApi.RootElement.GetProperty("paths");

        var undeclared = examples.RootElement.GetProperty("examples").EnumerateArray()
            .Where(example => !(paths.TryGetProperty(example.GetProperty("path").GetString()!, out var item)
                && item.TryGetProperty(example.GetProperty("method").GetString()!.ToLowerInvariant(), out var operation)
                && operation.GetProperty("responses").TryGetProperty(example.GetProperty("status").GetInt32().ToString(CultureInfo.InvariantCulture), out _)))
            .Select(example => example.GetProperty("name").GetString())
            .ToArray();

        Assert.Empty(undeclared);
    }

    [Theory]
    [InlineData(ExamplesFile, Prefix + "/{id}/publication-checks", "code", "Forms.Draft.RowsEmpty")]
    [InlineData(ExamplesFile, Prefix + "/{id}/publication-checks", "code", "WhatsApp.Flow.ConditionNotSupported")]
    [InlineData(ExamplesFile, Prefix + "/{id}/publication-checks", "code", "WhatsApp.Flow.RowsMinimumOverLimit")]
    [InlineData(ExamplesFile, Prefix + "/{id}/publications/{publicationId}", "errorCode", "WhatsApp.Flow.ValidationUnlocated")]
    [InlineData("whatsapp-form-logic.json", "/api/organization/whatsapp/customers/conversations/{id}", "errorCode", "Forms.Record.RowsInvalid")]
    public void Every_embedded_logic_error_has_an_example_of_a_real_run(string file, string path, string property, string code)
    {
        using var examples = Read("examples", file);
        Assert.Contains(examples.RootElement.GetProperty("examples").EnumerateArray(), example =>
            example.GetProperty("path").GetString() == path && example.GetProperty("status").GetInt32() == 200
            && example.TryGetProperty("body", out var body) && ContainsCode(body, property, code));
    }

    private static bool ContainsCode(JsonElement value, string property, string code) => value.ValueKind switch
    {
        JsonValueKind.Array => value.EnumerateArray().Any(child => ContainsCode(child, property, code)),
        JsonValueKind.Object => value.EnumerateObject().Any(child =>
            (child.NameEquals(property) && child.Value.ValueKind == JsonValueKind.String && child.Value.GetString() == code)
            || ContainsCode(child.Value, property, code)),
        _ => false,
    };


    [Fact]
    public void Guard_detects_a_missing_success_and_a_missing_business_error_and_accepts_them_when_recorded()
    {
        using var openApi = JsonDocument.Parse("""
            {"paths":{"/api/organization/forms/catalogs/{id}":{"get":{
              "responses":{"200":{"content":{"application/json":{}}},"404":{"content":{"application/problem+json":{}}}},
              "x-error-codes":[{"status":404,"code":"Http.NotFound"},{"status":404,"code":"Forms.Catalog.NotFound"}]}}}}
            """);
        using var none = JsonDocument.Parse("""{"examples":[]}""");
        using var both = JsonDocument.Parse("""
            {"examples":[
              {"method":"GET","path":"/api/organization/forms/catalogs/{id}","status":200,"body":{}},
              {"method":"GET","path":"/api/organization/forms/catalogs/{id}","status":404,"body":{"code":"Forms.Catalog.NotFound"}}]}
            """);

        Assert.Equal(["GET /api/organization/forms/catalogs/{id} 200", "GET /api/organization/forms/catalogs/{id} 404 Forms.Catalog.NotFound"],
            Missing(openApi.RootElement, none.RootElement));
        Assert.Empty(Missing(openApi.RootElement, both.RootElement));
    }

    [Fact]
    public void Guard_accepts_a_field_error_inside_a_validation_example_only_with_its_text_in_its_field()
    {
        using var openApi = JsonDocument.Parse("""
            {"paths":{"/api/organization/forms/catalogs/{id}":{"put":{
              "responses":{"400":{"content":{"application/problem+json":{}}}},
              "x-error-codes":[
                {"status":400,"code":"Forms.Catalog.TooManyFields","field":"fields","es":"Llegó a 20 campos.","en":"It reached 20 fields."},
                {"status":400,"code":"Forms.Catalog.DuplicateCode","field":"items.{i}.code","es":"Ese código ya está.","en":"That code is taken."}]}}}}
            """);
        static JsonDocument Validation(string errors) => JsonDocument.Parse("""
            {"examples":[{"method":"PUT","path":"/api/organization/forms/catalogs/{id}","status":400,
              "body":{"code":"Validation.Failed","errors":
            """ + errors + "}}]}");
        const string TooMany = "PUT /api/organization/forms/catalogs/{id} 400 Forms.Catalog.TooManyFields";
        const string Duplicate = "PUT /api/organization/forms/catalogs/{id} 400 Forms.Catalog.DuplicateCode";

        using var both = Validation("""{"fields":["Llegó a 20 campos."],"items.3.code":["That code is taken."]}""");
        using var otherText = Validation("""{"fields":["Revisá los campos marcados."],"items.3.code":["Ese código ya está."]}""");
        using var otherField = Validation("""{"name":["Llegó a 20 campos."],"items.3.text":["Ese código ya está."]}""");

        Assert.Empty(Missing(openApi.RootElement, both.RootElement));
        Assert.Equal([TooMany], Missing(openApi.RootElement, otherText.RootElement));
        Assert.Equal([TooMany, Duplicate], Missing(openApi.RootElement, otherField.RootElement));
    }

    private static string[] Missing(JsonElement openApi, JsonElement examples)
    {
        var recorded = new HashSet<string>(StringComparer.Ordinal);
        var validationTexts = new List<(string Response, string Field, string Text)>();
        foreach (var example in examples.GetProperty("examples").EnumerateArray())
        {
            var response = Key(example.GetProperty("method").GetString()!, example.GetProperty("path").GetString()!,
                example.GetProperty("status").GetInt32(), null);
            recorded.Add(response);
            if (!example.TryGetProperty("body", out var body) || body.ValueKind != JsonValueKind.Object || !body.TryGetProperty("code", out var code))
                continue;
            recorded.Add(response + " " + code.GetString());
            if (code.GetString() == "Validation.Failed" && body.TryGetProperty("errors", out var fieldErrors) && fieldErrors.ValueKind == JsonValueKind.Object)
                foreach (var field in fieldErrors.EnumerateObject().Where(field => field.Value.ValueKind == JsonValueKind.Array))
                    validationTexts.AddRange(field.Value.EnumerateArray().Where(text => text.ValueKind == JsonValueKind.String)
                        .Select(text => (response, field.Name, text.GetString()!)));
        }
        var missing = new List<string>();
        var placeholders = ClosedStageNo501ContractTests.TemporaryPlaceholdersWithoutLeadingSlash().ToHashSet(StringComparer.Ordinal);
        foreach (var path in openApi.GetProperty("paths").EnumerateObject()
                     .Where(path => path.Name == Prefix || path.Name == PlatformSettings || path.Name.StartsWith(Prefix + "/", StringComparison.Ordinal)))
            foreach (var operation in path.Value.EnumerateObject())
            {
                var method = operation.Name.ToUpperInvariant();
                var responses = operation.Value.GetProperty("responses");
                // La guarda de las etapas abiertas comprueba que la acción aún no está conectada. Una vez conectada, exige ejemplos.
                if (responses.TryGetProperty("501", out _) && placeholders.Contains(method + " " + path.Name.TrimStart('/')))
                    continue;
                foreach (var response in responses.EnumerateObject())
                {
                    if (!response.Name.StartsWith('2') || !response.Value.TryGetProperty("content", out var content)
                        || !content.EnumerateObject().Any(type => type.Name.EndsWith("json", StringComparison.Ordinal))) continue;
                    var key = Key(method, path.Name, int.Parse(response.Name, CultureInfo.InvariantCulture), null);
                    if (!NotReachableYet.ContainsKey(key) && !recorded.Contains(key)) missing.Add(key);
                }
                if (!operation.Value.TryGetProperty("x-error-codes", out var errors)) continue;
                foreach (var error in errors.EnumerateArray())
                {
                    var code = error.GetProperty("code").GetString()!;
                    var key = Key(method, path.Name, error.GetProperty("status").GetInt32(), code);
                    if (!IsBusiness(code) || NotReachableYet.ContainsKey(code) || NotReachableYet.ContainsKey(key)) continue;
                    if (!recorded.Contains(key) && !InValidation(error, Key(method, path.Name, error.GetProperty("status").GetInt32(), null), validationTexts)
                        && !missing.Contains(key, StringComparer.Ordinal)) missing.Add(key);
                }
            }
        return [.. missing];
    }

    /// <summary>
    /// Un error declarado con su campo está grabado si un <c>Validation.Failed</c> de esa ruta y ese status trae, en ese campo, el
    /// texto declarado en es o en. Un <c>{i}</c> o <c>{fieldId}</c> del campo vale por cualquier segmento.
    /// </summary>
    private static bool InValidation(JsonElement error, string response, List<(string Response, string Field, string Text)> validationTexts)
    {
        if (!error.TryGetProperty("field", out var declared) || declared.ValueKind != JsonValueKind.String) return false;
        var field = new Regex("^" + string.Join(@"\.", declared.GetString()!.Split('.')
            .Select(part => part.StartsWith('{') && part.EndsWith('}') ? "[^.]+" : Regex.Escape(part))) + "$", RegexOptions.CultureInvariant);
        string?[] texts = [error.TryGetProperty("es", out var es) ? es.GetString() : null, error.TryGetProperty("en", out var en) ? en.GetString() : null];
        return validationTexts.Any(entry => entry.Response == response && field.IsMatch(entry.Field) && texts.Contains(entry.Text));
    }

    private static bool IsBusiness(string code) =>
        code.StartsWith("Forms.", StringComparison.Ordinal)
        || code is "General.ConcurrencyConflict" or "Validation.Failed" or "WhatsApp.Flow.PreviewUnavailable";

    private static string Key(string method, string path, int status, string? code) =>
        $"{method} {path} {status}" + (code is null ? "" : " " + code);

    private static JsonDocument Read(params string[] parts) =>
        JsonDocument.Parse(File.ReadAllText(Path.Combine([SolutionRoot.FullPath, "docs", "contracts", .. parts])));
}
