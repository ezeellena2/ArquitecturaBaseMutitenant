using ArquitecturaBaseMultitenant.Api.Modules.Helpdesk;
using ArquitecturaBaseMultitenant.Api.Modules.Helpdesk.Controllers;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk;

namespace ArquitecturaBaseMultitenant.ArchitectureTests;

/// <summary>Incluye las rutas de Soporte solo cuando la instalación de prueba lo configura.</summary>
public sealed partial class ModuleControllersTests
{
    static partial void AddHelpdeskControllers(Microsoft.Extensions.DependencyInjection.IServiceCollection registrations) =>
        registrations.AddHelpdeskModule(HelpdeskTestConfiguration.Create()).AddHelpdeskApiModule();
}

public sealed partial class AccessDeclarationTests
{
    static partial void AddHelpdeskAnonymousController(HashSet<Type> controllers) =>
        controllers.Add(typeof(HelpdeskWebhookController));
}
