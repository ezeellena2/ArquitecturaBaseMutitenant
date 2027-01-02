using Microsoft.AspNetCore.Hosting;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Models.OpenRouter;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Services;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Helpdesk;

/// <summary>Habilita Soporte en una copia de la API con la configuración ficticia de pruebas.</summary>
internal static class HelpdeskTestHost
{
    internal static WebApplicationFactory<Program> Installed(ApiFactory factory) =>
        factory.WithWebHostBuilder(builder => Configure(builder, syncWorker: false));

    /// <summary>Los montajes que aportan su propia oferta quitan la instalada, que si no buscaría la suya en la base.</summary>
    internal static void WithoutInstalledOffers(this IServiceCollection services)
    {
        services.RemoveAll<HelpdeskClassificationOfferReader>();
        services.RemoveAll<OpenRouterClassificationRoute>();
    }

    internal static void Configure(IWebHostBuilder builder, bool syncWorker) =>
        builder.UseSetting("Helpdesk:SyncWorkerEnabled", syncWorker ? "true" : "false")
            .UseSetting("Helpdesk:Jira:BaseUrl", "https://soporte.example.test")
            .UseSetting("Helpdesk:Jira:ProjectKey", "SOP")
            .UseSetting("Helpdesk:Jira:ProblemIssueTypeId", "1")
            .UseSetting("Helpdesk:Jira:ImprovementIssueTypeId", "2")
            .UseSetting("Helpdesk:Jira:AccountEmail", "service@example.test")
            .UseSetting("Helpdesk:Jira:ApiToken", "synthetic-api-token")
            .UseSetting("Helpdesk:CustomerLabel", "cliente-prueba");
}
