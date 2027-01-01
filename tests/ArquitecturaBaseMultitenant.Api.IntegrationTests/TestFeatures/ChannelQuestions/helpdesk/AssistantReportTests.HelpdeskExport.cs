using System.Net;
using System.Text;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Helpdesk;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.TestFeatures.AssistantTurns;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Caching;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Domain.Auditing;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Features;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Infrastructure.Caching;
using ClosedXML.Excel;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using static ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Helpdesk.HelpdeskIncidentPersistenceTests;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Assistant;

/// <summary>H4. Descargas HTTP del mismo reporte guardado antes y después de retirar únicamente la lectura total.</summary>
public sealed partial class AssistantReportTests
{
    [Fact]
    public async Task Incident_exports_hide_diagnostics_and_require_current_read_all()
    {
        var readAll = true;
        await using var session = await AssistantTurnTestSession.CreateAsync("business", configure: builder =>
        {
            HelpdeskTestHost.Configure(builder, syncWorker: false);
            builder.ConfigureTestServices(services =>
            {
                services.AddScoped<RolePermissionCache>();
                services.AddScoped<IRolePermissionCache>(sp =>
                    new IncidentPermissions(sp.GetRequiredService<RolePermissionCache>(), () => readAll));
            });
        });
        var tenant = session.TenantId!.Value;
        using var scope = session.Host.Services.CreateScope();
        var services = scope.ServiceProvider;
        var now = services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
        var grant = await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
        {
            services.GetRequiredService<ITenantFeatureRepository>().Add(
                TenantFeature.Create(tenant, HelpdeskFeature.Key, true, TenantFeatureSource.Manual, null).Value);
            services.GetRequiredService<ISecurityEventRepository>().Add(SecurityEvent.ForTenantFeatures(
                AuditActorKind.System, Guid.Empty, tenant, "Habilitar Soporte para el reporte", now));
            return Task.FromResult(Result.Success());
        }, CommitPolicy.OnSuccess, Ct);
        Assert.True(grant.IsSuccess);
        var fingerprint = Guid.NewGuid().ToString("N");
        foreach (var owner in new Guid?[] { tenant, null })
            Assert.Equal(HelpdeskFailureAction.Create, await CaptureAsync(session.Host, owner, fingerprint, now));

        var conversation = await session.ConversationAsync();
        var id = await SeedAsync(session, conversation.Id, "helpdesk_requests", [], groupBy: "origin");
        using (var csv = await ExportAsync(session, id, "csv"))
        {
            Assert.Equal(HttpStatusCode.OK, csv.StatusCode);
            Assert.Equal("Origen;Cantidad\r\nSistema;1\r\n",
                Encoding.UTF8.GetString(await csv.Content.ReadAsByteArrayAsync(Ct)).TrimStart('\uFEFF'));
        }
        using (var excel = await ExportAsync(session, id, "xlsx"))
        {
            Assert.Equal(HttpStatusCode.OK, excel.StatusCode);
            using var book = new XLWorkbook(new MemoryStream(await excel.Content.ReadAsByteArrayAsync(Ct)));
            var sheet = Assert.Single(book.Worksheets);
            Assert.Equal(["Origen", "Cantidad", "Sistema", "1"], sheet.CellsUsed().Select(cell => cell.GetString()));
        }

        readAll = false;
        foreach (var format in new[] { "csv", "xlsx" })
        {
            using var denied = await ExportAsync(session, id, format);
            Assert.Equal(HttpStatusCode.Conflict, denied.StatusCode);
            Assert.Null(denied.Content.Headers.ContentDisposition);
            var body = await denied.Content.ReadAsStringAsync(Ct);
            using var problem = JsonDocument.Parse(body);
            Assert.Equal(AssistantErrors.ReportUnavailableCode, problem.RootElement.GetProperty("code").GetString());
            Assert.Contains("permission", body, StringComparison.Ordinal);
            Assert.DoesNotContain(Hidden, body, StringComparison.Ordinal);
            Assert.DoesNotContain("Sistema", body, StringComparison.Ordinal);
        }
    }

    private sealed class IncidentPermissions(IRolePermissionCache real, Func<bool> readAll) : IRolePermissionCache
    {
        public async Task<IReadOnlyList<string>> GetOrganizationPermissionsAsync(Guid tenantId, Guid userId, CancellationToken ct)
        {
            var current = await real.GetOrganizationPermissionsAsync(tenantId, userId, ct);
            // El permiso de borrar incluye leer todo. El perfil de consulta nunca puede borrar.
            return [.. current.Where(key => key != Permissions.Helpdesk.Delete
                && (readAll() || key != Permissions.Helpdesk.ReadAll))];
        }

        public Task<IReadOnlyDictionary<Guid, IReadOnlyList<string>>> GetCompanyPermissionsAsync(Guid tenantId, Guid userId,
            CancellationToken ct) => real.GetCompanyPermissionsAsync(tenantId, userId, ct);
    }
}
