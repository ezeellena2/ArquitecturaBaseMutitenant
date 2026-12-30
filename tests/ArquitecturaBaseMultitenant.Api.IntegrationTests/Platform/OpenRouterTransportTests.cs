using System.Net;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Platform;
using ArquitecturaBaseMultitenant.Infrastructure.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Platform;

/// <summary>Prueba el registro aislado de la conexión común, sin iniciar la aplicación ni cargar módulos opcionales.</summary>
public sealed class OpenRouterTransportTests
{
    [Fact]
    public void The_registered_transport_disables_redirects_and_cookies()
    {
        var services = new ServiceCollection();
        services.AddSingleton(TimeProvider.System);
        services.AddOpenRouterAccountClient();
        var inspected = false;
        services.ConfigureAll<HttpClientFactoryOptions>(options => options.HttpMessageHandlerBuilderActions.Add(builder =>
        {
            var handler = Assert.IsType<SocketsHttpHandler>(builder.PrimaryHandler);
            Assert.False(handler.AllowAutoRedirect);
            Assert.False(handler.UseCookies);
            Assert.Equal(ExternalHttpClientExtensions.PooledConnectionLifetime, handler.PooledConnectionLifetime);
            inspected = true;
        }));

        using var provider = services.BuildServiceProvider();
        Assert.NotNull(provider.GetRequiredService<IOpenRouterAccountClient>());
        Assert.True(inspected);
    }

    [Fact]
    public async Task The_account_client_works_without_the_assistant_and_does_not_inherit_retries()
    {
        var services = new ServiceCollection();
        services.AddSingleton(TimeProvider.System);
        services.ConfigureHttpClientDefaults(builder => builder.AddStandardResilienceHandler(options =>
        {
            options.Retry.MaxRetryAttempts = 2;
            options.Retry.Delay = TimeSpan.Zero;
        }));
        services.AddOpenRouterAccountClient();
        using var probe = new Probe();
        services.ConfigureAll<HttpClientFactoryOptions>(options => options.HttpMessageHandlerBuilderActions.Add(builder =>
        {
            builder.PrimaryHandler.Dispose();
            builder.PrimaryHandler = probe;
        }));

        await using var provider = services.BuildServiceProvider();
        var client = provider.GetRequiredService<IOpenRouterAccountClient>();
        var ct = TestContext.Current.CancellationToken;
        Assert.Null(await client.CheckAsync("unavailable", ct));
        Assert.Equal(1, probe.Calls);
        Assert.Null(await client.CheckAsync("redirect", ct));
        Assert.Equal(2, probe.Calls);
        Assert.NotNull(await client.CheckAsync("working", ct));
        Assert.Equal(3, probe.Calls);
    }

    private sealed class Probe : HttpMessageHandler
    {
        public int Calls { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Calls++;
            Assert.Equal("https://openrouter.ai/api/v1/key", request.RequestUri!.AbsoluteUri);
            Assert.False(request.Headers.Contains("Cookie"));
            var response = request.Headers.Authorization?.Parameter switch
            {
                "unavailable" => new HttpResponseMessage(HttpStatusCode.ServiceUnavailable),
                "redirect" => new HttpResponseMessage(HttpStatusCode.TemporaryRedirect)
                {
                    Headers = { Location = new Uri("https://other.invalid/") },
                },
                "working" => new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent("""{"data":{"is_management_key":false,"expires_at":null}}"""),
                },
                _ => throw new InvalidOperationException("Unexpected test credential."),
            };
            return Task.FromResult(response);
        }
    }
}
