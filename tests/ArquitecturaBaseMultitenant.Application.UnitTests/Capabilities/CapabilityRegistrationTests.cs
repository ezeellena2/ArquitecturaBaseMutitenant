using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Capabilities;
using ArquitecturaBaseMultitenant.Application.Services.Capabilities;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Capabilities;

/// <summary>
/// ADR 0074: el núcleo del catálogo no depende del Asistente, que es un canal más. El invocador y la política de los reportes se
/// registran con la aplicación, sin ningún módulo; cada canal suma solo su <c>ICapabilityCaller</c>.
/// </summary>
public sealed class CapabilityRegistrationTests
{
    [Theory]
    [InlineData(typeof(CapabilityInvoker))]
    [InlineData(typeof(ReportQueryPolicy))]
    public void The_application_registers_the_capability_core_without_any_module(Type core)
    {
        var services = new ServiceCollection();

        services.AddApplication();

        var registration = Assert.Single(services, descriptor => descriptor.ServiceType == core);
        Assert.Equal(ServiceLifetime.Scoped, registration.Lifetime);
    }

    [Fact]
    public async Task Without_a_channel_the_core_resolves_and_nobody_can_invoke_a_capability()
    {
        var services = new ServiceCollection();
        services.AddApplication();

        var registration = Assert.Single(services, descriptor => descriptor.ServiceType == typeof(ICapabilityCaller));
        var caller = (ICapabilityCaller)Activator.CreateInstance(registration.ImplementationType!)!;
        Assert.Null(caller.Access);
        Assert.False(await caller.CanInvokeAsync(null, [], null, null, TestContext.Current.CancellationToken));
    }
}
