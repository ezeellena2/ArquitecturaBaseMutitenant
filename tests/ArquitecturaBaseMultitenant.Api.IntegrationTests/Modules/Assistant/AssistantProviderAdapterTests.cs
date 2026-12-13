using System.Net;
using System.Text;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Configuration;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.Users;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using ArquitecturaBaseMultitenant.Infrastructure.Modules.Assistant;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Options;
using System.Security.Cryptography;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Assistant;

public sealed class AssistantProviderAdapterTests
{
    [Theory]
    [InlineData(false, 2048)]
    [InlineData(true, 8192)]
    public async Task The_trusted_binding_sets_the_provider_output_cap(bool authoring, int expected)
    {
        var ct = TestContext.Current.CancellationToken;
        var rate = new Money(1m, CurrencyCode.Create("USD").Value);
        var model = new AssistantModelPriceResponse(Guid.NewGuid(), "Model", AssistantProvider.Anthropic, "claude-qualified",
            rate, rate, true, 1, new(true, true, true, true, true, [AssistantEffort.Low], 51200, 8192, rate, rate, rate, null));
        var configuration = new StaticConfiguration(new(AssistantMode.PlatformKey, model, null!, AssistantEffort.Low, 10, rate, 10));
        var chat = new AssistantChatContext
        {
            Binding = new(AssistantMode.PlatformKey, model.Id, model.ProviderModelId, AssistantEffort.Low) { OffersAuthoring = authoring },
        };
        var options = Options.Create(new AssistantOptions { Platform = new AssistantPlatformOptions { ApiKey = "isolated-provider" } });
        var identity = new ExecutionContextStub();
        var handler = new RecordingHandler(200);
        await using var db = new ApplicationDbContext(new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseNpgsql("Host=127.0.0.1;Port=1;Database=unused").UseModel(new ModelBuilder().FinalizeModel()).Options, identity, []);
        var builder = new AnthropicChatClientBuilder(new SingleHandlerFactory(() => handler), options, db);
        var factory = new AnthropicChatClientFactory(configuration, new StaticPlatformKey(model.Id, rate), null!, options, identity,
            new StaticModelReader([model]), chat, builder);

        var result = await factory.CreateAsync(ct);
        Assert.True(result.IsSuccess);
        using var client = result.Value;
        await client.GetResponseAsync([new ChatMessage(ChatRole.User, "Test")], new ChatOptions { MaxOutputTokens = 8192 }, ct);
        using var payload = JsonDocument.Parse(handler.Body!);
        Assert.Equal(expected, payload.RootElement.GetProperty("max_tokens").GetInt32());
        Assert.Equal(authoring, configuration.AuthoringResolved);

        chat.Binding = chat.Binding! with { OffersAuthoring = true, ModelId = Guid.NewGuid() };
        var changed = await factory.CreateAsync(ct);
        Assert.True(changed.IsFailure);
        Assert.Equal(AssistantErrors.ModelNotAllowed.Code, changed.Error.Code);
        Assert.Equal(1, handler.Requests);
    }

