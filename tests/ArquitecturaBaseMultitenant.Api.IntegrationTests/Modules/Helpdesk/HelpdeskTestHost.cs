using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using Microsoft.AspNetCore.Mvc.Testing;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Helpdesk;

/// <summary>Habilita Soporte en una copia de la API con la configuración ficticia de pruebas.</summary>
internal static class HelpdeskTestHost
{
    internal static WebApplicationFactory<Program> Installed(ApiFactory factory) =>
        factory.WithWebHostBuilder(builder => builder
            .UseSetting("Helpdesk:SyncWorkerEnabled", "false")
            .UseSetting("Helpdesk:Jira:BaseUrl", "https://soporte.example.test")
            .UseSetting("Helpdesk:Jira:ProjectKey", "SOP")
            .UseSetting("Helpdesk:Jira:ProblemIssueTypeId", "1")
            .UseSetting("Helpdesk:Jira:ImprovementIssueTypeId", "2")
            .UseSetting("Helpdesk:Jira:AccountEmail", "service@example.test")
            .UseSetting("Helpdesk:Jira:ApiToken", "synthetic-api-token")
            .UseSetting("Helpdesk:CustomerLabel", "cliente-prueba"));
}
