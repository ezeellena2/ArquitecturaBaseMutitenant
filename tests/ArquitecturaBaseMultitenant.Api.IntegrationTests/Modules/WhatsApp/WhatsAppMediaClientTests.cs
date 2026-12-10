using System.Net;
using System.Text;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.WhatsApp;

public sealed class WhatsAppMediaClientTests
{
    private const string Id = "12345678901234567890123456";
    private const string PhoneId = "555123";
    private const string Token = "token-de-prueba";
    private const string MediaUrl = "https://lookaside.fbsbx.com/media?signature=example";
    private const string Hash = "039058c6f2c0cb492c533b0a4d14ef77cc0f78abccced5287d84a1a2011cfb81";
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("https://lookaside.fbsbx.com/media?signature=example", "\"3\"")]
    [InlineData("https://media-fra1.FBCDN.net/media", "3")]
    [InlineData("https://mmg.whatsapp.net/media", "3")]
    public async Task Download_preserves_the_numeric_id_and_streams_only_from_the_allowed_url(string url, string size)
    {
        using var payload = new MemoryStream([1, 2, 3]);
        var requests = 0;
        using var http = Transport((request, _) =>
        {
            Assert.Equal(HttpMethod.Get, request.Method);
            AssertBearer(request);
            if (++requests == 1)
            {
                Assert.Equal($"https://graph.facebook.com/v26.0/{Id}?phone_number_id={PhoneId}", request.RequestUri!.AbsoluteUri);
                return Task.FromResult(Metadata(url, size: size));
            }

            Assert.Equal(new Uri(url), request.RequestUri);
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StreamContent(payload) });
        });
        var client = CreateClient(http);

        var result = await client.DownloadAsync(Id, PhoneId, Token, async (media, ct) =>
        {
            Assert.Equal(Id, media.Id);
            Assert.Equal("image/jpeg", media.MediaType);
            Assert.Equal(3, media.ByteLength);
            Assert.Equal(Hash, media.Sha256);
            Assert.True(payload.CanRead);
            using var buffer = new MemoryStream();
            await media.Content.CopyToAsync(buffer, ct);
            return buffer.ToArray();
        }, Ct);

        Assert.Equal(WhatsAppMediaOutcome.Success, result.Outcome);
        Assert.Equal(new byte[] { 1, 2, 3 }, result.Value);
        Assert.Equal(2, requests);
        Assert.False(payload.CanRead);
    }

    [Theory]
    [InlineData("http://lookaside.fbsbx.com/media")]
    [InlineData("https://notfbcdn.net/media")]
    [InlineData("https://fbcdn.net/media")]
    [InlineData("https://cdn.fbcdn.net.example.invalid/media")]
    [InlineData("https://cdn.fbcdn.net:444/media")]
    [InlineData("https://user@cdn.fbcdn.net/media")]
    [InlineData("https://lookaside.fbsbx.com@elsewhere.example.invalid/media")]
    public async Task An_unapproved_download_destination_never_receives_a_request(string url)
    {
        using var http = Transport((request, _) =>
        {
            Assert.Equal("graph.facebook.com", request.RequestUri!.Host);
            return Task.FromResult(Metadata(url));
        });
        var result = await CreateClient(http).DownloadAsync(Id, PhoneId, Token, NoConsume, Ct);

        Assert.Equal(WhatsAppMediaOutcome.Rejected, result.Outcome);
    }

    [Fact]
    public async Task A_malformed_identifier_cannot_change_the_graph_address()
    {
        using var http = Transport((_, _) => throw new InvalidOperationException("No request expected."));
        var result = await CreateClient(http).DownloadAsync("../123?extra=1", PhoneId, Token, NoConsume, Ct);

        Assert.Equal(WhatsAppMediaOutcome.Rejected, result.Outcome);
    }

    [Fact]
    public async Task A_redirect_does_not_send_the_bearer_to_its_location()
    {
        var requests = 0;
        using var http = Transport((request, _) =>
        {
            if (++requests == 1) return Task.FromResult(Metadata(MediaUrl));
            Assert.Equal(new Uri(MediaUrl), request.RequestUri);
            var redirect = new HttpResponseMessage(HttpStatusCode.Redirect);
            redirect.Headers.Location = new Uri("https://redirect.example.invalid/elsewhere");
            return Task.FromResult(redirect);
        });

        var result = await CreateClient(http).DownloadAsync(Id, PhoneId, Token, NoConsume, Ct);

        Assert.Equal(WhatsAppMediaOutcome.Rejected, result.Outcome);
        Assert.Equal(2, requests);
    }

    [Fact]
    public async Task A_download_url_not_found_can_be_resolved_again_on_the_next_attempt()
    {
        using var http = Transport((request, _) => Task.FromResult(request.RequestUri!.Host == "graph.facebook.com"
            ? Metadata(MediaUrl) : new HttpResponseMessage(HttpStatusCode.NotFound)));

        var result = await CreateClient(http).DownloadAsync(Id, PhoneId, Token, NoConsume, Ct);

        Assert.Equal(WhatsAppMediaOutcome.Unavailable, result.Outcome);
    }

    [Theory]
    [InlineData("http://media.example.test")]
    [InlineData("*.127.0.0.1")]
    [InlineData(".media.example.test")]
    [InlineData("*example.test")]
    public void Startup_rejects_malformed_media_host_patterns(string pattern)
    {
        using var provider = BuildServices(pattern);

        var error = Assert.Throws<OptionsValidationException>(() => provider.GetRequiredService<IStartupValidator>().Validate());

        Assert.Contains("WhatsApp:MediaHosts", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Registration_replaces_default_hosts_and_disables_redirects_and_shared_cookies()
    {
        using var provider = BuildServices("*.media.example.test");
        var options = provider.GetRequiredService<IOptions<WhatsAppOptions>>().Value;
        Assert.Equal(["*.media.example.test"], options.MediaHosts);
        var factory = provider.GetRequiredService<IHttpMessageHandlerFactory>();
        var handler = factory.CreateHandler(nameof(IWhatsAppMediaClient));
        while (handler is DelegatingHandler { InnerHandler: { } inner }) handler = inner;

        var sockets = Assert.IsType<SocketsHttpHandler>(handler);
        Assert.False(sockets.AllowAutoRedirect);
        Assert.False(sockets.UseCookies);
        Assert.IsType<WhatsAppMediaClient>(provider.GetRequiredService<IWhatsAppMediaClient>());
    }

    [Fact]
    public async Task The_90_second_budget_includes_metadata_and_the_body_reader()
    {
        var clock = new FakeTimeProvider();
        var requests = 0;
        using var http = Transport((_, _) =>
        {
            if (++requests != 1) return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new ByteArrayContent([1, 2, 3]),
            });
            clock.Advance(TimeSpan.FromSeconds(89));
            return Task.FromResult(Metadata(MediaUrl));
        });
        var consumed = false;

        var result = await CreateClient(http, clock).DownloadAsync(Id, PhoneId, Token, (_, ct) =>
        {
            consumed = true;
            Assert.False(ct.IsCancellationRequested);
            clock.Advance(TimeSpan.FromSeconds(1));
            ct.ThrowIfCancellationRequested();
            return Task.FromResult(true);
        }, Ct);

        Assert.True(consumed);
        Assert.Equal(WhatsAppMediaOutcome.Unavailable, result.Outcome);
        Assert.Equal(2, requests);
    }

    [Fact]
    public async Task Cancellation_requested_by_the_caller_propagates()
    {
        using var caller = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        using var http = Transport((_, ct) =>
        {
            caller.Cancel();
            ct.ThrowIfCancellationRequested();
            return Task.FromResult(Metadata(MediaUrl));
        });

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            CreateClient(http).DownloadAsync(Id, PhoneId, Token, NoConsume, caller.Token));
    }

    [Fact]
    public async Task Upload_posts_the_file_to_media_without_sending_a_message()
    {
        using var http = Transport(async (request, ct) =>
        {
            Assert.Equal(HttpMethod.Post, request.Method);
            Assert.Equal($"https://graph.facebook.com/v26.0/{PhoneId}/media", request.RequestUri!.AbsoluteUri);
            AssertBearer(request);
            var body = await request.Content!.ReadAsStringAsync(ct);
            Assert.Equal("multipart/form-data", request.Content.Headers.ContentType!.MediaType);
            Assert.Contains("messaging_product", body, StringComparison.Ordinal);
            Assert.Contains("whatsapp", body, StringComparison.Ordinal);
            Assert.Contains("archivo.pdf", body, StringComparison.Ordinal);
            Assert.Contains("application/pdf", body, StringComparison.Ordinal);
            Assert.Contains("contenido", body, StringComparison.Ordinal);
            return Json(HttpStatusCode.OK, $$"""{"id":{{Id}}}""");
        });
        using var payload = new MemoryStream("contenido"u8.ToArray());

        var result = await CreateClient(http).UploadAsync(PhoneId, Token, payload, "application/pdf", "archivo.pdf", Ct);

        Assert.Equal(WhatsAppMediaOutcome.Success, result.Outcome);
        Assert.Equal(Id, result.MediaId);
        Assert.False(payload.CanRead);
    }

    [Theory]
    [InlineData(HttpStatusCode.BadRequest, WhatsAppMediaOutcome.Rejected)]
    [InlineData(HttpStatusCode.Unauthorized, WhatsAppMediaOutcome.Rejected)]
    [InlineData(HttpStatusCode.TooManyRequests, WhatsAppMediaOutcome.Unavailable)]
    [InlineData(HttpStatusCode.ServiceUnavailable, WhatsAppMediaOutcome.Unavailable)]
    public async Task Upload_distinguishes_a_provider_rejection_from_an_unavailable_service(HttpStatusCode status,
        WhatsAppMediaOutcome outcome)
    {
        using var http = Transport((_, _) => Task.FromResult(Json(status,
            """{"error":{"code":123,"message":"datos que no deben salir"}}""")));
        using var payload = new MemoryStream([1, 2, 3]);

        var result = await CreateClient(http).UploadAsync(PhoneId, Token, payload, "application/pdf", "archivo.pdf", Ct);

        Assert.Equal(outcome, result.Outcome);
        Assert.Equal(123, result.MetaErrorCode);
        Assert.Null(result.MediaId);
        Assert.DoesNotContain("datos", result.ToString(), StringComparison.Ordinal);
    }

    private static Task<bool> NoConsume(WhatsAppMediaDownload media, CancellationToken ct) =>
        throw new InvalidOperationException("No media should reach the consumer.");

    private static WhatsAppMediaClient CreateClient(HttpClient client, TimeProvider? clock = null) =>
        new(client, Options.Create(new WhatsAppOptions()), clock ?? TimeProvider.System);

    private static ServiceProvider BuildServices(string pattern)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["WhatsApp:MediaHosts:0"] = pattern,
        }).Build();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<IConfiguration>(configuration);
        services.AddSingleton(TimeProvider.System);
        services.AddWhatsAppModule(configuration);
        return services.BuildServiceProvider();
    }

    private static HttpClient Transport(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> send) =>
        new(new StubHandler(send)) { BaseAddress = new Uri("https://graph.facebook.com/") };

    private static HttpResponseMessage Metadata(string url, string size = "3") => Json(HttpStatusCode.OK,
        $$"""{"id":{{Id}},"url":"{{url}}","mime_type":"image/jpeg","file_size":{{size}},"sha256":"{{Hash}}","messaging_product":"whatsapp"}""");

    private static HttpResponseMessage Json(HttpStatusCode status, string body) =>
        new(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };

    private static void AssertBearer(HttpRequestMessage request)
    {
        Assert.Equal("Bearer", request.Headers.Authorization?.Scheme);
        Assert.Equal(Token, request.Headers.Authorization?.Parameter);
    }

    private sealed class StubHandler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> send) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            send(request, cancellationToken);
    }
}
