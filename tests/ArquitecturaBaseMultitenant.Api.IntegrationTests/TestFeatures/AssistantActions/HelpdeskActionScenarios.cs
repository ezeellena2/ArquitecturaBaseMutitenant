using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Capabilities;
using ArquitecturaBaseMultitenant.Domain.Users;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.TestFeatures.AssistantActions;

/// <summary>El alta técnica de una integración y la propuesta personal, en la app o por WhatsApp, tienen exposiciones excluyentes.</summary>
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
        var personal = Assert.Single(scope.ServiceProvider.GetServices<IAssistantActionSource>()
            .SelectMany(source => source.Definitions), item => item.Key == "helpdesk.create@2");
        Assert.True(personal.Exposure.Allows(CapabilityChannel.Assistant, Access.Business));
        Assert.False(personal.Exposure.Allows(CapabilityChannel.Mcp, Access.Business));
        Assert.True(personal.Exposure.Allows(CapabilityChannel.WhatsApp, Access.Business));
        Assert.Equal(action.Requirement, personal.Requirement);
    }
}
