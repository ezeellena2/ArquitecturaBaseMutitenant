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
    private const string ExamplesFile = "forms.json";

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
        // El ciclo de vida (E17): K1 publica las rutas con 501; B12 graba sus ejemplos de una corrida real y los saca de acá.
        ["Forms.Definition.AlreadyDeactivated"] = "E17 B3/B12: dar de baja uno ya dado de baja (501 en K1)",
        ["Forms.Definition.NotPublished"] = "E17 B3/B12: dar de baja uno sin versión activa (501 en K1)",
        ["Forms.Definition.HasRecords"] = "E17 B5/B12: borrar uno con respuestas (501 en K1)",
        ["Forms.Definition.HasOpenSends"] = "E17 B5/B12: borrar uno con envíos abiertos (501 en K1)",
        ["GET /api/organization/forms/{id}/lifecycle 200"] = "E17 B12: lo que muestran los diálogos (501 en K1)",
        ["GET /api/organization/forms/{id}/lifecycle 404 Forms.Definition.NotFound"] = "E17 B12: lifecycle de un formulario inexistente (501 en K1)",
        ["POST /api/organization/forms/{id}/deactivation 200"] = "E17 B3/B12: dar de baja (501 en K1)",
        ["POST /api/organization/forms/{id}/deactivation 404 Forms.Definition.NotFound"] = "E17 B3/B12: dar de baja uno inexistente (501 en K1)",
        ["POST /api/organization/forms/{id}/deactivation 409 Forms.Publication.InProgress"] = "E17 B3/B12: dar de baja con una publicación abierta (501 en K1)",
        ["DELETE /api/organization/forms/{id} 400 Validation.Failed"] = "E17 B5/B12: borrar sin version (501 en K1)",
        ["DELETE /api/organization/forms/{id} 404 Forms.Definition.NotFound"] = "E17 B5/B12: borrar uno inexistente (501 en K1)",
        ["DELETE /api/organization/forms/{id} 409 Forms.Publication.InProgress"] = "E17 B5/B12: borrar con una publicación abierta (501 en K1)",
        ["DELETE /api/organization/forms/{id} 409 General.ConcurrencyConflict"] = "E17 B5/B12: borrar con otra version (501 en K1)",
        ["GET /api/organization/forms/{id}/copy-proposal 200"] = "E17 B6/B12: propuesta de copia (501 en K1)",
        ["GET /api/organization/forms/{id}/copy-proposal 404 Forms.Definition.NotFound"] = "E17 B6/B12: propuesta de copia de uno inexistente (501 en K1)",
        ["POST /api/organization/forms/{id}/copies 201"] = "E17 B6/B12: copiar (501 en K1)",
        ["POST /api/organization/forms/{id}/copies 400 Validation.Failed"] = "E17 B6/B12: validación al copiar (501 en K1)",
        ["POST /api/organization/forms/{id}/copies 400 Forms.Definition.PrefixInvalid"] = "E17 B6/B12: prefijo inválido al copiar (501 en K1)",
        ["POST /api/organization/forms/{id}/copies 404 Forms.Definition.NotFound"] = "E17 B6/B12: copiar uno inexistente (501 en K1)",
        ["POST /api/organization/forms/{id}/copies 409 Forms.Definition.PrefixTaken"] = "E17 B6/B12: prefijo ocupado al copiar (501 en K1)",
    };

    [Fact]
    public void Every_forms_response_and_business_error_has_an_example_of_a_real_run()
    {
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
        foreach (var path in openApi.GetProperty("paths").EnumerateObject()
                     .Where(path => path.Name == Prefix || path.Name.StartsWith(Prefix + "/", StringComparison.Ordinal)))
            foreach (var operation in path.Value.EnumerateObject())
            {
                var method = operation.Name.ToUpperInvariant();
                foreach (var response in operation.Value.GetProperty("responses").EnumerateObject())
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
