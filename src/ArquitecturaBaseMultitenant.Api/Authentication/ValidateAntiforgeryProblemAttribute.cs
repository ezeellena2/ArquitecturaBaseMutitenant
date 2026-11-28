using ArquitecturaBaseMultitenant.Api.ErrorHandling;
using ArquitecturaBaseMultitenant.Application.Resources;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.Infrastructure;

namespace ArquitecturaBaseMultitenant.Api.Authentication;

/// <summary>
/// Valida el token antiforgery en rutas con sesión por cookie o formularios del navegador y responde el
/// ProblemDetails de validación estándar (<c>requestVerificationToken</c>) en lugar del 400 plano de ASP.NET Core.
/// </summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, AllowMultiple = false, Inherited = true)]
public sealed class ValidateAntiforgeryProblemAttribute : Attribute, IFilterFactory
{
    public bool NoStore { get; set; }

    public bool IsReusable => false;

    public IFilterMetadata CreateInstance(IServiceProvider serviceProvider)
    {
        ArgumentNullException.ThrowIfNull(serviceProvider);
        return new ValidateAntiforgeryProblemFilter(
            serviceProvider.GetRequiredService<IAntiforgery>(),
            serviceProvider.GetRequiredService<ProblemDetailsFactory>(),
            NoStore);
    }

    private sealed class ValidateAntiforgeryProblemFilter(
        IAntiforgery antiforgery,
        ProblemDetailsFactory problemDetailsFactory,
        bool noStore) : IAsyncActionFilter
    {
        public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
        {
            ArgumentNullException.ThrowIfNull(context);
            ArgumentNullException.ThrowIfNull(next);

            var httpContext = context.HttpContext;
            if (noStore) httpContext.Response.Headers.CacheControl = "no-store";

            if (!await antiforgery.IsRequestValidAsync(httpContext))
            {
                var error = new ValidationError(new Dictionary<string, string[]>
                {
                    ["requestVerificationToken"] = [ValidationTexts.Required],
                });
                var problem = ProblemDetailsMapper.FromError(error, problemDetailsFactory, httpContext);
                context.Result = new ObjectResult(problem) { StatusCode = problem.Status };
                return;
            }

            await next();
        }
    }
}
