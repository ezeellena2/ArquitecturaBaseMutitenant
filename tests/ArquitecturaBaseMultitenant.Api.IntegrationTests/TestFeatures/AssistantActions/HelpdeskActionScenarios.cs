using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Capabilities;
using ArquitecturaBaseMultitenant.Domain.Users;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.TestFeatures.AssistantActions;

/// <summary>El alta de S1 solo está instalada con Soporte configurado y aún no admite propuestas personales.</summary>
internal static class HelpdeskActionScenarios
{
    internal const string Tool = "helpdesk_create_v1";

    internal static object Create(Guid key) => new
    {
        type = "Problem",
        title = "Problema al exportar",
        description = "La planilla está en blanco",
        idempotencyKey = key,
    };

    internal static void AssertOnlyMcp(IServiceProvider services)
    {
        using var scope = services.CreateScope();
        var action = Assert.Single(scope.ServiceProvider.GetServices<IAssistantActionSource>()
            .SelectMany(source => source.Definitions), item => item.Key == "helpdesk.create@1");
        Assert.True(action.Exposure.Allows(CapabilityChannel.Mcp, Access.Business));
        Assert.False(action.Exposure.Allows(CapabilityChannel.Assistant, Access.Business));
        Assert.False(action.Exposure.Allows(CapabilityChannel.WhatsApp, Access.Business));
    }
}
