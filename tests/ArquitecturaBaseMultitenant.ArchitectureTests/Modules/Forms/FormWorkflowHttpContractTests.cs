using System.Text.Json;

namespace ArquitecturaBaseMultitenant.ArchitectureTests;

public sealed class FormWorkflowHttpContractTests
{
    private const string Form = "/api/organization/forms/{id}";

    [Theory]
    [InlineData(Form + "/rules/questions/{fieldId}/options", "formrules.manage")]
    [InlineData(Form + "/records/{recordId}/correction/questions/{fieldId}/options", "formrecords.correct")]
    [InlineData(Form + "/own-records/{recordId}/correction/questions/{fieldId}/options", "formrecords.create")]
    public void Pickers_stay_within_the_permissions_of_the_operation(string path, string permission)
    {
        using var contract = ReadContract();
        var operation = Operation(contract, path, "get");
        Assert.Equal(permission, operation.GetProperty("x-permissions").EnumerateArray().Single().GetString());
        Assert.Equal("feature:forms", operation.GetProperty("x-module-gate").GetString());
        Assert.Contains(operation.GetProperty("parameters").EnumerateArray(), x => x.GetProperty("name").GetString() == "search");
        Assert.True(operation.GetProperty("responses").TryGetProperty("404", out _));
    }

    [Fact]
    public void Approval_detail_exposes_decision_metadata_and_keeps_the_example_redacted()
    {
        using var contract = ReadContract();
        var operation = Operation(contract, Form + "/approvals/{taskId}", "get");
        var response = operation.GetProperty("responses").GetProperty("200").GetProperty("content").GetProperty("application/json");
        Assert.EndsWith("/FormApprovalDetailResponse", response.GetProperty("schema").GetProperty("$ref").GetString(), StringComparison.Ordinal);
        var sample = response.GetProperty("examples").GetProperty("e21.contract").GetProperty("value");
        Assert.Equal(JsonValueKind.Null, sample.GetProperty("respondent").ValueKind);
        Assert.True(sample.TryGetProperty("version", out _));
        Assert.True(sample.TryGetProperty("reasonRequired", out _));
        Assert.False(sample.TryGetProperty("values", out _));
    }

    [Theory]
    [InlineData("records")]
    [InlineData("own-records")]
    public void Corrections_retain_the_entry_multipart_contract_and_add_the_version_and_keep_list(string scope)
    {
        using var contract = ReadContract();
        var operation = Operation(contract, $"{Form}/{scope}/{{recordId}}/corrections", "post");
        var schema = operation.GetProperty("requestBody").GetProperty("content").GetProperty("multipart/form-data").GetProperty("schema");
        var fields = schema.GetProperty("properties");
        Assert.True(fields.TryGetProperty("version", out _));
        Assert.True(fields.TryGetProperty("keepFileIds[]", out _));
        Assert.True(fields.TryGetProperty("answers", out _));
        Assert.Single(schema.GetProperty("patternProperties").EnumerateObject());
        Assert.Equal("DurableReference", operation.GetProperty("x-idempotency-mode").GetString());
        Assert.True(operation.GetProperty("responses").TryGetProperty("409", out _));
    }

    private static JsonDocument ReadContract() =>
        JsonDocument.Parse(File.ReadAllText(Path.Combine(SolutionRoot.FullPath, "docs", "contracts", "openapi.json")));

    private static JsonElement Operation(JsonDocument contract, string path, string method) =>
        contract.RootElement.GetProperty("paths").GetProperty(path).GetProperty(method);
}
