using System.Reflection;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.Users;
using ArquitecturaBaseMultitenant.Infrastructure.RequestContext;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Helpdesk;

/// <summary>
/// De quién es una falla: la organización en la que trabajaba el pedido o el proceso de fondo. Lo del acceso personal, lo que no es de
/// ninguna organización y lo que hace un operador, aunque haya entrado a una, es de Plataforma.
/// </summary>
internal sealed class HelpdeskFailureOriginReader(IHttpContextAccessor accessor)
{
    /// <summary>Solo el código propio y los tipos públicos de .NET que puede dejar escapar. La base y las colas quedan afuera.</summary>
    internal static HelpdeskFailureSources Sources(Assembly host, HelpdeskFailureOriginReader reader)
    {
        Assembly[] own = [host, typeof(HelpdeskAvailability).Assembly, typeof(HelpdeskFailureOriginReader).Assembly, typeof(Result).Assembly];
        Assembly[] platform = [typeof(object).Assembly, typeof(HttpRequestException).Assembly, typeof(JsonException).Assembly];
        return new([.. own.SelectMany(assembly => assembly.GetTypes())], reader.Read,
            [.. own.SelectMany(assembly => assembly.GetTypes()).Concat(platform.SelectMany(assembly => assembly.GetExportedTypes()))
                .Where(type => typeof(Exception).IsAssignableFrom(type))]);
    }

    internal HelpdeskFailureOrigin Read()
    {
        if (accessor.HttpContext is not { } http) return new(Business(AmbientTenant.Current), null);
        // Al manejar el error, ASP.NET ya retiró el endpoint del pedido y lo deja en la excepción.
        var endpoint = http.Features.Get<IExceptionHandlerFeature>()?.Endpoint ?? http.GetEndpoint();
        var route = (endpoint as RouteEndpoint)?.RoutePattern.RawText;
        if (http.RequestServices.GetRequiredService<ICurrentUser>().Access == Access.Platform) return new(null, route);
        // Quien maneja el error está afuera del tramo que fijó la organización. El ámbito del pedido la conserva.
        var tenant = http.RequestServices.GetRequiredService<ITenantContext>();
        return new(Business(AmbientTenant.Current ?? (tenant.TenantId is { } id ? new(id, tenant.TenantKind) : null)), route);
    }

    private static Guid? Business(AmbientTenant.Binding? tenant) => tenant is { Kind: null or TenantKind.Business } ? tenant.Id : null;
}
