using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.AspNetCore.Authorization;

namespace ArquitecturaBaseMultitenant.Api.Authorization;

/// <summary>Declara las rutas que ocultan el recurso si falta el permiso del acceso declarado.</summary>
[AttributeUsage(AttributeTargets.Method, Inherited = true)]
internal abstract class PermissionResourceNotFoundAttribute : Attribute
{
    public abstract Error Error { get; }
}

internal sealed class PermissionResourceNotFoundReason(IAuthorizationHandler handler, Error error)
    : AuthorizationFailureReason(handler, "The resource was not found.")
{
    public Error Error { get; } = error;
}
