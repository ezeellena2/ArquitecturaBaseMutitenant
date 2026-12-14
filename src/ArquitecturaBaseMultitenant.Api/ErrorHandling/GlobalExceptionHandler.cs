using ArquitecturaBaseMultitenant.Api.RequestContext;
using ArquitecturaBaseMultitenant.Application.Resources;
using ArquitecturaBaseMultitenant.Application.Common.Exceptions;
using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Domain.Authentication;
using ArquitecturaBaseMultitenant.Domain.Results;
using System.Data.Common;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;

namespace ArquitecturaBaseMultitenant.Api.ErrorHandling;

/// <summary>
/// Convierte errores HTTP, conflictos de versión, consultas cortadas por el tiempo máximo del pedido (KAN-725) y la base que no
/// responde (503, KAN-729); reserva 500 sin detalles para fallos inesperados.
/// </summary>
internal sealed partial class GlobalExceptionHandler(
    IProblemDetailsService problemDetailsService,
    ILogger<GlobalExceptionHandler> logger)
    : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
    {
        ProblemDetails problem;

        if (exception is InvalidCursorException)
        {
            problem = ProblemDetailsMapper.Create(
                ErrorType.Validation, ValidationError.ErrorCode, ErrorTexts.Get(ValidationError.ErrorCode));
            problem.Extensions[ProblemDetailsMapper.ErrorsExtension] =
                new Dictionary<string, string[]> { ["after"] = [ValidationTexts.CursorInvalid] };
        }
        else if (exception is BadHttpRequestException badRequest)
        {
            problem = ProblemDetailsMapper.Create(
                ErrorType.Validation, ApiErrorCodes.InvalidRequest, ErrorTexts.Get(ApiErrorCodes.InvalidRequest), badRequest.StatusCode);
        }
        else if (exception is PlatformReauthenticationRequiredException)
        {
            // E9: la prueba reciente venció entre la guarda y la escritura; el filtro de idempotencia ya liberó la clave.
            problem = ProblemDetailsMapper.Create(ErrorType.Forbidden, PlatformReauthenticationErrors.RequiredCode,
                ErrorTexts.Get(PlatformReauthenticationErrors.RequiredCode));
        }
        else if (IsStatementTimeout(httpContext, exception))
        {
            // La sentencia ya la registra EF con su texto y sin parámetros; acá va la ruta, para encontrar qué pantalla la pidió.
            LogStatementTimeout(logger, RouteOf(httpContext));
            problem = ProblemDetailsMapper.Create(
                ErrorType.ServiceUnavailable, ApiErrorCodes.QueryTimeout, ErrorTexts.Get(ApiErrorCodes.QueryTimeout));
        }
        else if (exception is ConcurrencyConflictException)
        {
            problem = ProblemDetailsMapper.Create(
                ErrorType.Conflict,
                ApiErrorCodes.ConcurrencyConflict,
                ErrorTexts.Get(ApiErrorCodes.ConcurrencyConflict));
        }
        else
        {
            // La excepción ya salió del scope del pedido: el log lleva quién pedía y en qué organización (N10).
            using (RequestLogScopeMiddleware.Begin(logger, httpContext))
            {
                ExceptionLog.Write(logger, nameof(GlobalExceptionHandler), exception);
            }
            // Una conexión cortada o una falla pasajera de la base: no es un bug y reintentar en un rato sirve (KAN-729).
            problem = IsTransientDatabaseFailure(exception)
                ? ProblemDetailsMapper.Create(ErrorType.ServiceUnavailable, ApiErrorCodes.ServiceUnavailable,
                    ErrorTexts.Get(ApiErrorCodes.ServiceUnavailable))
                : ProblemDetailsMapper.Create(ErrorType.Failure, ApiErrorCodes.Unexpected, ErrorTexts.Get(ApiErrorCodes.Unexpected));
        }

        httpContext.Response.StatusCode = problem.Status ?? StatusCodes.Status500InternalServerError;

        if (!await problemDetailsService.TryWriteAsync(new ProblemDetailsContext
        {
            HttpContext = httpContext,
            ProblemDetails = problem,
        }))
        {
            ProblemDetailsMapper.AddTraceId(problem, httpContext);
            await httpContext.Response.WriteAsJsonAsync(problem, options: (System.Text.Json.JsonSerializerOptions?)null,
                contentType: "application/problem+json", cancellationToken: cancellationToken);
        }
        // .NET 10 suppresses framework exception diagnostics only when a handler returns true.
        return true;
    }

    // 57014 (query_canceled) es también la cancelación por token: si el pedido se abortó, no fue el tope.
    private static bool IsStatementTimeout(HttpContext httpContext, Exception exception)
    {
        if (exception is OperationCanceledException || httpContext.RequestAborted.IsCancellationRequested) return false;
        for (var current = exception; current is not null; current = current.InnerException)
        {
            if (current is DbException { SqlState: QueryCanceledSqlState }) return true;
        }

        return false;
    }

    /// <summary>El proveedor de la base marca como pasajeras las fallas de red y de conexión, que EF envuelve.</summary>
    private static bool IsTransientDatabaseFailure(Exception exception)
    {
        for (var current = exception; current is not null; current = current.InnerException)
        {
            if (current is DbException { IsTransient: true }) return true;
        }

        return false;
    }

    private static string RouteOf(HttpContext httpContext) =>
        (httpContext.GetEndpoint() as RouteEndpoint)?.RoutePattern.RawText ?? "(sin ruta)";

    private const string QueryCanceledSqlState = "57014";

    [LoggerMessage(Level = LogLevel.Warning, Message = "A statement exceeded the request timeout on route {Route}")]
    private static partial void LogStatementTimeout(ILogger logger, string route);
}
