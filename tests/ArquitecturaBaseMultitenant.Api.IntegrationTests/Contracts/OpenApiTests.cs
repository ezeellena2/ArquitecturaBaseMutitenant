using System.Net;
using System.Text.Json;
using System.Text.Json.Serialization;
using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Api.Json;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using ArquitecturaBaseMultitenant.Application.Models.Auditing;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Contracts;

/// <summary>
/// Comprueba Swagger y la descripción generada de rutas, respuestas y errores. Protege los esquemas que
/// usan los clientes de la API.
/// </summary>
[Collection(DevelopmentHostTestGroup.Name)]
public sealed class OpenApiTests(ApiFactory factory)
{
    [Fact]
    public async Task Input_lengths_ranges_and_audit_categories_are_published_for_client_validation()
    {
        await using var development = factory.WithWebHostBuilder(builder => builder.UseDevelopmentTestOwner());
        using var client = development.CreateClient();
        using var response = await client.GetAsync("/openapi/v1.json", TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        var root = document.RootElement;
        var schemas = root.GetProperty("components").GetProperty("schemas");
        foreach (var (name, field, length) in new[]
        {
            ("UpdatePublicPageHttpRequest", "description", TextLimits.Description),
            ("UpdatePublicPageHttpRequest", "name", TextLimits.OrganizationName),
            ("UpdatePublicPageHttpRequest", "contactEmail", Email.MaxLength),
            ("CreateRoleHttpRequest", "name", TextLimits.ShortName),
            ("UpdateRoleHttpRequest", "description", TextLimits.Description),
            ("BusinessSignupHttpRequest", "firstCompanyName", TextLimits.OrganizationName),
            ("BusinessSignupTaxIdHttpRequest", "number", TextLimits.TaxIdNumber),
            ("LegalDocumentContentHttpRequest", "text", TextLimits.LegalDocument),
            // El borrador de un formulario (269): el botón final sale de su regla de largo; la pregunta y sus opciones, de
            // FormsContractContributor, porque las reglas de ChildRules no llegan solas al contrato.
            ("CreateFormHttpRequest", "submitLabel", FormsTextLimits.SubmitLabel),
            ("UpdateFormDraftHttpRequest", "submitLabel", FormsTextLimits.SubmitLabel),
            ("FormQuestionHttpInput", "label", FormsTextLimits.QuestionLabel),
            ("FormQuestionHttpInput", "help", FormsTextLimits.QuestionHelp),
            ("FormChoiceHttpInput", "label", FormsTextLimits.ChoiceLabel),
        })
            Assert.Equal(length, schemas.GetProperty(name).GetProperty("properties").GetProperty(field).GetProperty("maxLength").GetInt32());
        var maximumOwned = schemas.GetProperty("UpdatePlatformSettingsHttpRequest").GetProperty("properties").GetProperty("maxOwnedOrganizations");
        Assert.Equal(1, maximumOwned.GetProperty("minimum").GetInt32());
        Assert.Equal(50, maximumOwned.GetProperty("maximum").GetInt32());
        Assert.Equal(OrganizationAuditCategories.EntityTypes.Keys,
            root.GetProperty("x-organization-audit-categories").EnumerateArray().Select(value => value.GetString()));
        var category = root.GetProperty("paths").GetProperty("/api/organization/audit").GetProperty("get")
            .GetProperty("parameters").EnumerateArray().Single(parameter => parameter.GetProperty("name").GetString() == "Category");
        Assert.Equal(OrganizationAuditCategories.EntityTypes.Keys,
            category.GetProperty("schema").GetProperty("enum").EnumerateArray().Select(value => value.GetString()));
    }

    [Theory]
    [InlineData("/api/live-notices")]
    [InlineData("/api/platform/live-notices")]
    public async Task Live_notice_endpoints_describe_event_stream_and_problem_details(string path)
    {
        var ct = TestContext.Current.CancellationToken;
        await using var development = factory.WithWebHostBuilder(builder => builder.UseDevelopmentTestOwner());
        using var client = development.CreateClient();
        using var response = await client.GetAsync("/openapi/v1.json", ct);
        response.EnsureSuccessStatusCode();
        using var document = JsonDocument.Parse(await response.Content.ReadAsStreamAsync(ct));
        var responses = document.RootElement.GetProperty("paths").GetProperty(path).GetProperty("get").GetProperty("responses");

        Assert.True(responses.GetProperty("200").GetProperty("content").TryGetProperty("text/event-stream", out _));
        foreach (var status in new[] { "401", "403", "429" })
            Assert.True(IsProblemDetails(responses.GetProperty(status)), status);
    }

    private static readonly string[] ReferencePaths =
    [
        "/api/reference-data",
        "/api/reference-data/currencies",
        "/api/reference-data/countries",
        "/api/reference-data/time-zones",
        "/api/reference-data/cultures",
        "/api/reference-data/tax-id-types",
    ];

    [Fact]
    public async Task Platform_audit_organization_options_have_the_runtime_array_contract_and_query_errors()
    {
        await using var development = factory.WithWebHostBuilder(builder => builder.UseDevelopmentTestOwner());
        using var client = development.CreateClient();
        using var response = await client.GetAsync("/openapi/v1.json", TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        var root = document.RootElement;
        var operation = root.GetProperty("paths").GetProperty("/api/platform/audit/organizations").GetProperty("get");
        var parameters = operation.GetProperty("parameters").EnumerateArray()
            .Select(parameter => parameter.GetProperty("name").GetString()).ToArray();
        Assert.Equal(root.GetProperty("paths").GetProperty("/api/platform/audit").GetProperty("get")
            .GetProperty("parameters").EnumerateArray().Select(parameter => parameter.GetProperty("name").GetString()), parameters);
        var responses = operation.GetProperty("responses");
        var success = responses.GetProperty("200").GetProperty("content").GetProperty("application/json").GetProperty("schema");
        Assert.Equal("array", success.GetProperty("type").GetString());
        Assert.Equal("#/components/schemas/PlatformAuditOrganizationResponse", success.GetProperty("items").GetProperty("$ref").GetString());
        var schema = root.GetProperty("components").GetProperty("schemas").GetProperty("PlatformAuditOrganizationResponse");
        var properties = schema.GetProperty("properties");
        Assert.Equal(["id", "name"], properties.EnumerateObject().Select(property => property.Name).ToArray());
        Assert.Equal("uuid", properties.GetProperty("id").GetProperty("format").GetString());
        Assert.Equal("string", properties.GetProperty("name").GetProperty("type").GetString());
        Assert.Equal(["id", "name"], schema.GetProperty("required").EnumerateArray().Select(item => item.GetString()).ToArray());
        foreach (var status in new[] { "400", "401", "403", "500" })
            Assert.True(IsProblemDetails(responses.GetProperty(status)), status);
    }

    [Fact]
    public async Task Civil_feature_expirations_are_nullable_date_strings_in_the_generated_contract()
    {
        await using var development = factory.WithWebHostBuilder(builder => builder.UseDevelopmentTestOwner());
        using var client = development.CreateClient();
        using var response = await client.GetAsync("/openapi/v1.json", TestContext.Current.CancellationToken);
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        var schemas = document.RootElement.GetProperty("components").GetProperty("schemas");
        foreach (var name in new[] { "UpdatePlatformFeatureHttpRequest", "PlatformFeatureResponse" })
        {
            var property = schemas.GetProperty(name).GetProperty("properties").GetProperty("expiresOn");
            Assert.Equal("date", property.GetProperty("format").GetString());
            var types = property.GetProperty("type").EnumerateArray().Select(type => type.GetString()).ToArray();
            Assert.Contains("string", types);
            Assert.Contains("null", types);
        }
    }

    // KAN-104: sin el tipo, el front generaba `unknown` para el horario del bot y lo compensaba con un cast.
    [Fact]
    public async Task Civil_bot_schedule_times_are_time_strings_in_the_generated_contract()
    {
        await using var development = factory.WithWebHostBuilder(builder => builder.UseDevelopmentTestOwner());
        using var client = development.CreateClient();
        using var response = await client.GetAsync("/openapi/v1.json", TestContext.Current.CancellationToken);
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        var schemas = document.RootElement.GetProperty("components").GetProperty("schemas");
        foreach (var field in new[] { "from", "to" })
        {
            var saved = schemas.GetProperty("WhatsAppBotScheduleDay").GetProperty("properties").GetProperty(field);
            Assert.Equal(JsonValueKind.String, saved.GetProperty("type").ValueKind);
            Assert.Equal("string", saved.GetProperty("type").GetString());
            Assert.Equal("time", saved.GetProperty("format").GetString());

            var input = schemas.GetProperty("WhatsAppBotScheduleDayInput").GetProperty("properties").GetProperty(field);
            Assert.Equal("time", input.GetProperty("format").GetString());
            var types = input.GetProperty("type").EnumerateArray().Select(type => type.GetString()).ToArray();
            Assert.Contains("string", types);
            Assert.Contains("null", types);
        }
    }

    [Fact]
    public async Task Swagger_and_document_are_available_in_development()
    {
        await using var development = factory.WithWebHostBuilder(builder => builder.UseDevelopmentTestOwner());
        using var client = development.CreateClient();

        using var swagger = await client.GetAsync("/swagger/index.html", TestContext.Current.CancellationToken);
        using var openapi = await client.GetAsync("/openapi/v1.json", TestContext.Current.CancellationToken);
        var html = await swagger.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, swagger.StatusCode);
        Assert.Contains("swagger-ui", html, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(HttpStatusCode.OK, openapi.StatusCode);
        Assert.Equal("application/json", openapi.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task Reference_routes_have_success_schemas_and_problem_details_errors()
    {
        await using var development = factory.WithWebHostBuilder(builder => builder.UseDevelopmentTestOwner());
        using var client = development.CreateClient();
        using var response = await client.GetAsync("/openapi/v1.json", TestContext.Current.CancellationToken);
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var paths = document.RootElement.GetProperty("paths");
        foreach (var path in ReferencePaths)
        {
            var operation = paths.GetProperty(path).GetProperty("get");
            var responses = operation.GetProperty("responses");
            Assert.Equal("ReferenceData", operation.GetProperty("tags")[0].GetString());
            Assert.True(HasSchema(responses.GetProperty("200"), "application/json"), path);
            foreach (var error in responses.EnumerateObject()
                .Where(response => response.Name.StartsWith('4') || response.Name.StartsWith('5')))
            {
                Assert.True(IsProblemDetails(error.Value), $"{path} {error.Name}");
            }

            Assert.True(IsProblemDetails(responses.GetProperty("500")), path);
            Assert.False(responses.TryGetProperty("401", out _));
            Assert.False(responses.TryGetProperty("403", out _));
        }
    }

    [Fact]
    public async Task Reference_codes_have_string_schemas_for_generated_frontend_types()
    {
        await using var development = factory.WithWebHostBuilder(builder => builder.UseDevelopmentTestOwner());
        using var client = development.CreateClient();
        using var response = await client.GetAsync("/openapi/v1.json", TestContext.Current.CancellationToken);
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));

        var schemas = document.RootElement.GetProperty("components").GetProperty("schemas");
        Assert.Equal("string", schemas.GetProperty("ReferenceDataHttpResponse").GetProperty("properties")
            .GetProperty("culture").GetProperty("type").GetString());
        Assert.Equal("string", schemas.GetProperty("CurrencyReferenceHttpResponse").GetProperty("properties")
            .GetProperty("code").GetProperty("type").GetString());
    }

    [Fact]
    public async Task Profile_email_value_object_is_exposed_as_a_nullable_string()
    {
        await using var development = factory.WithWebHostBuilder(builder => builder.UseDevelopmentTestOwner());
        using var client = development.CreateClient();
        using var response = await client.GetAsync("/openapi/v1.json", TestContext.Current.CancellationToken);
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));

        var schemas = document.RootElement.GetProperty("components").GetProperty("schemas");
        var types = schemas.GetProperty("Email").GetProperty("type").EnumerateArray()
            .Select(item => item.GetString()).ToArray();
        Assert.Contains("string", types);
        Assert.Contains("null", types);
        var email = schemas.GetProperty("MeResponse").GetProperty("properties").GetProperty("email");
        Assert.Contains(email.GetProperty("oneOf").EnumerateArray(), item =>
            item.TryGetProperty("$ref", out var reference)
            && reference.GetString() == "#/components/schemas/Email");
    }

