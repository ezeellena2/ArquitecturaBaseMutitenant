using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Infrastructure;

namespace ArquitecturaBaseMultitenant.Api.ErrorHandling;

/// <summary>
/// Lo que responde un filtro que corta el pedido con un <see cref="Error"/> antes del controller, como las barreras que toman un
/// lugar antes de leer un archivo subido: el ProblemDetails de <see cref="ProblemDetailsMapper"/> como <c>application/problem+json</c>
/// y, en un 429 con <c>retryAfter</c> en la metadata del error, el header <c>Retry-After</c>.
/// </summary>
internal static class FilterProblemResult
{
    public static ObjectResult From(HttpContext http, Error error)
    {
        ArgumentNullException.ThrowIfNull(http);
        ArgumentNullException.ThrowIfNull(error);

        var problem = ProblemDetailsMapper.FromError(error, http.RequestServices.GetRequiredService<ProblemDetailsFactory>(), http);
        if (problem.Status == StatusCodes.Status429TooManyRequests
            && error.Metadata?.TryGetValue("retryAfter", out var delay) == true && delay is int seconds)
            http.Response.Headers.RetryAfter = RetryAfterHeaderFormatter.Format(seconds);
        var result = new ObjectResult(problem) { StatusCode = problem.Status };
        result.ContentTypes.Add("application/problem+json");
        return result;
    }
}
