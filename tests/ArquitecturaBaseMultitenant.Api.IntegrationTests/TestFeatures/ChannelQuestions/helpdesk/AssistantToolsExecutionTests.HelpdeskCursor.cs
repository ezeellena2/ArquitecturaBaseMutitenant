using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Helpdesk;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;
using ArquitecturaBaseMultitenant.Application.Resources;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.Users;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Assistant;

/// <summary>SP-13. Un cursor incompleto se puede corregir en el mismo turno, sin exponer filas ni personas.</summary>
public sealed partial class AssistantToolsExecutionTests
{
    [Theory]
    [InlineData(Access.Business)]
    [InlineData(Access.Platform)]
    public async Task Helpdesk_and_audit_reads_reject_a_truncated_cursor_without_aborting_the_turn(Access access)
    {
        var ct = AssistantTestData.Ct;
        using var installed = HelpdeskTestHost.Installed(factory);
        using var client = installed.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        var account = await AccountJourney.RegisterAsync(installed, client, ct);
        Guid? tenant = null;
        if (access == Access.Business)
        {
            tenant = await HelpdeskRequestPersistenceTests.EnableAsync(installed, client, account, "Cursores de soporte");
            await AssistantTestData.EnableAsync(factory, tenant.Value);
        }
        else
        {
            await PlatformOperators.GrantAsync(factory.Services, account.UserId,
                [PlatformPermissions.Assistant.Use, PlatformPermissions.Helpdesk.Read, PlatformPermissions.Audit.Read], ct);
        }

        using var host = installed.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.Replace(ServiceDescriptor.Singleton<ICurrentUser>(new Actor(account.UserId, access)));
            if (access == Access.Platform)
                services.Replace(ServiceDescriptor.Singleton<ILegalAcceptanceService>(new MutableLegal()));
        }));
        await using var scope = host.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        if (tenant is { } id) services.GetRequiredService<ITenantAccessInitializer>().SetFromAccess(id, TenantKind.Business);
        await AssistantExecutionActorTests.AcceptNoticeAsync(services);
        var turn = services.GetRequiredService<AssistantTurnToolBuilder>();
        string[] keys = access == Access.Business
            ? ["my_helpdesk_requests", "org_helpdesk_requests", "org_audit"]
            : ["platform_helpdesk_requests", "platform_helpdesk_summary", "platform_security"];
        foreach (var key in keys)
        {
            // Base64url válido, pero no alcanza para el instante y el identificador de la fila.
            var result = await turn.ExecuteAsync(key, Args(new { cursor = "AA" }), null, false, ct);
            Assert.True(result.IsSuccess, result.IsFailure ? result.Error.Code : key);
            Assert.Empty(result.Value.SubjectUserIds);
            using var data = JsonDocument.Parse(result.Value.Data);
            var rejection = data.RootElement;
            Assert.Equal("rejected", rejection.GetProperty("outcome").GetString());
            Assert.Equal(ValidationError.ErrorCode, rejection.GetProperty("code").GetString());
            var field = Assert.Single(rejection.GetProperty("errors").EnumerateObject());
            Assert.Equal("cursor", field.Name);
            Assert.Equal(ValidationTexts.CursorInvalid, Assert.Single(field.Value.EnumerateArray()).GetString());
            Assert.False(rejection.TryGetProperty("data", out _));
        }
    }
}
