using ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Helpdesk;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.TestFeatures.AssistantActions;
using Microsoft.AspNetCore.Mvc.Testing;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Assistant;

/// <summary>El alta técnica se prueba por MCP y la personal en la API instalada con Soporte.</summary>
public sealed partial class AssistantActionContractTests
{
    static partial void AddHelpdeskMcpScenario(ApiFactory api, List<string> keys, ref WebApplicationFactory<Program>? installed)
    {
        installed = HelpdeskTestHost.Installed(api);
        HelpdeskActionScenarios.AssertOnlyMcp(installed.Services);
        keys.Add("helpdesk.create@1");
        keys.Add(HelpdeskCreate);
        // Las recorren los casos de AssistantActionContractTests.Thread.cs y, por WhatsApp, WhatsAppActionButtonTests.Helpdesk.cs.
        keys.AddRange([HelpdeskReply, HelpdeskConfirm, HelpdeskJoin, HelpdeskRemove]);
        // Lo prueba HelpdeskSettingsProposalTests, con operadores.
        keys.Add("helpdesk.settings.edit@1");
    }
}
