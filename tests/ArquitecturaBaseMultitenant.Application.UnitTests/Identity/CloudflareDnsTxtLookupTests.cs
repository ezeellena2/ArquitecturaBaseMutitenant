using System.Collections.Concurrent;
using System.Net;
using System.Text;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Infrastructure.Http;
using ArquitecturaBaseMultitenant.Infrastructure.Identity;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http.Resilience;
using Microsoft.Extensions.Logging;
using Polly.CircuitBreaker;
using Polly.RateLimiting;
using Polly.Timeout;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Identity;

public sealed class CloudflareDnsTxtLookupTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task FindTxtRecordsAsync_parses_txt_records_and_handles_nxdomain()
    {
        using var okHandler = new StubHandler((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(
                """{"Status":0,"Answer":[{"type":1,"data":"1.1.1.1"},{"type":16,"data":"\"mt-verify=abc123\""}]}""",
                Encoding.UTF8,
                "application/dns-json"),
        }));
        var okLookup = new CloudflareDnsTxtLookup(new HttpClient(okHandler));

        var found = await okLookup.FindTxtRecordsAsync("acme.example.test", Ct);

        Assert.True(found.IsSuccess);
        Assert.Equal(["mt-verify=abc123"], found.Value);

        using var nxHandler = new StubHandler((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("""{"Status":3}""", Encoding.UTF8, "application/dns-json"),
        }));
        var nxLookup = new CloudflareDnsTxtLookup(new HttpClient(nxHandler));

        var empty = await nxLookup.FindTxtRecordsAsync("missing.example.test", Ct);

        Assert.True(empty.IsSuccess);
        Assert.Empty(empty.Value);
    }

    [Theory]
    [InlineData("polly-timeout")]
    [InlineData("broken-circuit")]
    [InlineData("rate-limit")]
    [InlineData("network")]
    [InlineData("socket-timeout")]
    public async Task FindTxtRecordsAsync_maps_polly_and_transport_failures_to_DnsUnavailable(string failure)
    {
        using var handler = new StubHandler((_, _) => throw (failure switch
        {
            "polly-timeout" => (Exception)new TimeoutRejectedException(),
            "broken-circuit" => new BrokenCircuitException(),
            "rate-limit" => new RateLimiterRejectedException(),
            "network" => new HttpRequestException("dns endpoint unreachable"),
            _ => new TaskCanceledException("http client timeout"),
        }));
        var lookup = new CloudflareDnsTxtLookup(new HttpClient(handler));

        var result = await lookup.FindTxtRecordsAsync("acme.example.test", Ct);

        Assert.True(result.IsFailure);
        Assert.Equal(TenantDomainErrors.DnsUnavailableCode, result.Error.Code);
    }

    [Fact]
    public async Task FindTxtRecordsAsync_propagates_caller_cancellation()
    {
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();
        using var handler = new StubHandler((_, token) => Task.FromCanceled<HttpResponseMessage>(token));
        var lookup = new CloudflareDnsTxtLookup(new HttpClient(handler));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            lookup.FindTxtRecordsAsync("acme.example.test", cts.Token));
    }

    [Theory]
    [InlineData(ExternalHttpProfile.ProviderApi, false)]
    [InlineData(ExternalHttpProfile.ProviderApi, true)]
    [InlineData(ExternalHttpProfile.ExternalMediaNoRedirect, false)]
    [InlineData(ExternalHttpProfile.PublicLookup, false)]
    public void External_http_profiles_configure_no_redirect_pooled_sockets_and_expected_resilience(
        ExternalHttpProfile profile,
        bool withExplicitResilience)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.ConfigureHttpClientDefaults(builder => builder.AddStandardResilienceHandler());

        var timeout = withExplicitResilience ? TimeSpan.FromSeconds(20) : (TimeSpan?)null;
        var connectTimeout = profile == ExternalHttpProfile.ProviderApi ? TimeSpan.FromSeconds(10) : (TimeSpan?)null;
        services.AddExternalHttpClient("probe", profile, resilienceTimeout: timeout, connectTimeout: connectTimeout);

        using var provider = services.BuildServiceProvider();
        var chain = HandlerChain(provider.GetRequiredService<IHttpMessageHandlerFactory>().CreateHandler("probe")).ToArray();

        var sockets = Assert.IsType<SocketsHttpHandler>(chain[^1]);
        Assert.False(sockets.AllowAutoRedirect);
        Assert.Equal(ExternalHttpClientExtensions.PooledConnectionLifetime, sockets.PooledConnectionLifetime);
        if (connectTimeout is { } expectedConnect)
        {
            Assert.Equal(expectedConnect, sockets.ConnectTimeout);
        }

        var expectsResilience = profile == ExternalHttpProfile.PublicLookup || withExplicitResilience;
        Assert.Equal(expectsResilience, chain.Any(handler => handler is ResilienceHandler));
    }

    [Fact]
    public async Task External_http_profiles_strip_raw_http_loggers_disable_post_retries_and_never_open_a_shared_circuit()
    {
        using var logs = new CapturedLogProvider();
        var calls = 0;
        using var stub = new StubHandler((request, _) =>
        {
            Interlocked.Increment(ref calls);
            var status = request.RequestUri!.AbsolutePath.Contains("/broken", StringComparison.Ordinal)
                ? HttpStatusCode.ServiceUnavailable
                : HttpStatusCode.OK;
            return Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent("{}") });
        });

        var services = new ServiceCollection();
        services.AddLogging(logging => logging.SetMinimumLevel(LogLevel.Trace).AddProvider(logs));
        services.ConfigureHttpClientDefaults(builder => builder.AddStandardResilienceHandler(options =>
        {
            options.Retry.MaxRetryAttempts = 2;
            options.Retry.Delay = TimeSpan.Zero;
        }));
        services.AddExternalHttpClient("provider", ExternalHttpProfile.ProviderApi, resilienceTimeout: TimeSpan.FromSeconds(15))
            .ConfigurePrimaryHttpMessageHandler(() => stub);

        await using var provider = services.BuildServiceProvider();
        var client = provider.GetRequiredService<IHttpClientFactory>().CreateClient("provider");

        for (var index = 0; index < 120; index++)
        {
            using var post = new HttpRequestMessage(HttpMethod.Post, "https://provider.invalid/broken?secret=raw-query-token")
            {
                Content = new StringContent("{}"),
            };
            using var failed = await client.SendAsync(post, Ct);
            Assert.Equal(HttpStatusCode.ServiceUnavailable, failed.StatusCode);
        }

        Assert.Equal(120, calls);

        using var healthy = await client.GetAsync(new Uri("https://provider.invalid/healthy?secret=raw-query-token"), Ct);
        Assert.Equal(HttpStatusCode.OK, healthy.StatusCode);
        Assert.DoesNotContain(logs.Categories, category => category.StartsWith("System.Net.Http.HttpClient", StringComparison.Ordinal));
        Assert.DoesNotContain(logs.Messages, message => message.Contains("raw-query-token", StringComparison.Ordinal));
    }

    private static IEnumerable<HttpMessageHandler> HandlerChain(HttpMessageHandler root)
    {
        for (var current = root; current is not null; current = (current as DelegatingHandler)?.InnerHandler)
        {
            yield return current;
        }
    }

    private sealed class StubHandler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> send) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            send(request, cancellationToken);
    }

    private sealed class CapturedLogProvider : ILoggerProvider
    {
        private readonly ConcurrentQueue<(string Category, string Message)> _entries = new();

        public IEnumerable<string> Categories => _entries.Select(entry => entry.Category);

        public IEnumerable<string> Messages => _entries.Select(entry => entry.Message);

        public ILogger CreateLogger(string categoryName) => new CapturedLogger(categoryName, _entries);

        public void Dispose()
        {
        }

        private sealed class CapturedLogger(string category, ConcurrentQueue<(string Category, string Message)> entries) : ILogger
        {
            public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

            public bool IsEnabled(LogLevel logLevel) => true;

            public void Log<TState>(
                LogLevel logLevel,
                EventId eventId,
                TState state,
                Exception? exception,
                Func<TState, Exception?, string> formatter) =>
                entries.Enqueue((category, formatter(state, exception)));
        }
    }
}
