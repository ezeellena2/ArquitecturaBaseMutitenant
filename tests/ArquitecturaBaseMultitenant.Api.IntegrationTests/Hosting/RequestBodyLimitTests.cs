using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.Hosting;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Hosting;

/// <summary>KAN-685: un JSON que pasa el tope por defecto recibe 413 como ProblemDetails.</summary>
[Collection(ApiTestGroup.Name)]
public sealed class RequestBodyLimitTests(ApiFactory factory)
{
    [Fact]
    public async Task A_json_body_over_the_default_limit_is_rejected_with_413()
    {
        var ct = TestContext.Current.CancellationToken;
        using var host = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            services.AddSingleton<IStartupFilter>(new KestrelRequestFeatures())));
        using var client = host.CreateClient();
        client.DefaultRequestHeaders.Add("Idempotency-Key", Guid.NewGuid().ToString());
        var json = $$"""{"email":"{{new string('a', (int)RequestBodyLimits.Default)}}"}""";
        using var content = new StringContent(json, Encoding.UTF8, new MediaTypeHeaderValue("application/json"));

        using var response = await client.PostAsync("/api/auth/login-code", content, ct);

        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, response.StatusCode);
        using var problem = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
        Assert.False(string.IsNullOrEmpty(problem.RootElement.GetProperty("code").GetString()));
        Assert.False(string.IsNullOrEmpty(problem.RootElement.GetProperty("traceId").GetString()));
    }
}
