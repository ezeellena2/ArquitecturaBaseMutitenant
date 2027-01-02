using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Helpdesk;

/// <summary>
/// Una función terminada que solo registran las pruebas no llega a nadie. Con Soporte instalado, cada puerto tiene su
/// implementación y ninguna dependencia opcional queda vacía sin que esté declarada acá.
/// </summary>
[Collection(ApiTestGroup.Name)]
public sealed class HelpdeskInstalledPortsTests(ApiFactory factory)
{
    // Salida de fallas a Jira: se registra solo con Helpdesk:IncidentWritesEnabled, que nace apagado.
    private static readonly HashSet<string> SwitchedOff =
    [
        "IHelpdeskIncidentAutomation", "IHelpdeskIncidentSyncStep",
        "IHelpdeskPlatformIncidentClient", "IHelpdeskOrganizationIncidentClient",
    ];

    [Fact]
    public void Every_support_and_openrouter_port_is_registered_in_the_installed_app()
    {
        using var app = HelpdeskTestHost.Installed(factory);
        var registered = app.Services.GetRequiredService<IServiceProviderIsService>();
        var types = typeof(HelpdeskOptions).Assembly.GetTypes();
        var ports = types.Where(type => type.IsInterface && (InModule(type, ".Interfaces")
                || type.Name.StartsWith("IOpenRouter", StringComparison.Ordinal)
                || type.Name.StartsWith("IPlatformClassification", StringComparison.Ordinal)))
            // El resto de los módulos todavía no consume la conexión común.
            .Where(type => type != typeof(ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Platform.IOpenRouterUsageSource))
            .ToArray();
        Assert.Contains(typeof(IOpenRouterConnectionService), ports);
        Assert.True(ports.Length > 40);

        var missing = ports.Where(port => !registered.IsService(port) && !SwitchedOff.Contains(port.Name)).Select(port => port.Name);
        Assert.Empty(missing.Order(StringComparer.Ordinal));
    }

    [Fact]
    public void No_support_service_runs_with_an_optional_dependency_missing()
    {
        using var app = HelpdeskTestHost.Installed(factory);
        var registered = app.Services.GetRequiredService<IServiceProviderIsService>();
        var missing = typeof(HelpdeskOptions).Assembly.GetTypes()
            .Where(type => type is { IsClass: true, IsAbstract: false } && InModule(type, ".Services") && registered.IsService(type)
                || type.Name.StartsWith("OpenRouterUsageService", StringComparison.Ordinal) && type.IsClass)
            .SelectMany(type => type.GetConstructors().SelectMany(constructor => constructor.GetParameters())
                .Where(parameter => parameter.HasDefaultValue && !registered.IsService(parameter.ParameterType)
                    && !SwitchedOff.Contains(parameter.ParameterType.Name))
                .Select(parameter => $"{type.Name}.{parameter.Name}"));
        Assert.Empty(missing.Order(StringComparer.Ordinal));
    }

    private static bool InModule(Type type, string area) =>
        type.Namespace?.StartsWith("ArquitecturaBaseMultitenant.Application.Modules.Helpdesk" + area, StringComparison.Ordinal) == true;
}
