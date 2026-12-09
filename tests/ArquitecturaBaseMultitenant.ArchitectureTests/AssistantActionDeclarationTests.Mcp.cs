using System.Reflection;
using ArquitecturaBaseMultitenant.Api.Tenancy;
using ArquitecturaBaseMultitenant.Application.Models.AssistantActions;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.ArchitectureTests;

public sealed partial class AssistantActionDeclarationTests
{
    internal static string[] BusinessWrites() => ApiRoutes.Value
        .Where(route => route.Verb is "POST" or "PUT" or "PATCH" or "DELETE"
            && (route.Method.GetCustomAttribute<AccessAttribute>(inherit: true)
                ?? route.Controller.GetCustomAttribute<AccessAttribute>(inherit: true))?.Allowed.Contains(Access.Business) == true)
        .Select(route => $"{route.Verb} {route.Template}")
        .Distinct(StringComparer.OrdinalIgnoreCase).ToArray();

    internal static AssistantActionDefinition[] DeclaredBusinessMcpActions() => DeclaredActions();

    internal static string[] BusinessActionRoutes() => DeclaredBusinessMcpActions()
        .Select(action => action.SaveRoute)
        .Where(route => Find(route, ApiRoutes.Value) is not null)
        .ToArray();
}
