using System.Globalization;
using System.Security.Claims;
using ArquitecturaBaseMultitenant.Api.ErrorHandling;
using ArquitecturaBaseMultitenant.Api.Tenancy;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Settings;
using ArquitecturaBaseMultitenant.Domain.Authentication;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Settings;
using Microsoft.AspNetCore.Mvc.Infrastructure;

namespace ArquitecturaBaseMultitenant.Api.RateLimiting;

/// <summary>Tramo del pipeline HTTP en el que corre <see cref="RateLimitMiddleware"/> (<c>KAN-470</c>).</summary>
public enum RateLimitStage
{
    /// <summary>
    /// Antes de <see cref="TenantResolutionMiddleware"/> y <see cref="PublicSiteResolutionMiddleware"/>: cobra <c>PublicIp</c>,
    /// <c>Ip</c>, <c>Identity</c> y los perfiles <c>[RateLimit]</c> de ruta partidos por IP o identidad.
    /// </summary>
    PreTenancy = 1,

    /// <summary>
    /// Después de <see cref="TenantResolutionMiddleware"/>: cobra <c>Tenant</c> y perfiles <c>[RateLimit]</c> partidos por
    /// organización únicamente cuando la membresía activa ya quedó resuelta en <see cref="ITenantContext"/>.
    /// </summary>
    Tenant = 2,
}

/// <summary>
/// Admite cada petición de la API en sus cuotas compartidas (E9, partido en dos tramos por <c>KAN-470</c>): primero IP e
/// identidad firmada antes de consultar organización o sitio público, y luego la organización del claim únicamente para
/// miembros activos resueltos. Quedan afuera los assets, los probes y <c>/connect</c>. Un rechazo es 429 con retryAfter y Retry-After.
/// </summary>
public sealed class RateLimitMiddleware(RequestDelegate next, RateLimitStage stage)
{
    private static readonly PathString Api = new("/api");

    public async Task InvokeAsync(HttpContext context, IRateLimitService rateLimits, ITenantContext tenant)
    {
        ArgumentNullException.ThrowIfNull(context);
        var endpoint = context.GetEndpoint();
        var route = endpoint?.Metadata.GetMetadata<RateLimitAttribute>();
        var isApi = context.Request.Path.StartsWithSegments(Api);
        if (!isApi && route is null)
        {
            await next(context);
            return;
        }

        var isPublicSite = endpoint?.Metadata.GetMetadata<PublicSiteAttribute>() is not null;
        var userId = SignedUserId(context.User);
        Guid? tenantId = null;
        var profiles = new List<RateLimitProfile>(4);

        if (stage == RateLimitStage.PreTenancy)
        {
            if (isApi)
            {
                // El sitio público no inventa una identidad ni una organización por el subdominio.
                profiles.Add(isPublicSite ? RateLimitProfile.PublicIp : RateLimitProfile.Ip);
                if (userId is not null)
                {
                    profiles.Add(RateLimitProfile.Identity);
                }
            }

            // La cuota de persona de una ruta no aplica a quien todavía no la tiene: la IP ya cuenta el pedido y el acceso lo rechaza con 401.
            if (route is not null && RateLimitProfiles.PartitionOf(route.Profile) switch
            {
                RateLimitPartitionKind.Identity => userId is not null,
                RateLimitPartitionKind.Tenant => false,
                _ => true,
            })
            {
                profiles.Add(route.Profile);
            }
        }
        else
        {
            tenantId = !isPublicSite ? tenant.TenantId : null;
            if (isApi && tenantId is not null)
            {
                profiles.Add(RateLimitProfile.Tenant);
            }

            if (route is not null
                && RateLimitProfiles.PartitionOf(route.Profile) == RateLimitPartitionKind.Tenant
                && tenantId is not null)
            {
                profiles.Add(route.Profile);
            }
        }

        if (profiles.Count == 0)
        {
            await next(context);
            return;
        }

        var admitted = await rateLimits.AdmitAsync(
            new RateLimitRequest(profiles, context.Connection.RemoteIpAddress?.ToString(), userId, tenantId),
            context.RequestAborted);
        if (admitted.IsSuccess)
        {
            await next(context);
            return;
        }

        await RejectAsync(context, admitted.Error, endpoint?.Metadata.GetMetadata<IRateLimitRejection>());
    }

    /// <summary>Escribe el 429 de una cuota: el error de la ruta, si declara uno, o el de las cuotas compartidas.</summary>
    internal static async Task RejectAsync(HttpContext context, Error error, IRateLimitRejection? rejection)
    {
        var seconds = error.Metadata?.TryGetValue(LoginCodeErrors.RetryAfterKey, out var value) == true
            && value is int retryAfter ? retryAfter : 1;
        var problem = ProblemDetailsMapper.FromError(rejection?.Rejected(seconds) ?? error,
            context.RequestServices.GetRequiredService<ProblemDetailsFactory>(), context);
        problem.Extensions[LoginCodeErrors.RetryAfterKey] = seconds;
        context.Response.StatusCode = StatusCodes.Status429TooManyRequests;
        context.Response.Headers.RetryAfter = RetryAfterHeaderFormatter.Format(seconds);
        await context.RequestServices.GetRequiredService<IProblemDetailsService>()
            .WriteAsync(new ProblemDetailsContext { HttpContext = context, ProblemDetails = problem });
    }

    internal static Guid? SignedUserId(ClaimsPrincipal user) =>
        user.Identity?.IsAuthenticated == true
        && Guid.TryParse(user.FindFirstValue("sub") ?? user.FindFirstValue(ClaimTypes.NameIdentifier),
            CultureInfo.InvariantCulture, out var userId) && userId != Guid.Empty
            ? userId : null;
}
