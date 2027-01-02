using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Security;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Integrations.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Integrations.Models;
using ArquitecturaBaseMultitenant.Domain.Integrations;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Infrastructure.Modules.Integrations.Persistence.Readers;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Integrations;

public sealed class McpIpAdmissionTests
{
    [Theory]
    [InlineData("/mcp")]
    [InlineData("/mcp/vistas")]
    public async Task Disabled_module_spends_one_ip_admission_and_the_next_request_skips_credential_lookup(string address)
    {
        var ct = TestContext.Current.CancellationToken;
        await using var database = new ApiFactory();
        await database.InitializeAsync();
        var counter = new SecretLookups();
        await using var host = database.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("Cache:Environment", $"mcpip-{Guid.NewGuid():N}"[..22]);
            builder.ConfigureTestServices(services =>
            {
                services.AddSingleton(counter);
                services.AddSingleton<IStartupFilter, FixedIp>();
                services.AddScoped<IntegrationCredentialSecretReader>();
                services.RemoveAll<IIntegrationCredentialSecretReader>();
                services.AddScoped<IIntegrationCredentialSecretReader, CountingSecretReader>();
            });
        });
        using var client = host.CreateClient(new() { AllowAutoRedirect = false });
        await TestRateLimits.SetAsync(host.Services, TestRateLimits.Unlimited with { Ip = new(1, 86_400) }, ct);
        var token = await SeedCredentialForDisabledModuleAsync(host.Services, ct);

        using var first = await PostAsync(client, address, token, ct);
        Assert.Equal(HttpStatusCode.NotFound, first.StatusCode);
        Assert.Equal(1, counter.Count);

        using var exhausted = await PostAsync(client, address, token, ct);
        Assert.Equal(HttpStatusCode.TooManyRequests, exhausted.StatusCode);
        Assert.NotNull(exhausted.Headers.RetryAfter);
        var problem = await exhausted.Content.ReadFromJsonAsync<JsonElement>(ct);
        Assert.Equal("Security.RateLimit.Exceeded", problem.GetProperty("code").GetString());
        Assert.Equal(1, counter.Count);
    }

    private static async Task<string> SeedCredentialForDisabledModuleAsync(IServiceProvider provider, CancellationToken ct)
    {
        var organization = Tenant.CreateBusiness("Integración sin módulo", requiresApproval: false);
        Assert.True(organization.Activate().IsSuccess);
        await using var scope = provider.CreateAsyncScope();
        var services = scope.ServiceProvider;
        using var tenant = services.GetRequiredService<ITenantScope>().Enter(organization.Id);
        var context = services.GetRequiredService<ApplicationDbContext>();
        var expiresAtUtc = services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime.AddDays(30);
        const string prefix = "mcpip001";
        var tokens = services.GetRequiredService<ISecureTokenGenerator>();
        var token = IntegrationCredentialToken.Compose(prefix, tokens.Generate());
        var hash = Convert.FromHexString(tokens.Hash(token));
        var credential = IntegrationCredential.Create("Datos de prueba", null, prefix, "TEST", expiresAtUtc,
            Guid.CreateVersion7(), IntegrationCredentialCreatorKind.User);
        var saved = await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
        {
            context.Tenants.Add(organization);
            context.Set<IntegrationCredential>().Add(credential);
            services.GetRequiredService<IIntegrationCredentialSecretRepository>()
                .Add(IntegrationCredentialSecret.Create(organization.Id, credential.Id, prefix, hash, expiresAtUtc));
            return Task.FromResult(Result.Success());
        }, CommitPolicy.OnSuccess, ct);
        Assert.True(saved.IsSuccess);
        return token;
    }

    private static async Task<HttpResponseMessage> PostAsync(HttpClient client, string address, string token, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, address)
        {
            Content = JsonContent.Create(new { jsonrpc = "2.0", id = 1, method = "tools/list" }),
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return await client.SendAsync(request, ct);
    }

    private sealed class SecretLookups
    {
        internal int Count { get; private set; }

        internal void Record() => Count++;
    }

    private sealed class CountingSecretReader(IntegrationCredentialSecretReader reader, SecretLookups calls)
        : IIntegrationCredentialSecretReader
    {
        public Task<IntegrationCredentialSecretRow?> FindByPrefixAsync(string prefix, CancellationToken cancellationToken)
        {
            calls.Record();
            return reader.FindByPrefixAsync(prefix, cancellationToken);
        }
    }

    private sealed class FixedIp : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            app.Use((context, run) =>
            {
                context.Connection.RemoteIpAddress = IPAddress.Parse("192.0.2.40");
                return run(context);
            });
            next(app);
        };
    }
}
