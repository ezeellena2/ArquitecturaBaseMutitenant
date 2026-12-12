using System.Text.Json;
using ArquitecturaBaseMultitenant.Domain.Authorization;

namespace ArquitecturaBaseMultitenant.ArchitectureTests;

public sealed class FormLibraryContractTests
{
    private const string Platform = "/api/platform/forms";
    private const string Business = "/api/organization/forms";

    [Fact]
    public void Publication_checks_uses_the_same_recent_proof_as_publish_without_a_request_body()
    {
        using var contract = ReadContract();
        var paths = contract.RootElement.GetProperty("paths");
        var check = paths.GetProperty(Platform + "/templates/{id}/publication-checks").GetProperty("post");
        var publish = paths.GetProperty(Platform + "/templates/{id}/publish").GetProperty("post");
        Assert.True(check.GetProperty("x-recent-authentication").GetBoolean());
        Assert.True(publish.GetProperty("x-recent-authentication").GetBoolean());
        Assert.False(check.TryGetProperty("requestBody", out _));
        Assert.Equal(PlatformPermissions.Forms.ManageTemplates,
            Assert.Single(check.GetProperty("x-permissions").EnumerateArray()).GetString());
        Assert.Equal("installed-management", check.GetProperty("x-module-gate").GetString());
    }

    [Fact]
    public void Copy_keeps_the_existing_form_contract_and_suggestions_have_no_organization_recipient_slots()
    {
        using var contract = ReadContract();
        var paths = contract.RootElement.GetProperty("paths");
        var copy = paths.GetProperty(Business + "/templates/{id}/use").GetProperty("post");
        Assert.Equal(Permissions.Forms.Manage, Assert.Single(copy.GetProperty("x-permissions").EnumerateArray()).GetString());
        Assert.Equal("DurableReference", copy.GetProperty("x-idempotency-mode").GetString());
        var created = copy.GetProperty("responses").GetProperty("201");
        Assert.True(created.GetProperty("headers").TryGetProperty("Location", out _));
        Assert.EndsWith("/FormDetailResponse",
            created.GetProperty("content").GetProperty("application/json").GetProperty("schema").GetProperty("$ref").GetString(),
            StringComparison.Ordinal);

        var schemas = contract.RootElement.GetProperty("components").GetProperty("schemas");
        var ruleResponse = schemas.GetProperty("FormRulesResponse");
        Assert.True(ruleResponse.GetProperty("properties").TryGetProperty("suggestedRules", out _));
        Assert.False(ruleResponse.TryGetProperty("required", out var required) &&
            required.EnumerateArray().Any(property => property.GetString() == "suggestedRules"));
        var action = schemas.GetProperty("FormTemplateRuleAction").GetProperty("properties");
        Assert.True(action.TryGetProperty("roleHint", out _));
        Assert.DoesNotContain(action.EnumerateObject(), property =>
            property.Name is "roleId" or "memberId" or "emailAddress" or "whatsAppTemplateId");
    }

    private static JsonDocument ReadContract() =>
        JsonDocument.Parse(File.ReadAllText(Path.Combine(SolutionRoot.FullPath, "docs", "contracts", "openapi.json")));
}
