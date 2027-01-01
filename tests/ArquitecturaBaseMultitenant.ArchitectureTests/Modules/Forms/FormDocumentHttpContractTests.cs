using System.Text.Json;
using ArquitecturaBaseMultitenant.Domain.Authorization;

namespace ArquitecturaBaseMultitenant.ArchitectureTests;

public sealed class FormDocumentHttpContractTests
{
    private const string Forms = "/api/organization/forms";
    private const string Documents = Forms + "/documents";
    private const string Document = Documents + "/{id}";

    [Theory]
    [InlineData("post", Documents + "/search", Permissions.Forms.RecordsRead)]
    [InlineData("post", Documents + "/facets", Permissions.Forms.RecordsRead)]
    [InlineData("get", Document, Permissions.Forms.RecordsRead)]
    [InlineData("get", Document + "/content", Permissions.Forms.RecordsRead)]
    [InlineData("post", Document + "/record", Permissions.Forms.RecordsRead)]
    [InlineData("post", Document + "/reading", Permissions.Forms.RecordsRead, null, "feature:forms+assistant")]
    [InlineData("post", Document + "/form-proposal", Permissions.Forms.RecordsRead, Permissions.Forms.Manage, "feature:forms+assistant")]
    [InlineData("post", Document + "/form-drafts", Permissions.Forms.RecordsRead, Permissions.Forms.Manage, "feature:forms+assistant")]
    [InlineData("get", Forms + "/{id}/reading/examples", Permissions.Forms.Read, Permissions.Forms.RecordsRead)]
    [InlineData("post", Forms + "/catalogs/assistant-proposals", Permissions.Forms.CatalogsRead, Permissions.Forms.CatalogsManage)]
    [InlineData("post", Forms + "/catalogs/{id}/approval", Permissions.Forms.CatalogsManage)]
    [InlineData("get", Forms + "/catalogs/{id}/deletion", Permissions.Forms.CatalogsManage)]
    [InlineData("delete", Forms + "/catalogs/{id}/deletion", Permissions.Forms.CatalogsManage)]
    [InlineData("delete", Forms + "/catalogs/{id}", Permissions.Forms.CatalogsManage)]
    public void Document_and_authoring_operations_declare_the_business_scope_and_permissions(string method, string path,
        string permission, string? additionalPermission = null, string feature = "feature:forms")
    {
        using var contract = ReadContract();
        var operation = Operation(contract, path, method);
        Assert.Equal("business", operation.GetProperty("x-access").GetString());
        Assert.Equal(feature, operation.GetProperty("x-module-gate").GetString());
        string[] expected = additionalPermission is null ? [permission] : [permission, additionalPermission];
        Assert.Equal(expected, operation.GetProperty("x-permissions").EnumerateArray().Select(item => item.GetString()));
    }

    [Fact]
    public void Catalog_deletion_requires_the_preview_version_and_documents_both_conflicts()
    {
        using var contract = ReadContract();
        var operation = Operation(contract, Forms + "/catalogs/{id}/deletion", "delete");
        var version = Assert.Single(operation.GetProperty("parameters").EnumerateArray(),
            parameter => parameter.GetProperty("name").GetString() == "version");
        Assert.True(version.GetProperty("required").GetBoolean());
        Assert.Equal("query", version.GetProperty("in").GetString());
        Assert.Equal("uint32", version.GetProperty("schema").GetProperty("format").GetString());
        Assert.True(operation.GetProperty("responses").TryGetProperty("204", out _));
        var errors = operation.GetProperty("x-error-codes").EnumerateArray()
            .Select(error => (error.GetProperty("status").GetInt32(), error.GetProperty("code").GetString())).ToArray();
        Assert.Contains((400, "Request.Invalid"), errors);
        Assert.Contains((409, "Forms.Catalog.DeletionBlocked"), errors);
        Assert.Contains((409, "General.ConcurrencyConflict"), errors);
    }

    [Fact]
    public void Only_the_catalog_deletion_conflict_adds_an_optional_safe_reason_to_the_problem()
    {
        using var contract = ReadContract();
        var responses = Operation(contract, Forms + "/catalogs/{id}/deletion", "delete").GetProperty("responses");
        var conflict = responses.GetProperty("409").GetProperty("content").GetProperty("application/problem+json").GetProperty("schema");
        var reason = conflict.GetProperty("properties").GetProperty("reason");
        Assert.Equal("string", reason.GetProperty("type").GetString());
        Assert.Equal(["PendingProposal", "ExternalSource", "Used", "HistoryIncomplete"],
            reason.GetProperty("enum").EnumerateArray().Select(value => value.GetString()));
        var required = conflict.GetProperty("required").EnumerateArray().Select(value => value.GetString()).ToArray();
        Assert.Contains("code", required);
        Assert.Contains("traceId", required);
        Assert.DoesNotContain("reason", required);
        var problem = contract.RootElement.GetProperty("components").GetProperty("schemas").GetProperty("ProblemDetails");
        Assert.False(problem.GetProperty("properties").TryGetProperty("reason", out _));
    }

