using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Legal;

/// <summary>El pedido se deduplica por cuenta y solo su titular puede distinguir sus estados.</summary>
[Collection(ApiTestGroup.Name)]
public sealed class DataExportTests(ApiFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private const string Route = "/api/me/data-export";

    [Fact]
    public async Task Concurrent_requests_reuse_one_export_and_other_users_cannot_discover_it()
    {
        await using var host = ManualHost(factory);
        using var client = CreateClient(host);
        var account = await AccountJourney.RegisterAsync(factory, client, Ct);
        using var other = CreateClient(host);
        await AccountJourney.RegisterAsync(factory, other, Ct);
        var ids = await Task.WhenAll(RequestAsync(client), RequestAsync(client));
        Assert.Equal(ids[0], ids[1]);
        using var methods = await client.GetFromJsonAsync<JsonDocument>("/api/me/login-methods", Ct);
        Assert.Equal(account.Email.Value, methods!.RootElement.GetProperty("dataExportEmail").GetString());
        foreach (var id in new[] { ids[0], Guid.NewGuid() })
        {
            using var response = await other.GetAsync($"{Route}/{id}/download", Ct);
            Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
            using var problem = await response.Content.ReadFromJsonAsync<JsonDocument>(Ct);
            Assert.Equal("Identity.DataExport.NotFound", problem!.RootElement.GetProperty("code").GetString());
        }
    }

    [Theory]
    [InlineData(null)]
    [InlineData("invalid")]
    public async Task A_request_without_a_valid_confirmation_is_rejected(string? confirmedEmail)
    {
        await using var host = ManualHost(factory);
        using var client = CreateClient(host);
        await AccountJourney.RegisterAsync(factory, client, Ct);
        using var response = await AccountJourney.PostAsync(client, Route, new { confirmedEmail }, Ct);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        using var problem = await response.Content.ReadFromJsonAsync<JsonDocument>(Ct);
        Assert.Equal("Validation.Failed", problem!.RootElement.GetProperty("code").GetString());
    }

    internal static WebApplicationFactory<Program> ManualHost(ApiFactory factory, Action<IServiceCollection>? configure = null) =>
        factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.AddSingleton(factory.Services.GetRequiredService<IDataProtectionProvider>());
            services.AddScoped<IMessageQueue, SilentQueue>();
            configure?.Invoke(services);
        }));

    internal static HttpClient CreateClient(WebApplicationFactory<Program> host) => host.CreateClient(new WebApplicationFactoryClientOptions
    {
        BaseAddress = new Uri("https://localhost"),
        AllowAutoRedirect = false,
    });

    internal static async Task<Guid> RequestAsync(HttpClient client, string expectedState = "Queued")
    {
        using var methods = await client.GetFromJsonAsync<JsonDocument>("/api/me/login-methods", Ct);
        var confirmedEmail = methods!.RootElement.GetProperty("dataExportEmail").GetString();
        using var response = await AccountJourney.PostAsync(client, Route, new { confirmedEmail }, Ct);
        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        using var body = await response.Content.ReadFromJsonAsync<JsonDocument>(Ct);
        Assert.Equal(expectedState, body!.RootElement.GetProperty("state").GetString());
        return body.RootElement.GetProperty("id").GetGuid();
    }
}
