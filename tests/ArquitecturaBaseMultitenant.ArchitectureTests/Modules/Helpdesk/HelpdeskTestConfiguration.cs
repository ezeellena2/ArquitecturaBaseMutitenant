using Microsoft.Extensions.Configuration;

namespace ArquitecturaBaseMultitenant.ArchitectureTests;

/// <summary>Declara una instalación de prueba sin credenciales reales ni acceso a un proveedor.</summary>
internal static class HelpdeskTestConfiguration
{
    public static IConfiguration Create() => new ConfigurationBuilder().AddInMemoryCollection(
        new Dictionary<string, string?>
        {
            ["Helpdesk:Jira:BaseUrl"] = "https://support.example.test",
            ["Helpdesk:Jira:ProjectKey"] = "SOP",
            ["Helpdesk:Jira:ProblemIssueTypeId"] = "1",
            ["Helpdesk:Jira:ImprovementIssueTypeId"] = "2",
            ["Helpdesk:Jira:AccountEmail"] = "service@example.test",
            ["Helpdesk:Jira:ApiToken"] = "synthetic-api-token",
            ["Helpdesk:Jira:WebhookSecret"] = "synthetic-webhook-secret",
            ["Helpdesk:CustomerLabel"] = "cliente-prueba",
        }).Build();
}
