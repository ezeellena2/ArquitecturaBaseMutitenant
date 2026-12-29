using ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Helpdesk;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.TestFeatures.AssistantActions;
using Microsoft.AspNetCore.Mvc.Testing;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Assistant;

/// <summary>El alta de integración tiene su recorrido en HelpdeskMcpTests. No es una propuesta de chat.</summary>
public sealed partial class AssistantActionContractTests
{
    static partial void AddHelpdeskMcpScenario(ApiFactory api, List<string> keys, ref WebApplicationFactory<Program>? installed)
    {
        installed = HelpdeskTestHost.Installed(api);
        HelpdeskActionScenarios.AssertOnlyMcp(installed.Services);
        keys.Add("helpdesk.create@1");
    }
}
