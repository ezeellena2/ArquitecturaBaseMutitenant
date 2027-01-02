using System.Net;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Platform;
using ArquitecturaBaseMultitenant.Infrastructure.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http;
using Microsoft.Extensions.Time.Testing;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Platform;

/// <summary>Solo cuenta un costo que la cuenta informa para esa misma generación.</summary>
public sealed class OpenRouterReceiptClientTests
{
    [Theory]
    [InlineData(200, """{"data":{"id":"gen-1","total_cost":0.000213,"is_byok":false}}""", "0.000213")]
    [InlineData(200, """{"data":{"id":"gen-1","total_cost":0}}""", "0")]
    [InlineData(200, """{"data":{"id":"gen-1","total_cost":1.5e-5,"is_byok":false,"upstream_inference_cost":9}}""", "0.000015")]
    [InlineData(200, """{"data":{"id":"gen-1","total_cost":0.001,"is_byok":true,"upstream_inference_cost":0.02}}""", "0.021")]
    [InlineData(200, """{"data":{"id":"gen-2","total_cost":0.000213}}""", null)]
    [InlineData(200, """{"data":{"total_cost":0.000213}}""", null)]
    [InlineData(200, """{"data":{"id":"gen-1","total_cost":-1}}""", null)]
    [InlineData(200, """{"data":{"id":"gen-1","total_cost":"0.1"}}""", null)]
    [InlineData(200, """{"data":{"id":"gen-1"}}""", null)]
    [InlineData(200, """{"data":{"id":"gen-1","total_cost":1},"error":{}}""", null)]
    [InlineData(404, """{"data":{"id":"gen-1","total_cost":1}}""", null)]
    [InlineData(503, "", null)]
    public async Task Only_the_account_total_for_the_same_generation_counts(int status, string body, string? expected)
    {
        using var handler = new Account(status, body);
        using var http = new HttpClient(handler);
        var cost = await new OpenRouterReceiptClient(http, new FakeTimeProvider())
            .FindCostAsync("ficticia", "gen-1", TestContext.Current.CancellationToken);
        Assert.Equal(expected is null ? null : decimal.Parse(expected, System.Globalization.CultureInfo.InvariantCulture), cost);
        Assert.Equal(1, handler.Calls);
    }

    [Fact]
    public async Task A_hung_account_is_abandoned_after_fifteen_seconds()
    {
        var clock = new FakeTimeProvider();
        using var hung = new Hung();
        var services = new ServiceCollection().AddSingleton<TimeProvider>(clock);
        services.AddOpenRouterAccountClient();
        services.ConfigureAll<HttpClientFactoryOptions>(options =>
            options.HttpMessageHandlerBuilderActions.Add(builder => builder.PrimaryHandler = hung));
        await using var provider = services.BuildServiceProvider();
        var reading = provider.GetRequiredService<IOpenRouterReceiptClient>()
            .FindCostAsync("ficticia", "gen-1", TestContext.Current.CancellationToken);
        clock.Advance(TimeSpan.FromSeconds(14));
        Assert.False(reading.IsCompleted);
        clock.Advance(TimeSpan.FromSeconds(1));
        Assert.Null(await reading.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken));
    }

    private sealed class Hung : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            await Task.Delay(Timeout.Infinite, cancellationToken);
            throw new InvalidOperationException();
        }
    }

    private sealed class Account(int status, string body) : HttpMessageHandler
    {
        public int Calls { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Calls++;
            Assert.Equal(HttpMethod.Get, request.Method);
            Assert.Equal("https://openrouter.ai/api/v1/generation?id=gen-1", request.RequestUri!.AbsoluteUri);
            Assert.Equal("Bearer ficticia", request.Headers.Authorization?.ToString());
            return Task.FromResult(new HttpResponseMessage((HttpStatusCode)status) { Content = new StringContent(body) });
        }
    }
}
