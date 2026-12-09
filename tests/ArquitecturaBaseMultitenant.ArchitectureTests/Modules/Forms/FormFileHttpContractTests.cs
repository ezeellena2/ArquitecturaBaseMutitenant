using System.Text.Json;
using ArquitecturaBaseMultitenant.Domain.Forms;

namespace ArquitecturaBaseMultitenant.ArchitectureTests;

public sealed class FormFileHttpContractTests
{
    [Theory]
    [InlineData("/api/organization/forms/settings", "get", "business", "forms.read", "feature:forms")]
    [InlineData("/api/organization/forms/settings", "put", "business", "forms.manage", "feature:forms")]
    [InlineData("/api/platform/forms/settings", "get", "platform", "platform.settings.manage", "installed-management")]
    [InlineData("/api/platform/forms/settings", "put", "platform", "platform.settings.manage", "installed-management")]
    [InlineData("/api/organization/forms/{id}/records/{recordId}/files/{fileId}/thumbnail", "get", "business", "formrecords.read", "feature:forms")]
    [InlineData("/api/organization/forms/{id}/records/{recordId}/files/{fileId}/content", "get", "business", "formrecords.read", "feature:forms")]
    public void New_operations_describe_their_success_and_access(string path, string method, string access, string permission, string gate)
    {
        using var contract = JsonDocument.Parse(File.ReadAllText(Path.Combine(SolutionRoot.FullPath, "docs/contracts/openapi.json")));
        var operation = contract.RootElement.GetProperty("paths").GetProperty(path).GetProperty(method);
        Assert.Equal(access, operation.GetProperty("x-access").GetString());
        Assert.Equal(permission, Assert.Single(operation.GetProperty("x-permissions").EnumerateArray()).GetString());
        Assert.Equal(gate, operation.GetProperty("x-module-gate").GetString());

        var success = operation.GetProperty("responses").GetProperty("200").GetProperty("content");
        if (path.EndsWith("/thumbnail", StringComparison.Ordinal)) Assert.True(success.TryGetProperty("image/jpeg", out _));
        else if (path.EndsWith("/content", StringComparison.Ordinal)) Assert.True(success.TryGetProperty("application/octet-stream", out _));
        else Assert.True(success.TryGetProperty("application/json", out _));
    }

    [Fact]
    public void The_forms_contract_publishes_file_questions_and_values()
    {
        using var contract = JsonDocument.Parse(File.ReadAllText(Path.Combine(SolutionRoot.FullPath, "docs/contracts/openapi.json")));
        var schemas = contract.RootElement.GetProperty("components").GetProperty("schemas");
        var questionTypes = schemas.GetProperty(nameof(FormQuestionType)).GetProperty("enum").EnumerateArray()
            .Select(value => value.GetString()).ToArray();
        Assert.Contains("Photo", questionTypes);
        Assert.Contains("Document", questionTypes);
        Assert.True(schemas.GetProperty("FormQuestionHttpInput").GetProperty("properties").TryGetProperty("photoSource", out _));
        Assert.True(schemas.GetProperty("FormRecordValueResponse").GetProperty("discriminator")
            .GetProperty("mapping").TryGetProperty("files", out _));
    }
}
