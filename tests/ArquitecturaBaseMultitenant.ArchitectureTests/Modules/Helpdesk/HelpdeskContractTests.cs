using System.Reflection;
using ArquitecturaBaseMultitenant.Api.Authorization;
using ArquitecturaBaseMultitenant.Api.Modules.Helpdesk.Controllers;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Routing;

namespace ArquitecturaBaseMultitenant.ArchitectureTests;

/// <summary>El acceso a la bandeja completa y la consulta personal de Soporte no son intercambiables.</summary>
public sealed class HelpdeskContractTests
{
    [Fact]
    public void Business_routes_do_not_expand_the_request_grant()
    {
        var actions = typeof(BusinessHelpdeskController).GetMethods()
            .Where(method => method.IsDefined(typeof(HttpMethodAttribute))).ToArray();
        Assert.Equal(6, actions.Length);
        foreach (var action in actions)
        {
            var route = action.GetCustomAttribute<HttpMethodAttribute>()!;
            if (route.Template!.Contains("{id:guid}", StringComparison.Ordinal))
            {
                var any = Assert.IsType<HasAnyPermissionAttribute>(action.GetCustomAttribute<HasAnyPermissionAttribute>());
                Assert.Equal(Permissions.Helpdesk.Request, any.Permission);
                Assert.Equal(Permissions.Helpdesk.ReadAll, any.Alternative);
            }
            else
            {
                var permission = route is HttpGetAttribute && route.Template == "requests"
                    ? Permissions.Helpdesk.ReadAll
                    : Permissions.Helpdesk.Request;
                Assert.Equal(permission, action.GetCustomAttribute<HasPermissionAttribute>()?.Permission);
            }
        }
    }
}
