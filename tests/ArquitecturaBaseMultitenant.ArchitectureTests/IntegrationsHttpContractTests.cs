using System.Text.Json;

namespace ArquitecturaBaseMultitenant.ArchitectureTests;

public sealed class IntegrationsHttpContractTests
{
    private const string Organization = "/api/organization/integrations";
    private const string Platform = "/api/platform/tenants/{tenantId}/integrations";

    [Theory]
    [InlineData(Organization, "get", "200", "business", "integrations.manage")]
    [InlineData(Organization, "post", "201", "business", "integrations.manage")]
    [InlineData(Organization + "/{id}", "get", "200", "business", "integrations.manage")]
    [InlineData(Organization + "/{id}", "put", "200", "business", "integrations.manage")]
    [InlineData(Organization + "/{id}/rotate", "post", "200", "business", "integrations.manage")]
    [InlineData(Organization + "/{id}/revoke", "post", "204", "business", "integrations.manage")]
    [InlineData(Organization + "/{id}/feedback", "get", "200", "business", "integrations.manage")]
    [InlineData(Organization + "/companies", "get", "200", "business", "integrations.manage")]
    [InlineData(Organization + "/roles", "get", "200", "business", "integrations.manage")]
    [InlineData(Platform, "get", "200", "platform", "platform.integrations.read")]
    [InlineData(Platform, "post", "201", "platform", "platform.integrations.manage")]
    [InlineData(Platform + "/{id}/rotate", "post", "200", "platform", "platform.integrations.manage")]
    [InlineData(Platform + "/{id}/revoke", "post", "204", "platform", "platform.integrations.manage")]
    [InlineData(Platform + "/companies", "get", "200", "platform", "platform.integrations.manage")]
    [InlineData(Platform + "/roles", "get", "200", "platform", "platform.integrations.manage")]
    [InlineData("/api/platform/settings", "get", "200", "platform", "platform.settings.read")]
    [InlineData("/api/platform/settings", "put", "200", "platform", "platform.settings.manage")]
    public void Integration_management_operations_publish_their_success_response_and_permission(
        string path, string verb, string response, string access, string permission)
    {
        using var contract = LoadContract();
        var paths = contract.RootElement.GetProperty("paths");
        Assert.True(paths.TryGetProperty(path, out var route), $"Missing OpenAPI path {path}.");
        var operation = route.GetProperty(verb);
        Assert.True(operation.GetProperty("responses").TryGetProperty(response, out _));
        Assert.Equal(access, operation.GetProperty("x-access").GetString());
        Assert.Equal(permission, Assert.Single(operation.GetProperty("x-permissions").EnumerateArray()).GetString());
    }

    [Fact]
    public void The_response_secret_is_only_in_its_one_time_schema_and_statuses_are_lowercase()
    {
        using var contract = LoadContract();
        var schemas = contract.RootElement.GetProperty("components").GetProperty("schemas");
        Assert.Equal(["active", "expired", "revoked"],
            schemas.GetProperty("IntegrationCredentialStatus").GetProperty("enum").EnumerateArray()
                .Select(value => value.GetString()));
        foreach (var schema in new[] { "IntegrationCredentialRow", "IntegrationCredentialDetail" })
            Assert.False(schemas.GetProperty(schema).GetProperty("properties").TryGetProperty("secret", out _));
        Assert.True(schemas.GetProperty("IntegrationCredentialCreated").GetProperty("properties")
            .TryGetProperty("secret", out _));
    }

    [Theory]
    [InlineData("IntegrationCredentialRow")]
    [InlineData("IntegrationCompanyOption")]
    [InlineData("IntegrationRoleOption")]
    [InlineData("IntegrationFeedbackRow")]
    public void Paged_integration_responses_preserve_their_published_schema_names(string itemName)
    {
        using var contract = LoadContract();
        var schemas = contract.RootElement.GetProperty("components").GetProperty("schemas");
        var items = schemas.GetProperty("PagedResultOf" + itemName).GetProperty("properties").GetProperty("items");
        Assert.Equal("#/components/schemas/" + itemName, items.GetProperty("items").GetProperty("$ref").GetString());
    }

    private static JsonDocument LoadContract() => JsonDocument.Parse(
        File.ReadAllText(Path.Combine(SolutionRoot.FullPath, "docs", "contracts", "openapi.json")));
}