    [Fact]
    public void Recording_accepts_both_transports_with_the_same_version_and_durable_reference()
    {
        using var contract = ReadContract();
        var operation = Operation(contract, Document + "/record", "post");
        Assert.Equal("DurableReference", operation.GetProperty("x-idempotency-mode").GetString());
        var body = operation.GetProperty("requestBody").GetProperty("content");
        var json = body.GetProperty("application/json").GetProperty("schema").GetProperty("properties");
        Assert.True(json.TryGetProperty("confirmRepeated", out _));
        Assert.True(json.TryGetProperty("version", out _));
        var multipart = body.GetProperty("multipart/form-data").GetProperty("schema");
        Assert.True(multipart.GetProperty("properties").TryGetProperty("version", out _));
        Assert.False(multipart.GetProperty("properties").TryGetProperty("versionId", out _));
        Assert.Equal("application/json", multipart.GetProperty("properties").GetProperty("answers").GetProperty("contentMediaType").GetString());
        Assert.Single(multipart.GetProperty("patternProperties").EnumerateObject());
        Assert.Contains(operation.GetProperty("x-error-codes").EnumerateArray(), item =>
            item.GetProperty("status").GetInt32() == 409 && item.GetProperty("code").GetString() == "Forms.Document.Duplicate");
    }

    [Fact]
    public void Creating_the_draft_replays_a_durable_reference_with_live_authorization()
    {
        using var contract = ReadContract();
        var operation = Operation(contract, Document + "/form-drafts", "post");
        Assert.Equal("DurableReference", operation.GetProperty("x-idempotency-mode").GetString());
        Assert.Contains(operation.GetProperty("x-error-codes").EnumerateArray(), item =>
            item.GetProperty("status").GetInt32() == 403 && item.GetProperty("code").GetString() == "Forms.Document.InboxForbidden");
    }

    [Fact]
    public void Search_has_no_private_query_parameters_and_download_describes_private_binary_content()
    {
        using var contract = ReadContract();
        var search = Operation(contract, Documents + "/search", "post");
        if (search.TryGetProperty("parameters", out var parameters))
            Assert.DoesNotContain(parameters.EnumerateArray(), parameter => parameter.GetProperty("in").GetString() == "query");
        var content = Operation(contract, Document + "/content", "get").GetProperty("responses").GetProperty("200");
        var headers = content.GetProperty("headers");
        Assert.True(headers.TryGetProperty("Cache-Control", out _));
        Assert.True(headers.TryGetProperty("X-Content-Type-Options", out _));
        Assert.Equal("binary", content.GetProperty("content").GetProperty("application/octet-stream").GetProperty("schema").GetProperty("format").GetString());
    }

    [Fact]
    public void Document_filters_keep_the_single_form_and_bound_the_optional_selection()
    {
        using var contract = ReadContract();
        var schema = contract.RootElement.GetProperty("components").GetProperty("schemas").GetProperty("FormDocumentFiltersHttpRequest");
        var properties = schema.GetProperty("properties");
        Assert.Equal("uuid", properties.GetProperty("form").GetProperty("format").GetString());
        var forms = properties.GetProperty("forms");
        Assert.Equal("uuid", forms.GetProperty("items").GetProperty("format").GetString());
        Assert.Equal(100, forms.GetProperty("maxItems").GetInt32());
        if (schema.TryGetProperty("required", out var required))
            Assert.DoesNotContain(required.EnumerateArray(), item => item.GetString() is "form" or "forms");

        foreach (var endpoint in new[] { "/search", "/facets", "/options/senders" })
        {
            var request = Operation(contract, Documents + endpoint, "post").GetProperty("requestBody")
                .GetProperty("content").GetProperty("application/json").GetProperty("schema");
            var name = endpoint == "/options/senders" ? "FormDocumentSenderOptionsHttpRequest" : "FormDocumentFiltersHttpRequest";
            Assert.Equal($"#/components/schemas/{name}", request.GetProperty("$ref").GetString());
        }
    }

    private static JsonElement Operation(JsonDocument contract, string path, string method) =>
        contract.RootElement.GetProperty("paths").GetProperty(path).GetProperty(method);

    private static JsonDocument ReadContract() =>
        JsonDocument.Parse(File.ReadAllText(Path.Combine(SolutionRoot.FullPath, "docs", "contracts", "openapi.json")));
}
