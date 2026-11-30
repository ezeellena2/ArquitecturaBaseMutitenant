using System.Net;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using ArquitecturaBaseMultitenant.Application.Models.Profile;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Contracts;

/// <summary>
/// Comprueba que el OpenAPI versionado coincida con las rutas productivas y sus tipos. Detecta cambios del
/// contrato público que no se hayan actualizado.
/// </summary>
[Collection(DevelopmentHostTestGroup.Name)]
public sealed class OpenApiContractTests(ApiFactory factory)
{
    [Fact]
    public async Task Versioned_contract_matches_production_api_paths()
    {
        var root = FindRepositoryRoot();
        var contractPath = Path.Combine(root, "docs", "contracts", "openapi.json");
        Assert.True(File.Exists(contractPath), "The build must generate docs/contracts/openapi.json.");

        var versioned = JsonNode.Parse(await File.ReadAllTextAsync(contractPath, TestContext.Current.CancellationToken))!;
        await using var development = factory.WithWebHostBuilder(builder => builder.UseDevelopmentTestOwner());
        using var client = development.CreateClient();
        using var response = await client.GetAsync("/openapi/v1.json", TestContext.Current.CancellationToken);
        var runtime = JsonNode.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken))!;

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var versionedPaths = versioned["paths"]!.AsObject();
        var runtimePaths = runtime["paths"]!.AsObject();
        var versionedApiPaths = versionedPaths.Where(path => path.Key.StartsWith("/api/", StringComparison.Ordinal))
            .Select(path => path.Key).Order(StringComparer.Ordinal).ToArray();
        var runtimeApiPaths = runtimePaths.Where(path => path.Key.StartsWith("/api/", StringComparison.Ordinal))
            .Select(path => path.Key).Order(StringComparer.Ordinal).ToArray();
        Assert.Equal(runtimeApiPaths, versionedApiPaths);

        foreach (var path in runtimePaths.Where(path => path.Key.StartsWith("/api/", StringComparison.Ordinal)))
        {
            Assert.True(JsonNode.DeepEquals(versionedPaths[path.Key], path.Value), $"Stale OpenAPI path {path.Key}.");
        }

        Assert.True(JsonNode.DeepEquals(
            versioned["components"]?["schemas"]?["PagedRequest"],
            runtime["components"]?["schemas"]?["PagedRequest"]),
            "Stale OpenAPI PagedRequest schema.");
        var accessValues = versioned["components"]?["schemas"]?["Access"]?["enum"]?.AsArray();
        Assert.NotNull(accessValues);
        Assert.Equal(["consumer", "business", "platform"],
            accessValues.Select(value => value!.GetValue<string>()).ToArray());
        Assert.Equal("string", versioned["components"]?["schemas"]?["Access"]?
            ["type"]?.GetValue<string>());
        Assert.Equal("string", versioned["components"]?["schemas"]?["TenantStatus"]?
            ["type"]?.GetValue<string>());

        Assert.DoesNotContain(versionedPaths, path => path.Key.StartsWith("/test/", StringComparison.Ordinal));
        Assert.DoesNotContain(versionedPaths, path => path.Key.StartsWith("/connect/", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Date_time_fields_are_strings_in_the_generated_contract()
    {
        var contractPath = Path.Combine(FindRepositoryRoot(), "docs", "contracts", "openapi.json");
        var contract = JsonNode.Parse(await File.ReadAllTextAsync(contractPath,
            TestContext.Current.CancellationToken))!;
        Assert.Equal("string", contract["components"]?["schemas"]?["LegalDocumentRow"]?
            ["properties"]?["effectiveAtUtc"]?["type"]?.GetValue<string>());
    }

    [Fact]
    public async Task Active_features_contract_matches_the_backend_and_the_front_consumed_schema()
    {
        var root = FindRepositoryRoot();
        var front = Path.GetFullPath(Path.Combine(root, "..", "ArquitecturaBaseMutitenantFront"));
        if (!Directory.Exists(front))
        {
            Console.WriteLine("Front checkout absent; cross-repository feature schema check runs with both checkouts.");
            return;
        }
        var contract = JsonNode.Parse(await File.ReadAllTextAsync(Path.Combine(root, "docs", "contracts", "openapi.json"),
            TestContext.Current.CancellationToken))!;
        var schema = contract["components"]!["schemas"]!["MeResponse"]!;
        Assert.Contains(schema["required"]!.AsArray(), value => value!.GetValue<string>() == "features");
        Assert.Equal("array", schema["properties"]!["features"]!["type"]!.GetValue<string>());
        Assert.Equal("string", schema["properties"]!["features"]!["items"]!["type"]!.GetValue<string>());
        Assert.Equal(typeof(IReadOnlyList<string>), typeof(MeResponse).GetProperty(nameof(MeResponse.Features))!.PropertyType);
        var generated = await File.ReadAllTextAsync(Path.Combine(front, "src", "shared", "api", "generated", "schema.d.ts"),
            TestContext.Current.CancellationToken);
        var me = Regex.Match(generated, @"MeResponse:\s*\{(?<body>[\s\S]*?)\n\s*\};", RegexOptions.CultureInvariant);
        Assert.True(me.Success);
        Assert.Matches(@"\bfeatures:\s*string\[\];", me.Groups["body"].Value);
        var types = await File.ReadAllTextAsync(Path.Combine(front, "src", "shared", "api", "types.ts"), TestContext.Current.CancellationToken);
        Assert.Contains("MeResponse = ApiSchemas[\"MeResponse\"]", types);
    }

    private static string FindRepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "ArquitecturaBaseMultitenant.slnx")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName ?? throw new DirectoryNotFoundException("Repository root was not found.");
    }
}
