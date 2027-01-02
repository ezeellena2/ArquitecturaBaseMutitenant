using System.Reflection;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Users;
using ArquitecturaBaseMultitenant.Infrastructure.BackgroundJobs;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Helpdesk;

/// <summary>
/// De quién es una falla: la organización del trabajo de fondo o del pedido HTTP, y si no es de ninguna, Plataforma. Lo que hace un
/// operador es siempre de Plataforma, aunque haya entrado a una organización. Fuera de un pedido o un trabajo no hay origen.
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

    internal HelpdeskFailureOrigin? Read()
    {
        if (TenantJobRunner.Current is { } work) return new(work.TenantId, null);
        if (accessor.HttpContext is not { } http) return null;
        // Al manejar el error, ASP.NET ya retiró el endpoint del pedido y lo deja en la excepción.
        var endpoint = http.Features.Get<IExceptionHandlerFeature>()?.Endpoint ?? http.GetEndpoint();
        var route = (endpoint as RouteEndpoint)?.RoutePattern.RawText;
        var services = http.RequestServices;
        var organization = services.GetRequiredService<ICurrentUser>().Access == Access.Platform
            ? null : services.GetRequiredService<ITenantContext>().TenantId;
        return new(organization, route);
    }
}
