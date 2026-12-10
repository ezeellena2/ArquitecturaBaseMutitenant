using ArquitecturaBaseMultitenant.Api.ErrorHandling;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authorization.Policy;
using Microsoft.AspNetCore.Mvc.Infrastructure;

namespace ArquitecturaBaseMultitenant.Api.Authorization;

/// <summary>
/// Devuelve 404 cuando una empresa no pertenece a la organización activa o la ruta oculta un recurso sin permiso.
/// </summary>
internal sealed class ResourceNotFoundResultHandler : IAuthorizationMiddlewareResultHandler
{
    private readonly AuthorizationMiddlewareResultHandler _framework = new();

    public async Task HandleAsync(RequestDelegate next, HttpContext context, AuthorizationPolicy policy,
        PolicyAuthorizationResult authorizeResult)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(authorizeResult);
        if (GetNotFoundError(authorizeResult) is not { } error)
        {
            await _framework.HandleAsync(next, context, policy, authorizeResult);
            return;
        }

        var problem = ProblemDetailsMapper.FromError(error,
            context.RequestServices.GetRequiredService<ProblemDetailsFactory>(), context);
        context.Response.StatusCode = StatusCodes.Status404NotFound;
        await context.RequestServices.GetRequiredService<IProblemDetailsService>().WriteAsync(new ProblemDetailsContext
        {
            HttpContext = context,
            ProblemDetails = problem,
        });
    }

    private static Error? GetNotFoundError(PolicyAuthorizationResult result)
    {
        if (!result.Forbidden || result.AuthorizationFailure is not { } failure) return null;
        return failure.FailureReasons.Select(reason => reason switch
        {
            CompanyNotFoundReason => CompanyErrors.NotFound,
            PermissionResourceNotFoundReason resource => resource.Error,
            _ => null,
        }).FirstOrDefault(error => error is not null);
    }
}
