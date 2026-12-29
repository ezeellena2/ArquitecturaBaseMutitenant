using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Helpdesk;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Capabilities;
using ArquitecturaBaseMultitenant.Application.Models.Capabilities;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Capabilities;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using static ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Integrations.McpTestData;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.TestFeatures.ChannelQuestions.Helpdesk;

/// <summary>SP-13. Una revocación después de calcular el reporte impide entregar las filas y los totales por MCP.</summary>
[Collection(ApiTestGroup.Name)]
public sealed class HelpdeskReportRevocationTests(ApiFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Revoking_the_credential_after_counting_requests_withholds_the_entire_report()
    {
        using var host = HelpdeskTestHost.Installed(factory);
        using var owner = Client(host);
        var account = await AccountJourney.RegisterAsync(host, owner, Ct);
        var tenant = await HelpdeskRequestPersistenceTests.EnableAsync(host, owner, account, "Soporte y revocación");
        await EnableAsync(factory, tenant);
        using var saved = await HelpdeskRequestPersistenceTests.SubmitAsync(owner, Guid.NewGuid().ToString("N"), "Pedido reservado");
        saved.EnsureSuccessStatusCode();
        var (id, secret) = await IssueWithIdAsync(owner, Permissions.Helpdesk.ReadAll);
        var revoked = false;
        async Task RevokeAsync()
        {
            var url = $"/api/organization/integrations/{id}";
            var credential = await owner.GetFromJsonAsync<JsonElement>(url, Ct);
            var version = credential.GetProperty("version").GetUInt32();
            using var response = await AccountJourney.PostAsync(owner, $"{url}/revoke", new { version }, Ct);
            Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
            revoked = true;
        }

        using var replica = host.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            var real = services.Single(descriptor => descriptor.ServiceType == typeof(IReportExecutor));
            services.Remove(real);
            services.AddScoped(real.ImplementationType!);
            services.AddScoped<IReportExecutor>(provider => new RevokingExecutor(
                (IReportExecutor)provider.GetRequiredService(real.ImplementationType!), RevokeAsync));
        }));
        using var mcp = Client(replica);
        var call = await CallAsync(mcp, secret, "helpdesk_requests_v1", new { metrics = new[] { new { key = "count" } } });
        Assert.True(revoked);
        var result = call.GetProperty("result");
        Assert.True(result.GetProperty("isError").GetBoolean());
        var error = result.GetProperty("structuredContent");
        Assert.Equal(CapabilityErrors.NotAvailableCode, error.GetProperty("code").GetString());
        Assert.Equal(["code", "detail", "traceId"], error.EnumerateObject().Select(property => property.Name).Order(StringComparer.Ordinal));
        Assert.Equal(error.GetRawText(), Assert.Single(result.GetProperty("content").EnumerateArray()).GetProperty("text").GetString());
    }

    private sealed class RevokingExecutor(IReportExecutor real, Func<Task> revoke) : IReportExecutor
    {
        public async Task<Result<ReportResult>> RunAsync(ReportQuery query, ReportRun run, CancellationToken cancellationToken)
        {
            var report = await real.RunAsync(query, run, cancellationToken);
            if (query.Dataset != "helpdesk_requests" || report.IsFailure) return report;

            Assert.Equal(1, report.Value.TotalRows);
            Assert.Equal(1m, Assert.Single(Assert.Single(report.Value.Rows)));
            await revoke();
            return report;
        }
    }
}
