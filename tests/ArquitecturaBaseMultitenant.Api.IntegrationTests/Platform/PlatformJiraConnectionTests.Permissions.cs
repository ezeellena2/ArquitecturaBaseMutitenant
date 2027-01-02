using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Platform;

/// <summary>La prueba de la conexión informa qué puede hacer la cuenta en el proyecto de Soporte, sin nombrarlo ni frenar el guardado.</summary>
public sealed partial class PlatformJiraConnectionTests
{
    [Fact]
    public async Task The_probe_reports_own_permissions_once_and_a_missing_one_does_not_block_saving()
    {
        await using var database = new ApiFactory();
        await database.InitializeAsync();
        var jira = new Jira { CanComment = false };
        await using var host = jira.Start(database, install: true);
        using var manager = Client(host);
        await OperatorAsync(host, manager);
        var tested = await TestAsync(manager, Initial);
        var permissions = tested.GetProperty("permissions");
        Assert.True(permissions.GetProperty("conclusive").GetBoolean());
        Assert.True(permissions.GetProperty("browse").GetBoolean());
        Assert.True(permissions.GetProperty("create").GetBoolean());
        Assert.False(permissions.GetProperty("comment").GetBoolean());
        Assert.True(permissions.GetProperty("transition").GetBoolean());
        Assert.DoesNotContain("SOP", tested.GetRawText(), StringComparison.Ordinal);
        Assert.Contains("projectKey=SOP&", Assert.Single(jira.PermissionChecks), StringComparison.Ordinal);
        var version = await SaveAsync(manager, 0, SuccessfulTest(tested));
        var rejected = await TestAsync(manager, new { version, apiKey = Invalid });
        Assert.False(rejected.GetProperty("success").GetBoolean());
        Assert.True(!rejected.TryGetProperty("permissions", out var none) || none.ValueKind == JsonValueKind.Null);
        Assert.Single(jira.PermissionChecks);
        var current = await TestAsync(manager, new { version });
        Assert.True(current.GetProperty("permissions").GetProperty("conclusive").GetBoolean());
        Assert.Equal(2, jira.PermissionChecks.Count);
    }

    [Fact]
    public async Task Without_a_project_configured_the_probe_only_checks_the_identity()
    {
        await using var database = new ApiFactory();
        await database.InitializeAsync();
        var jira = new Jira();
        await using var host = jira.Start(database);
        using var manager = Client(host);
        await OperatorAsync(host, manager);
        var tested = await TestAsync(manager, Initial);
        SuccessfulTest(tested);
        Assert.True(!tested.TryGetProperty("permissions", out var none) || none.ValueKind == JsonValueKind.Null);
        Assert.Empty(jira.PermissionChecks);
    }
}