    [Fact]
    public async Task Page_size_options_are_published_as_an_integer_enum()
    {
        await using var development = factory.WithWebHostBuilder(builder => builder.UseDevelopmentTestOwner());
        using var client = development.CreateClient();
        using var response = await client.GetAsync("/openapi/v1.json", TestContext.Current.CancellationToken);
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));

        var schema = document.RootElement.GetProperty("components").GetProperty("schemas")
            .GetProperty("PagedRequest").GetProperty("properties").GetProperty("pageSize");
        Assert.Equal("integer", schema.GetProperty("type").GetString());
        Assert.Equal(PagedRequest.AllowedPageSizes,
            schema.GetProperty("enum").EnumerateArray().Select(value => value.GetInt32()).ToArray());

        var queryParameter = document.RootElement.GetProperty("paths").GetProperty("/test/paged")
            .GetProperty("get").GetProperty("parameters").EnumerateArray()
            .Single(parameter => parameter.GetProperty("name").GetString() == "pageSize");
        Assert.Equal(PagedRequest.AllowedPageSizes,
            queryParameter.GetProperty("schema").GetProperty("enum").EnumerateArray()
                .Select(value => value.GetInt32()).ToArray());
    }

    [Fact]
    public async Task Reference_schemas_preserve_nullable_strings_array_items_and_numeric_types()
    {
        await using var development = factory.WithWebHostBuilder(builder => builder.UseDevelopmentTestOwner());
        using var client = development.CreateClient();
        using var response = await client.GetAsync("/openapi/v1.json", TestContext.Current.CancellationToken);
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        var schemas = document.RootElement.GetProperty("components").GetProperty("schemas");

        var country = schemas.GetProperty("CountryReferenceHttpResponse");
        var required = country.GetProperty("required").EnumerateArray()
            .Select(item => item.GetString()).ToArray();
        Assert.DoesNotContain("callingCode", required);
        Assert.DoesNotContain("defaultCurrencyCode", required);
        Assert.DoesNotContain("defaultTimeZoneId", required);
        var nullableStringTypes = country.GetProperty("properties").GetProperty("defaultTimeZoneId")
            .GetProperty("type").EnumerateArray().Select(item => item.GetString()).ToArray();
        Assert.Contains("string", nullableStringTypes);
        Assert.Contains("null", nullableStringTypes);
        Assert.Equal("string", schemas.GetProperty("TimeZoneReferenceHttpResponse")
            .GetProperty("properties").GetProperty("countryCodes").GetProperty("items")
            .GetProperty("type").GetString());

        foreach (var property in new[] { "minorUnits", "sortOrder" })
        {
            var types = schemas.GetProperty("CurrencyReferenceHttpResponse")
                .GetProperty("properties").GetProperty(property).GetProperty("type")
                .EnumerateArray().Select(item => item.GetString()).ToArray();
            Assert.Contains("integer", types);
            Assert.Contains("null", types);
            Assert.DoesNotContain("string", types);
        }

        using var payload = await client.GetAsync("/api/reference-data/currencies", TestContext.Current.CancellationToken);
        using var data = JsonDocument.Parse(await payload.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        Assert.Equal(HttpStatusCode.OK, payload.StatusCode);
        Assert.Contains(data.RootElement.EnumerateArray(), item =>
            item.GetProperty("minorUnits").ValueKind == JsonValueKind.Number);
    }

    [Fact]
    public void Json_options_reject_numbers_encoded_as_strings()
    {
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        JsonConfiguration.ConfigureJson(options);

        Assert.Equal(JsonNumberHandling.Strict, options.NumberHandling);
        Assert.Throws<JsonException>(() =>
            JsonSerializer.Deserialize<Dictionary<string, int>>("""{"value":"42"}""", options));
    }

    [Fact]
    public async Task Problem_responses_document_code_trace_fields_and_retry_after()
    {
        await using var development = factory.WithWebHostBuilder(builder => builder.UseDevelopmentTestOwner());
        using var client = development.CreateClient();
        using var response = await client.GetAsync("/openapi/v1.json", TestContext.Current.CancellationToken);
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        var root = document.RootElement;
        var responses = root.GetProperty("paths").GetProperty("/test/result/{type}")
            .GetProperty("get").GetProperty("responses");

        foreach (var status in new[] { "400", "409", "429", "503" })
        {
            Assert.True(IsProblemDetails(responses.GetProperty(status)), status);
        }

        var schema = root.GetProperty("components").GetProperty("schemas").GetProperty("ProblemDetails");
        var properties = schema.GetProperty("properties");
        Assert.Equal("string", properties.GetProperty("code").GetProperty("type").GetString());
        Assert.Equal("string", properties.GetProperty("traceId").GetProperty("type").GetString());
        Assert.Equal("array", properties.GetProperty("errors").GetProperty("additionalProperties")
            .GetProperty("type").GetString());
        Assert.Equal("string", properties.GetProperty("errors").GetProperty("additionalProperties")
            .GetProperty("items").GetProperty("type").GetString());
        var retryAfterTypes = properties.GetProperty("retryAfter").GetProperty("type").EnumerateArray()
            .Select(item => item.GetString()).ToArray();
        Assert.Contains("integer", retryAfterTypes);
        Assert.Contains("null", retryAfterTypes);
        var required = schema.GetProperty("required").EnumerateArray()
            .Select(item => item.GetString()).ToArray();
        Assert.Contains("code", required);
        Assert.Contains("traceId", required);
        Assert.DoesNotContain("errors", required);
        Assert.DoesNotContain("retryAfter", required);
    }

    [Theory]
    [InlineData("/swagger/index.html")]
    [InlineData("/openapi/v1.json")]
    public async Task Documentation_is_not_served_outside_development(string path)
    {
        using var client = factory.CreateClient();

        using var response = await client.GetAsync(path, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    private static bool HasSchema(JsonElement response, string contentType) =>
        response.TryGetProperty("content", out var content)
        && content.TryGetProperty(contentType, out var mediaType)
        && mediaType.TryGetProperty("schema", out _);

    private static bool IsProblemDetails(JsonElement response) =>
        response.TryGetProperty("content", out var content)
        && content.TryGetProperty("application/problem+json", out var mediaType)
        && mediaType.TryGetProperty("schema", out var schema)
        && schema.TryGetProperty("$ref", out var reference)
        && reference.GetString() == "#/components/schemas/ProblemDetails";
}
