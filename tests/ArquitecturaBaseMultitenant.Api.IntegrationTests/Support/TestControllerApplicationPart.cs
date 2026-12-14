using System.Reflection;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.TestFeatures;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.TestFeatures.BusinessAccess;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.TestFeatures.Isolation;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.TestFeatures.Idempotency;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Auth;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.TestFeatures.Features;
using Microsoft.AspNetCore.Mvc.ApplicationParts;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;

/// <summary>
/// Expone a MVC los controllers exclusivos de pruebas de rutas, accesos, aislamiento e idempotencia.
/// Permite ejercitar el pipeline HTTP real sin sumar esas rutas a la API de producción.
/// </summary>
internal sealed partial class TestControllerApplicationPart : ApplicationPart, IApplicationPartTypeProvider
{
    public override string Name => nameof(TestControllerApplicationPart);

    public IEnumerable<TypeInfo> Types => ControllerTypes();

    private static List<TypeInfo> ControllerTypes()
    {
        List<TypeInfo> types =
    [
        typeof(TestController).GetTypeInfo(),
        typeof(TestSlowQueryController).GetTypeInfo(),
        typeof(TestFeatures.Tracing.TraceProbeController).GetTypeInfo(),
        typeof(BusinessOnlyController).GetTypeInfo(),
        typeof(PublicSiteProbeController).GetTypeInfo(),
        typeof(WidgetsController).GetTypeInfo(),
        typeof(IdempotencyTestController).GetTypeInfo(),
        typeof(DurableIdempotencyTestController).GetTypeInfo(),
        typeof(AuthPipelineProbeController).GetTypeInfo(),
        typeof(FeatureProbeController).GetTypeInfo(),
        typeof(ExecutionActorProbeController).GetTypeInfo(),
    ];
        AddWhatsAppControllers(types);
        return types;
    }

    static partial void AddWhatsAppControllers(List<TypeInfo> types);
}