    [Fact]
    public async Task Chat_call_does_not_expose_provider_exception_or_body()
    {
        var handler = new RecordingHandler(503);
        using var client = AnthropicChatClientBuilder.Build("isolated-adapter-secret", "claude-sonnet-5-5", AssistantEffort.Low, 2048, new HttpClient(handler));
        var error = await Assert.ThrowsAsync<HttpRequestException>(() => client.GetResponseAsync([new ChatMessage(ChatRole.User, "Test")], cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal(HttpStatusCode.ServiceUnavailable, error.StatusCode);
        Assert.Null(error.InnerException);
        Assert.DoesNotContain("isolated-sensitive-provider-payload", error.ToString());
    }
    [Fact]
    public void Own_key_cipher_is_bound_to_the_organization_and_business_identity()
    {
        var provider = new EphemeralDataProtectionProvider();
        var first = new ExecutionContextStub();
        var protector = new AssistantKeyProtector(provider, first, first);
        var cipher = protector.ProtectOrganization("isolated-purpose-secret");
        Assert.Equal("isolated-purpose-secret", protector.UnprotectOrganization(cipher));
        var second = new ExecutionContextStub();
        Assert.Throws<CryptographicException>(() => new AssistantKeyProtector(provider, second, second).UnprotectOrganization(cipher));
        first.SelectedAccess = Access.Consumer;
        Assert.Throws<InvalidOperationException>(() => protector.UnprotectOrganization(cipher));
        first.SelectedAccess = Access.Platform;
        Assert.Throws<CryptographicException>(() => protector.UnprotectPlatform(cipher));
    }
    [Fact]
    public void A_channel_can_open_both_fundings_without_an_account_and_cannot_open_another_organizations_key()
    {
        var keys = new EphemeralDataProtectionProvider();
        var owner = new ExecutionContextStub();
        var ownCipher = new AssistantKeyProtector(keys, owner, owner).ProtectOrganization("test-own");
        var platformCipher = keys.CreateProtector(AssistantKeyProtector.PlatformPurpose).Protect(Encoding.UTF8.GetBytes("test-platform"));

        var channel = new ExecutionContextStub { UserId = null, SelectedAccess = null, TenantId = owner.TenantId };
        var allowed = new AssistantKeyProtector(keys, channel, channel);
        Assert.Equal("test-own", allowed.UnprotectForChannel(ownCipher, AssistantMode.OwnKey));
        Assert.Equal("test-platform", allowed.UnprotectForChannel(platformCipher, AssistantMode.PlatformKey));
        Assert.Throws<InvalidOperationException>(() => allowed.UnprotectPlatform(platformCipher));

        var foreign = new ExecutionContextStub { UserId = null, SelectedAccess = null };
        Assert.Throws<CryptographicException>(() => new AssistantKeyProtector(keys, foreign, foreign).UnprotectForChannel(ownCipher, AssistantMode.OwnKey));
    }

    [Theory]
    [InlineData(400, AssistantErrors.ProviderModelRejectedCode)]
    [InlineData(401, AssistantErrors.ProviderCredentialRejectedCode)]
    [InlineData(403, AssistantErrors.ProviderCredentialRejectedCode)]
    [InlineData(404, AssistantErrors.ProviderModelRejectedCode)]
    [InlineData(429, AssistantErrors.ProviderLimitedCode)]
    [InlineData(503, AssistantErrors.ProviderUncertainCode)]
    public async Task The_channel_classifier_preserves_the_provider_failure_code_without_its_body(int status, string code)
    {
        using var client = AnthropicChatClientBuilder.Build("test-channel-provider", "claude-sonnet-5-5",
            AssistantEffort.Low, 2048, new HttpClient(new RecordingHandler(status)));
        var provider = new AnthropicAssistantChannelProvider(null!, null!, null!, Options.Create(new AssistantOptions()));
        var response = await provider.InvokeAsync(client, [new ChatMessage(ChatRole.User, "test")], TestContext.Current.CancellationToken);
        Assert.Equal(code, response.FailureCode);
        Assert.Null(response.Text);
    }

    [Theory]
    [InlineData(200, null)]
    [InlineData(400, AssistantErrors.ProviderModelRejectedCode)]
    [InlineData(401, AssistantErrors.SettingsKeyRejectedCode)]
    [InlineData(403, AssistantErrors.SettingsKeyRejectedCode)]
    [InlineData(404, AssistantErrors.ProviderModelRejectedCode)]
    [InlineData(429, AssistantErrors.ProviderUnavailableCode)]
    [InlineData(503, AssistantErrors.ProviderUnavailableCode)]
    public async Task Draft_validation_is_minimal_sanitized_without_retries_and_disposes_owned_transport(int status, string? errorCode)
    {
        var handler = new RecordingHandler(status);
        var result = await AnthropicChatClientBuilder.ValidateDraftAsync("isolated-adapter-secret", "isolated-editable-model", new HttpClient(handler), TestContext.Current.CancellationToken);
        Assert.Equal(1, handler.Requests);
        Assert.True(handler.Disposed);
        using var request = JsonDocument.Parse(handler.Body!);
        Assert.Equal("isolated-editable-model", request.RootElement.GetProperty("model").GetString());
        Assert.Equal(64, request.RootElement.GetProperty("max_tokens").GetInt32());
        Assert.Equal("adaptive", request.RootElement.GetProperty("thinking").GetProperty("type").GetString());
        Assert.Equal("low", request.RootElement.GetProperty("output_config").GetProperty("effort").GetString());
        Assert.DoesNotContain("isolated-adapter-secret", handler.Body);
        if (errorCode is null) Assert.True(result.IsSuccess);
        else
        {
            Assert.Equal(errorCode, result.Error.Code);
            Assert.DoesNotContain("isolated-sensitive-provider-payload", result.Error.Description);
            Assert.DoesNotContain("isolated-adapter-secret", result.Error.Description);
        }
    }

    [Fact]
    public async Task Key_validation_uses_the_chosen_model_and_its_lowest_supported_effort()
    {
        var ct = TestContext.Current.CancellationToken;
        var usd = CurrencyCode.Create("USD").Value;
        var rate = new Money(1m, usd);
        var platformDefault = new AssistantModelPriceResponse(Guid.CreateVersion7(), "Default", AssistantProvider.Anthropic,
            "claude-platform-default", rate, rate, true, 1,
            new(true, true, true, true, true, [AssistantEffort.Low, AssistantEffort.Medium], 100000, 4096, rate, rate, rate, null));
        var chosen = new AssistantModelPriceResponse(Guid.CreateVersion7(), "Chosen", AssistantProvider.Anthropic,
            "claude-org-chosen", rate, rate, true, 1,
            new(true, true, true, true, true, [AssistantEffort.Medium, AssistantEffort.High], 100000, 4096, rate, rate, rate, null));
        var inactive = chosen with { Id = Guid.CreateVersion7(), ProviderModelId = "claude-inactive", IsActive = false };

        var okHandler = new RecordingHandler(200);
        var identity = new ExecutionContextStub();
        var options = Options.Create(new AssistantOptions());
        await using var db = new ApplicationDbContext(
            new DbContextOptionsBuilder<ApplicationDbContext>().UseNpgsql("Host=127.0.0.1;Port=1;Database=unused").Options,
            identity);
        var builder = new AnthropicChatClientBuilder(new SingleHandlerFactory(() => okHandler), options, db);
        var factory = new AnthropicChatClientFactory(null!, null!, null!, options, identity,
            new StaticModelReader([platformDefault, chosen, inactive]), null!, builder);

        var ok = await factory.ValidateKeyAsync("isolated-chosen-key", chosen.Id, ct);
        Assert.True(ok.IsSuccess, ok.IsFailure ? ok.Error.Code : null);
        Assert.Equal(1, okHandler.Requests);
        using (var payload = JsonDocument.Parse(okHandler.Body!))
        {
            Assert.Equal("claude-org-chosen", payload.RootElement.GetProperty("model").GetString());
            Assert.Equal("medium", payload.RootElement.GetProperty("output_config").GetProperty("effort").GetString());
        }

        var rejectedHandler = new RecordingHandler(400);
        var rejectedFactory = new AnthropicChatClientFactory(null!, null!, null!, options, identity,
            new StaticModelReader([platformDefault, chosen]), null!,
            new AnthropicChatClientBuilder(new SingleHandlerFactory(() => rejectedHandler), options, db));
        var badRequest = await rejectedFactory.ValidateKeyAsync("isolated-chosen-key", chosen.Id, ct);
        Assert.Equal(AssistantErrors.ProviderModelRejectedCode, badRequest.Error.Code);
        Assert.Equal(1, rejectedHandler.Requests);

        var unusedHandler = new RecordingHandler(200);
        var blockedFactory = new AnthropicChatClientFactory(null!, null!, null!, options, identity,
            new StaticModelReader([platformDefault, chosen, inactive]), null!,
            new AnthropicChatClientBuilder(new SingleHandlerFactory(() => unusedHandler), options, db));
        Assert.Equal(AssistantErrors.ModelNotAllowedCode, (await blockedFactory.ValidateKeyAsync("isolated-chosen-key", inactive.Id, ct)).Error.Code);
        Assert.Equal(AssistantErrors.ModelNotAllowedCode, (await blockedFactory.ValidateKeyAsync("isolated-chosen-key", Guid.CreateVersion7(), ct)).Error.Code);
        Assert.Equal(0, unusedHandler.Requests);
    }

    private sealed class SingleHandlerFactory(Func<HttpMessageHandler> create) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(create());
    }

    private sealed class StaticConfiguration(AssistantRuntimeConfiguration value) : IAssistantConfigurationPolicy
    {
        public bool AuthoringResolved { get; private set; }
        public Task<Result<AssistantRuntimeConfiguration>> ResolveAsync(CancellationToken ct) => Task.FromResult(Result.Success(value));
        public Task<Result<AssistantRuntimeConfiguration>> ResolveAuthoringAsync(CancellationToken ct)
        {
            AuthoringResolved = true;
            return Task.FromResult(Result.Success(value));
        }
    }

    private sealed class StaticPlatformKey(Guid modelId, Money budget) : IAssistantSettingsReader
    {
        public Task<PlatformAssistantSettingsResponse> FindPlatformAsync(CancellationToken ct) =>
            Task.FromResult(new PlatformAssistantSettingsResponse(modelId, [modelId], AssistantEffort.Low, 10, budget, budget, false, 10, true, null, 0));
        public Task<AssistantKeyMaterial> FindPlatformKeyAsync(CancellationToken ct) => Task.FromResult(new AssistantKeyMaterial(null, null, false));
        public Task<bool> IsPersonalEnabledAsync(CancellationToken ct) => throw new NotSupportedException();
        public Task<AssistantOrganizationSettingsRow?> FindOrganizationAsync(CancellationToken ct) => throw new NotSupportedException();
        public Task<AssistantPolicyResponse> FindPolicyAsync(Guid tenantId, CancellationToken ct) => throw new NotSupportedException();
        public Task<AssistantKeyMaterial> FindOrganizationKeyAsync(CancellationToken ct) => throw new NotSupportedException();
    }

    private sealed class StaticModelReader(IReadOnlyList<AssistantModelPriceResponse> rows) : IAssistantModelReader
    {
        public Task<IReadOnlyList<AssistantModelPriceResponse>> ListAllAsync(CancellationToken cancellationToken) => Task.FromResult(rows);
        public Task<PagedResult<AssistantModelPriceResponse>> ListAsync(AssistantModelListRequest request, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<string?> FindProviderAsync(Guid modelId, CancellationToken cancellationToken) =>
            Task.FromResult(rows.SingleOrDefault(row => row.Id == modelId)?.Provider.ToString());
    }
    private sealed class RecordingHandler(int status) : HttpMessageHandler
    {
        public string? Body { get; private set; }
        public int Requests { get; private set; }
        public bool Disposed { get; private set; }
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests++;
            Body = await request.Content!.ReadAsStringAsync(cancellationToken);
            var payload = status == 200 ? """
                {"id":"isolated-message","type":"message","role":"assistant","model":"claude-haiku-5-5","content":[{"type":"text","text":"OK"}],"stop_reason":"end_turn","stop_sequence":null,"usage":{"input_tokens":1,"output_tokens":1}}
                """ : """
                {"type":"error","error":{"type":"authentication_error","message":"isolated-sensitive-provider-payload"}}
                """;
            return new HttpResponseMessage((HttpStatusCode)status) { Content = new StringContent(payload, Encoding.UTF8, "application/json") };
        }
        protected override void Dispose(bool disposing) { Disposed |= disposing; base.Dispose(disposing); }
    }
    private sealed class ExecutionContextStub : ITenantContext, ICurrentUser
    {
        public Guid? UserId { get; init; } = Guid.CreateVersion7();
        public Access? SelectedAccess { get; set; } = Domain.Users.Access.Business;
        public Access? Access => SelectedAccess;
        public Guid? TenantId { get; init; } = Guid.CreateVersion7();
        public TenantKind? TenantKind => Domain.Tenancy.TenantKind.Business;
        public Guid RequiredTenantId => TenantId!.Value;
    }
}
