using System.Net;
using System.Text;
using ArquitecturaBaseMultitenant.Infrastructure.Http;
using Microsoft.Extensions.Time.Testing;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Platform;

public sealed class OpenRouterAccountClientTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private static readonly DateTimeOffset Now = new(2026, 12, 30, 12, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData(200, """{"data":{"is_management_key":false,"expires_at":null,"limit_remaining":0}}""", true)]
    [InlineData(200, """{"data":{"is_management_key":false,"expires_at":"2026-12-30T12:00:01Z"}}""", true, 1)]
    [InlineData(200, """{"data":{"is_management_key":false,"expires_at":"2026-12-30T12:00:00Z"}}""", false)]
    [InlineData(200, """{"data":{"is_management_key":false,"expires_at":"bad"}}""", false)]
    [InlineData(200, """{"data":{"is_management_key":false,"expires_at":"2026-12-30T11:59:59Z"}}""", false)]
    [InlineData(200, """{"data":{"is_management_key":false,"expires_at":"2026-12-31T11:00:00"}}""", false)]
    [InlineData(200, """{"data":{"is_management_key":false,"expires_at":"2026-12-31"}}""", false)]
    [InlineData(200, """{"data":{"is_management_key":false,"expires_at":"2026-12-30T09:00:01-03:00"}}""", true, 1)]
    [InlineData(200, """{"data":{"is_management_key":false,"expires_at":null},"error":{}}""", false)]
    [InlineData(200, """{"data":{"is_management_key":true,"is_management_key":false,"expires_at":null}}""", false)]
    [InlineData(200, """{"data":{"is_management_key":true,"expires_at":null}}""", false)]
    [InlineData(200, """{"data":{"label":"not-a-proof"}}""", false)]
    [InlineData(200, """{"error":{"message":"rejected"}}""", false)]
    [InlineData(200, "<html>", false)]
    [InlineData(302, "redirect", false)]
    [InlineData(401, "unauthorized", false)]
    [InlineData(429, "slow down", false)]
    [InlineData(503, "offline", false)]
    public async Task A_key_check_is_one_read_at_the_fixed_destination(int status, string body, bool accepted, int? lifetimeSeconds = null)
    {
        using var transport = new Probe(_ => new HttpResponseMessage((HttpStatusCode)status)
        {
            Content = new StringContent(body, Encoding.UTF8, "application/json"),
        });
        using var http = new HttpClient(transport);
        var client = new OpenRouterAccountClient(http, new FakeTimeProvider(Now));
        var validity = await client.CheckAsync("sample-one", Ct);
        Assert.Equal(accepted, validity is not null);
        if (lifetimeSeconds is { } seconds)
        {
            Assert.Equal(Now.AddSeconds(seconds).UtcDateTime, validity?.ExpiresAtUtc);
            Assert.Equal(DateTimeKind.Utc, validity?.ExpiresAtUtc?.Kind);
        }
        else Assert.Null(validity?.ExpiresAtUtc);
        Assert.Equal(new[] { "sample-one" }, transport.Credentials);
        Assert.Null(http.DefaultRequestHeaders.Authorization);
    }

    [Fact]
    public async Task An_oversized_response_cannot_validate_a_credential()
    {
        using var transport = new Probe(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("""{"data":{"is_management_key":false,"expires_at":null}}""" + new string(' ', 1024 * 1024)),
        });
        using var http = new HttpClient(transport);
        Assert.Null(await new OpenRouterAccountClient(http, new FakeTimeProvider(Now)).CheckAsync("sample", Ct));
        Assert.Single(transport.Credentials);
    }

    [Fact]
    public async Task Failures_do_not_retry_or_mix_two_callers_and_cancellation_is_preserved()
    {
        using var transport = new Probe(index => index switch
        {
            1 => throw new HttpRequestException("Unavailable"),
            2 => throw new TaskCanceledException("Timeout"),
            _ => new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("""{"data":{"is_management_key":false,"expires_at":null}}"""),
            },
        });
        using var http = new HttpClient(transport);
        var client = new OpenRouterAccountClient(http, new FakeTimeProvider(Now));
        Assert.Null(await client.CheckAsync("one", Ct));
        Assert.Null(await client.CheckAsync("two", Ct));
        Assert.NotNull(await client.CheckAsync("three", Ct));
        using var canceled = new CancellationTokenSource();
        await canceled.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => client.CheckAsync("canceled", canceled.Token));
        Assert.Equal(new[] { "one", "two", "three" }, transport.Credentials);
    }

    private sealed class Probe(Func<int, HttpResponseMessage> reply) : HttpMessageHandler
    {
        public List<string> Credentials { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Assert.Equal(HttpMethod.Get, request.Method);
            Assert.Equal("https://openrouter.ai/api/v1/key", request.RequestUri!.AbsoluteUri);
            Assert.Null(request.Content);
            Assert.Equal("Bearer", request.Headers.Authorization?.Scheme);
            Credentials.Add(request.Headers.Authorization!.Parameter!);
            return Task.FromResult(reply(Credentials.Count));
        }
    }
}
