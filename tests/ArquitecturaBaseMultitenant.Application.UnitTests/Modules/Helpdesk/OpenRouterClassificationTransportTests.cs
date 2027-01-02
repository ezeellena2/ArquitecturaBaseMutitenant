using System.Net;
using System.Text;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Models.OpenRouter;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.UnitTests.Services.OpenRouter;
using ArquitecturaBaseMultitenant.Domain.Users;
using ArquitecturaBaseMultitenant.Infrastructure.StructuredData;
using Microsoft.Extensions.Logging.Abstractions;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.Helpdesk;

/// <summary>Clasificación con el permiso de Soporte y un controlador HTTP local. No hay sockets ni claves reales.</summary>
public sealed class OpenRouterClassificationTransportTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private const string Complete = """
        {"model":"test-model","choices":[{"finish_reason":"stop","message":{"role":"assistant","content":"{\"priorityId\":\"normal\",\"componentId\":\"web\"}"}}]}
        """;
    private static RequestClassificationInput Input => new("Problem", "Pedido ficticio", "Usá otra cuenta",
        [new("normal", "Normal")], [new("web", "Sitio")]);

    [Fact]
    public async Task Only_the_authorized_post_reaches_http_and_only_the_body_of_the_request_is_user_data()
    {
        using var bank = new PlatformClassificationBudgetTests.Bank();
        using var handler = new Local();
        using var http = new HttpClient(handler);
        var transport = Client(bank, http);
        var permit = await ClaimAsync(bank);
        var result = await new PlatformRequestClassifier(transport).ClassifyAsync(Input, _ =>
            Task.FromResult<RequestClassificationPermit?>(permit), Ct);
        Assert.True(result.IsSuccess);
        Assert.Equal(new RequestClassification("normal", "web"), result.Value);
        Assert.Null(await transport.SendOnceAsync(permit, "otra", "{}", Ct));
        Assert.Equal(1, handler.Sends);
        Assert.Equal("Bearer test-only", handler.Authorization);
        Assert.DoesNotContain("test-only", handler.Body);
        Assert.DoesNotContain("sealed-test", handler.Body);
        Assert.DoesNotContain(permit.Attempt!.AttemptId.ToString(), handler.Body);
        Assert.DoesNotContain(permit.Attempt.OperationId.ToString(), handler.Body);
        using var json = JsonDocument.Parse(handler.Body);
        var root = json.RootElement;
        Assert.Equal("test-model", root.GetProperty("model").GetString());
        Assert.Equal(64, root.GetProperty("max_tokens").GetInt32());
        Assert.False(root.GetProperty("stream").GetBoolean());
        var provider = root.GetProperty("provider");
        Assert.False(provider.GetProperty("allow_fallbacks").GetBoolean());
        Assert.Equal("deny", provider.GetProperty("data_collection").GetString());
        Assert.Equal("local", Assert.Single(provider.GetProperty("only").EnumerateArray()).GetString());
        var messages = root.GetProperty("messages");
        Assert.Equal(2, messages.GetArrayLength());
        Assert.Equal("system", messages[0].GetProperty("role").GetString());
        Assert.DoesNotContain(Input.Detail, messages[0].GetProperty("content").GetString()!);
        Assert.Equal("user", messages[1].GetProperty("role").GetString());
        using var data = JsonDocument.Parse(messages[1].GetProperty("content").GetString()!);
        Assert.Equal(Input.Detail, data.RootElement.GetProperty("detail").GetString());
    }

    [Theory]
    [InlineData("not-started")]
    [InlineData("wrong-model")]
    [InlineData("missing-route")]
    [InlineData("missing-limit")]
    [InlineData("rotation-during-preparation")]
    [InlineData("revoked-during-preparation")]
    public async Task Missing_or_obsolete_authorization_never_reaches_the_http_handler(string reason)
    {
        using var bank = new PlatformClassificationBudgetTests.Bank();
        using var handler = new Local();
        using var http = new HttpClient(handler);
        var permit = await ClaimAsync(bank);
        if (reason != "not-started") Assert.True(await permit.TryBeginSendAsync(Ct));
        if (reason == "rotation-during-preparation") bank.Platform.DuringOpen = () => bank.Platform.Version++;
        if (reason == "revoked-during-preparation")
            bank.Platform.DuringOpen = () => bank.Store.Scope = bank.Store.Scope with { OperationAllowed = false };
        var transport = Client(bank, http, reason == "wrong-model" ? "other" : "test-model",
            reason == "missing-route" ? "" : "local", reason == "missing-limit" ? 0 : 64);
        Assert.Null(await transport.SendOnceAsync(permit, "instrucción", "{}", Ct));
        Assert.Null(await Client(bank, http).SendOnceAsync(permit, "otra", "{}", Ct));
        Assert.Equal(0, handler.Sends);
    }

    [Fact]
    public async Task Only_one_transport_can_prepare_the_same_started_permit()
    {
        using var bank = new PlatformClassificationBudgetTests.Bank();
        using var handler = new Local();
        using var http = new HttpClient(handler);
        var permit = await ClaimAsync(bank);
        Assert.True(await permit.TryBeginSendAsync(Ct));
        Task<string?>? competing = null;
        bank.Platform.DuringOpen = () =>
        {
            bank.Platform.DuringOpen = null;
            competing = Client(bank, http).SendOnceAsync(permit, "segundo", "{}", Ct);
        };
        Assert.NotNull(await Client(bank, http).SendOnceAsync(permit, "primero", "{}", Ct));
        Assert.NotNull(competing);
        Assert.Null(await competing);
        Assert.Equal(1, handler.Sends);
    }

    [Theory]
    [InlineData("author/claude-mini-5.5", true)]
    [InlineData("author/claude-5.5-mini-20261015", true)]
    [InlineData("author/claude-5.5-mini", true)]
    [InlineData("author/claude-mini-5.6", false)]
    [InlineData("author/claude-mini-5.5-fast", false)]
    [InlineData("other/claude-mini-5.5", false)]
    public async Task Only_another_name_of_the_requested_model_is_accepted(string answered, bool accepted)
    {
        using var bank = new PlatformClassificationBudgetTests.Bank();
        using var handler = new Local(200, Complete.Replace("test-model", answered));
        using var http = new HttpClient(handler);
        var permit = await ClaimAsync(bank);
        var original = permit.Attempt!;
        const string model = "author/claude-mini-5.5";
        var binding = original.Binding with { Request = original.Binding.Request with { Model = model } };
        permit = new RequestClassificationPermit(original with { Binding = binding }, permit.Opened!, _ => Task.FromResult(true));
        Assert.True(await permit.TryBeginSendAsync(Ct));
        Assert.Equal(accepted, await Client(bank, http, model).SendOnceAsync(permit, "instrucción", "{}", Ct) is not null);
        Assert.Equal(1, handler.Sends);
    }

    [Theory]
    [InlineData(307, Complete)]
    [InlineData(429, Complete)]
    [InlineData(503, Complete)]
    [InlineData(200, "not-json")]
    [InlineData(200, "incomplete")]
    [InlineData(200, "substituted")]
    [InlineData(200, "ambiguous")]
    [InlineData(200, "error")]
    [InlineData(200, "refusal")]
    [InlineData(200, "duplicate")]
    [InlineData(200, "disconnected")]
    public async Task Rejection_or_uncertain_response_never_allows_another_post(int status, string response)
    {
        using var bank = new PlatformClassificationBudgetTests.Bank();
        using var handler = new Local(status, response);
        using var http = new HttpClient(handler);
        var permit = await ClaimAsync(bank);
        Assert.True(await permit.TryBeginSendAsync(Ct));
        var transport = Client(bank, http);
        Assert.Null(await transport.SendOnceAsync(permit, "instrucción", "{}", Ct));
        Assert.Null(await Client(bank, http).SendOnceAsync(permit, "instrucción", "{}", Ct));
        Assert.Equal(1, handler.Sends);
    }

    [Theory]
    [InlineData("purpose")]
    [InlineData("operation")]
    [InlineData("authorization")]
    [InlineData("owner")]
    [InlineData("operator")]
    [InlineData("connection")]
    public async Task A_different_binding_is_rejected_before_reading_the_key_even_if_the_callback_succeeds(string mismatch)
    {
        using var bank = new PlatformClassificationBudgetTests.Bank();
        using var handler = new Local();
        using var http = new HttpClient(handler);
        var original = await ClaimAsync(bank);
        var attempt = original.Attempt!;
        var binding = attempt.Binding;
        var opened = original.Opened!;
        switch (mismatch)
        {
            case "purpose": binding = binding with { Request = binding.Request with { Purpose = "other" } }; break;
            case "operation": attempt = attempt with { OperationId = Guid.NewGuid() }; break;
            case "authorization": attempt = attempt with { AttemptId = Guid.NewGuid() }; break;
            case "owner": binding = binding with { Request = binding.Request with { Owner = OpenRouterOwner.Organization } }; break;
            case "operator": binding = binding with { Actor = binding.Actor with { Access = Access.Business } }; break;
            case "connection":
                opened = opened with { Id = Guid.NewGuid() };
                binding = binding with { ConnectionId = opened.Id };
                break;
        }

        var permit = new RequestClassificationPermit(attempt with { Binding = binding }, opened, _ => Task.FromResult(true));
        Assert.True(await permit.TryBeginSendAsync(Ct));
        var reads = bank.Platform.RepositoryReads;
        Assert.Null(await Client(bank, http).SendOnceAsync(permit, "instrucción", "{}", Ct));
        Assert.Equal(reads, bank.Platform.RepositoryReads);
        Assert.Equal(0, handler.Sends);
    }

    private static OpenRouterClassificationTransport Client(PlatformClassificationBudgetTests.Bank bank, HttpClient http,
        string model = "test-model", string provider = "local", int maxTokens = 64) =>
        new(http, bank.Platform, bank.Platform, bank.Store.Clock, model, provider, maxTokens,
            NullLogger<OpenRouterClassificationTransport>.Instance);

    private static async Task<RequestClassificationPermit> ClaimAsync(PlatformClassificationBudgetTests.Bank bank)
    {
        var grant = bank.Add();
        var permit = await bank.Replica().TryClaimAsync(grant.OrganizationId, grant.RequestId, grant.AuthorizationId, Ct);
        Assert.NotNull(permit);
        return permit;
    }

    private sealed class Local(int status = 200, string response = Complete) : HttpMessageHandler
    {
        public int Sends { get; private set; }
        public string? Authorization { get; private set; }
        public string Body { get; private set; } = "";

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Sends++;
            Assert.Equal(HttpMethod.Post, request.Method);
            Assert.Equal("https://openrouter.ai/api/v1/chat/completions", request.RequestUri!.AbsoluteUri);
            Authorization = request.Headers.Authorization?.ToString();
            Body = await request.Content!.ReadAsStringAsync(cancellationToken);
            var content = response switch
            {
                "incomplete" => Complete.Replace("stop", "length"),
                "substituted" => Complete.Replace("test-model", "other"),
                "ambiguous" => Complete.Replace("]}", ",{}]}"),
                "error" => Complete.Insert(1, "\"error\":{},"),
                "refusal" => Complete.Replace("\"role\"", "\"refusal\":\"no\",\"role\""),
                "duplicate" => Complete.Insert(1, "\"model\":\"other\","),
                "disconnected" => throw new HttpRequestException(),
                _ => response,
            };
            return new HttpResponseMessage((HttpStatusCode)status)
            {
                Content = new StringContent(content, Encoding.UTF8, "application/json"),
            };
        }
    }
}
