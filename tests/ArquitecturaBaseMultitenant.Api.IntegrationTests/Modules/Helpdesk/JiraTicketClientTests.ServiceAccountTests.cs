using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using ArquitecturaBaseMultitenant.Infrastructure.Http;
using ArquitecturaBaseMultitenant.Infrastructure.Modules.Helpdesk;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Helpdesk;

/// <summary>La cuenta nativa usa la nube del sitio elegido. El simulador rechaza cualquier destino inesperado.</summary>
public sealed partial class JiraTicketClientTests
{
    private const string CloudSite = "https://equipo.atlassian.net";
    private const string Cloud = "f6eb37cf-b80a-487a-abb7-6b65760e1fad";
    private const string Gateway = "https://api.atlassian.com/ex/jira/" + Cloud;
    private const string NativeEmail = "bot@serviceaccount.atlassian.com";

    [Theory]
    [InlineData(NativeEmail, Gateway)]
    [InlineData("bot@SERVICEACCOUNT.atlassian.com", Gateway)]
    [InlineData("bot@example.test", CloudSite)]
    public async Task Native_identity_only_sends_the_key_to_the_bound_destination(string email, string origin)
    {
        using var transport = new CloudTransport();
        var result = await new JiraAccountClient(transport, []).CheckAsync(new(CloudSite, Email.Create(email).Value, "synthetic", null), Ct);
        Assert.Equal("cuenta", result.AccountId);
        Assert.Null(result.Permissions);
        Assert.Equal(origin == Gateway ? 1 : 0, transport.Lookups);
        Assert.Equal(origin + "/rest/api/3/myself", Assert.Single(transport.Authenticated));
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("{\"cloudId\":\"../otro\"}")]
    [InlineData("{\"cloudId\":\"00000000-0000-0000-0000-000000000000\"}")]
    [InlineData("{\"cloudId\":\"" + Cloud + "\",\"cloudId\":\"" + Cloud + "\"}")]
    [InlineData("not json")]
    [InlineData(null)]
    public async Task Native_invalid_discovery_never_sends_the_key(string? discovery)
    {
        using var transport = new CloudTransport { Discovery = discovery };
        var result = await new JiraAccountClient(transport, [new Project("SOP")]).CheckAsync(new(CloudSite, Email.Create(NativeEmail).Value, "synthetic", null), Ct);
        Assert.Null(result.AccountId);
        Assert.Null(result.Permissions);
        Assert.Empty(transport.Authenticated);
        using var http = transport.CreateClient("");
        Assert.Equal(HelpdeskTicketOutcome.Unavailable, (await NativeClient(http).CreateAsync(Draft, Ct)).Outcome);
        Assert.Empty(transport.Authenticated);
    }

    [Theory]
    [InlineData(Gateway, true)]
    [InlineData(CloudSite, true)]
    [InlineData("https://otro.atlassian.net", false)]
    [InlineData("https://api.atlassian.com/ex/jira/88bed66d-4409-4b37-9699-f38d953beb59", false)]
    public async Task Native_creation_checks_the_issue_origin_and_reporter(string origin, bool linked)
    {
        using var transport = new CloudTransport { ResponseOrigin = origin };
        using var http = transport.CreateClient("");
        var result = await NativeClient(http).CreateAsync(Draft, Ct);
        Assert.Equal(linked ? HelpdeskTicketOutcome.Linked : HelpdeskTicketOutcome.Uncertain, result.Outcome);
        Assert.Equal(1, transport.Lookups);
        Assert.Equal(Gateway + "/rest/api/3/issue", Assert.Single(transport.Authenticated));
    }

    private static JiraTicketClient NativeClient(HttpClient http)
    {
        using var scene = new Scene(_ => throw new InvalidOperationException());
        scene.Configuration.Jira.BaseUrl = CloudSite;
        scene.Configuration.Jira.AccountEmail = NativeEmail;
        return new JiraTicketClient(http, Options.Create(scene.Configuration), new FakeTimeProvider(), "cuenta");
    }

    private sealed class CloudTransport : HttpMessageHandler, IHttpClientFactory
    {
        public List<string> Authenticated { get; } = [];
        public int Lookups { get; private set; }
        public string? Discovery { get; init; } = "{\"cloudId\":\"" + Cloud + "\"}";
        public string ResponseOrigin { get; init; } = CloudSite;
        public Func<HttpResponseMessage>? Permissions { get; init; }
        public bool Active { get; init; } = true;
        public Action? Hanging { get; init; }
        public HttpClient CreateClient(string name) => new(this, false);

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            var url = request.RequestUri!.AbsoluteUri;
            if (url == CloudSite + "/_edge/tenant_info")
            {
                Assert.Equal(HttpMethod.Get, request.Method);
                Assert.Null(request.Headers.Authorization);
                Lookups++;
                if (Discovery is null) return new(HttpStatusCode.Redirect);
                return new(HttpStatusCode.OK) { Content = new StringContent(Discovery, Encoding.UTF8, "application/json") };
            }

            Authenticated.Add(url);
            Assert.Equal("Basic", request.Headers.Authorization?.Scheme);
            if (request.Method == HttpMethod.Get && url.Contains("/mypermissions?", StringComparison.Ordinal))
            {
                Hanging?.Invoke();
                if (Hanging is not null) await Task.Delay(Timeout.Infinite, ct);
                return Permissions!();
            }
            if (request.Method == HttpMethod.Get) return Json(new { active = Active, accountId = "cuenta" });
            Assert.Equal(HttpMethod.Post, request.Method);
            var fields = (await request.Content!.ReadFromJsonAsync<JsonElement>(ct)).GetProperty("fields");
            Assert.Equal("cuenta", fields.GetProperty("reporter").GetProperty("id").GetString());
            Assert.Equal("SOP", fields.GetProperty("project").GetProperty("key").GetString());
            return Json(new { id = "123", key = "SOP-4", self = ResponseOrigin + "/rest/api/3/issue/123" }, HttpStatusCode.Created);
        }
    }
}
