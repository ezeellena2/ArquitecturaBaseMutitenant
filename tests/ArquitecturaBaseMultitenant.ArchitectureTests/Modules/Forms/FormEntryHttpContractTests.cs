using System.Text.Json;
using System.Text.RegularExpressions;
using ArquitecturaBaseMultitenant.Domain.Authorization;

namespace ArquitecturaBaseMultitenant.ArchitectureTests;

public sealed class FormEntryHttpContractTests
{
    private const string Forms = "/api/organization/forms";
    private const string Own = Forms + "/{id}/own-records";

    [Theory]
    [InlineData("get", Forms + "/entry")]
    [InlineData("get", Forms + "/{id}/entry")]
    [InlineData("get", Forms + "/{id}/entry/questions/{fieldId}/options")]
    [InlineData("post", Forms + "/{id}/records")]
    [InlineData("get", Own + "/columns")]
    [InlineData("post", Own + "/search")]
    [InlineData("post", Own + "/facets")]
    [InlineData("post", Own + "/facet-options")]
    [InlineData("get", Own + "/{recordId}")]
    [InlineData("post", Own + "/{recordId}/navigation")]
    [InlineData("get", Own + "/{recordId}/files/{fileId}/thumbnail")]
    [InlineData("get", Own + "/{recordId}/files/{fileId}/content")]
    public void Entry_operations_declare_business_forms_and_record_creation_permission(string method, string path)
    {
        using var document = ReadContract();
        var operation = Operation(document, path, method);
        Assert.Equal("business", operation.GetProperty("x-access").GetString());
        Assert.Equal("feature:forms", operation.GetProperty("x-module-gate").GetString());
        Assert.Equal(Permissions.Forms.RecordsCreate, Assert.Single(operation.GetProperty("x-permissions").EnumerateArray()).GetString());
        foreach (var status in new[] { "401", "403", "404", "429" })
            Assert.True(operation.GetProperty("responses").TryGetProperty(status, out _), status);
        if (path.Contains("/own-records/", StringComparison.Ordinal))
            Assert.False(operation.TryGetProperty("x-idempotency-mode", out _));
    }

    [Fact]
    public void Entry_upload_uses_json_text_repeated_file_parts_and_durable_reference()
    {
        using var document = ReadContract();
        var operation = Operation(document, Forms + "/{id}/records", "post");
        Assert.Equal("DurableReference", operation.GetProperty("x-idempotency-mode").GetString());
        var key = Assert.Single(operation.GetProperty("parameters").EnumerateArray(), item => item.GetProperty("name").GetString() == "Idempotency-Key");
        Assert.True(key.GetProperty("required").GetBoolean());
        var request = operation.GetProperty("requestBody");
        Assert.Contains("101 MiB", request.GetProperty("description").GetString()!, StringComparison.Ordinal);
        Assert.Contains("100 MiB", request.GetProperty("description").GetString()!, StringComparison.Ordinal);
        var body = request.GetProperty("content").GetProperty("multipart/form-data").GetProperty("schema");
        Assert.Equal(new[] { "versionId", "answers" }, body.GetProperty("required").EnumerateArray().Select(item => item.GetString()));
        var answers = body.GetProperty("properties").GetProperty("answers");
        Assert.Equal("string", answers.GetProperty("type").GetString());
        Assert.Equal("application/json", answers.GetProperty("contentMediaType").GetString());
        Assert.Equal("#/components/schemas/FormEntryAnswers", answers.GetProperty("contentSchema").GetProperty("$ref").GetString());
        using var example = JsonDocument.Parse(Assert.Single(answers.GetProperty("examples").EnumerateArray()).GetString()!);
        Assert.Equal(0, example.RootElement[1].GetProperty("rows")[1].GetArrayLength());
        Assert.True(example.RootElement[2].GetProperty("value").TryGetProperty("latitude", out _));
        var files = Assert.Single(body.GetProperty("patternProperties").EnumerateObject());
        Assert.Matches(new Regex(files.Name, RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1)),
            "file.10000000-0000-4000-8000-000000000001");
        Assert.Equal("binary", files.Value.GetProperty("items").GetProperty("format").GetString());
        var responses = operation.GetProperty("responses");
        Assert.Contains("own-records/{recordId}", responses.GetProperty("201").GetProperty("headers").GetProperty("Location")
            .GetProperty("description").GetString()!, StringComparison.Ordinal);
        Assert.True(responses.GetProperty("429").GetProperty("headers").TryGetProperty("Retry-After", out _));
    }

    [Theory]
    [InlineData("thumbnail", "image/jpeg")]
    [InlineData("content", "application/octet-stream")]
    public void Own_record_download_describes_binary_and_hides_foreign_file(string suffix, string media)
    {
        using var document = ReadContract();
        var operation = Operation(document, Own + "/{recordId}/files/{fileId}/" + suffix, "get");
        Assert.Equal("binary", operation.GetProperty("responses").GetProperty("200").GetProperty("content")
            .GetProperty(media).GetProperty("schema").GetProperty("format").GetString());
        Assert.Contains(operation.GetProperty("x-error-codes").EnumerateArray(),
            item => item.GetProperty("code").GetString() == "Forms.Record.FileNotFound" && item.GetProperty("status").GetInt32() == 404);
    }

    [Fact]
    public void Entry_queries_use_camel_case_and_publications_keep_both_responses()
    {
        using var document = ReadContract();
        var list = Operation(document, Forms + "/entry", "get").GetProperty("parameters").EnumerateArray();
        Assert.Equal(new[] { "folderId", "page", "pageSize", "search", "sort", "status", "withoutFolder" },
            list.Select(item => item.GetProperty("name").GetString()).Order(StringComparer.Ordinal));
        var options = Operation(document, Forms + "/{id}/entry/questions/{fieldId}/options", "get").GetProperty("parameters").EnumerateArray();
        var pageSize = Assert.Single(options, item => item.GetProperty("name").GetString() == "pageSize");
        Assert.Equal(50, pageSize.GetProperty("schema").GetProperty("default").GetInt32());

        var publication = Operation(document, Forms + "/{id}/publications", "post").GetProperty("responses");
        foreach (var (status, schema) in new[] { ("200", "FormAppPublicationResponse"), ("202", "FormPublicationAcceptedResponse") })
            Assert.Equal("#/components/schemas/" + schema, publication.GetProperty(status).GetProperty("content")
                .GetProperty("application/json").GetProperty("schema").GetProperty("$ref").GetString());
    }

    [Fact]
    public void Location_messages_belong_only_to_the_organization_inboxes()
    {
        using var document = ReadContract();
        var schemas = document.RootElement.GetProperty("components").GetProperty("schemas");
        var business = schemas.GetProperty("WhatsAppChatMessageResponse").GetProperty("properties");
        var personal = schemas.GetProperty("PersonalWhatsAppChatMessageResponse").GetProperty("properties");
        Assert.Equal("#/components/schemas/WhatsAppChatMessageKind", personal.GetProperty("kind").GetProperty("$ref").GetString());
        foreach (var field in new[] { "location", "locationRequest" })
        {
            Assert.True(business.TryGetProperty(field, out _), field);
            Assert.False(personal.TryGetProperty(field, out _), field);
        }
    }

    private static JsonElement Operation(JsonDocument document, string path, string method) =>
        document.RootElement.GetProperty("paths").GetProperty(path).GetProperty(method);

    private static JsonDocument ReadContract() =>
        JsonDocument.Parse(File.ReadAllText(Path.Combine(SolutionRoot.FullPath, "docs", "contracts", "openapi.json")));
}
