using ArquitecturaBaseMultitenant.Api.Authentication;
using ArquitecturaBaseMultitenant.Api.ErrorHandling;
using ArquitecturaBaseMultitenant.Api.RateLimiting;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Caching;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Settings;
using ArquitecturaBaseMultitenant.Application.Modules.Integrations.Interfaces.Services;
using ArquitecturaBaseMultitenant.Domain.Integrations;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Settings;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Mvc.Infrastructure;

namespace ArquitecturaBaseMultitenant.Api.Modules.Integrations.Mcp;

/// <summary>Fija el alcance RLS y las cuotas antes de que el transporte lea el cuerpo del pedido MCP.</summary>
internal sealed class IntegrationCredentialMiddleware(RequestDelegate next)
{
    internal const string Path = "/mcp";
    private static readonly RateLimitProfile[] CredentialProfiles = [RateLimitProfile.Tenant, RateLimitProfile.IntegrationCall];
    private static readonly RateLimitProfile[] IpProfile = [RateLimitProfile.Ip];

    public async Task InvokeAsync(HttpContext context, ITenantStatusCache tenants, ITenantAccessInitializer tenant,
        IFeatureService features, IRateLimitService rateLimits, IIntegrationCredentialActivityService activity,
        ProblemDetailsFactory problems)
    {
        context.Response.Headers.CacheControl = "no-store";
        var ip = context.Connection.RemoteIpAddress?.ToString();
        var ct = context.RequestAborted;
        // Corta antes de tocar el índice de credenciales, también con el módulo apagado.
        var admittedIp = await rateLimits.AdmitAsync(new RateLimitRequest(IpProfile, ip, null, null), ct);
        if (admittedIp.IsFailure)
        {
            await RateLimitMiddleware.RejectAsync(context, admittedIp.Error, null);
            return;
        }

        var token = await context.AuthenticateAsync(IntegrationCredentialEndpoint.SchemeName);
        if (!token.Succeeded || token.Principal is null
            || context.Items[IntegrationCredentialAuthenticationHandler.CredentialKey] is not
                IntegrationCredentialAuthenticationHandler.VerifiedCredential credential
            || await tenants.GetStatusAsync(credential.Row.TenantId, ct) != TenantStatus.Active)
        {
            context.Response.Headers.WWWAuthenticate = "Bearer";
            await RejectAsync(context, problems, IntegrationCredentialErrors.Invalid);
            return;
        }

        context.User = token.Principal;
        tenant.SetFromAccess(credential.Row.TenantId, TenantKind.Business);
        if (!await features.IsEnabledAsync(IntegrationsFeature.Key, ct))
        {
            await RejectAsync(context, problems, Error.NotFound(ApiErrorCodes.NotFound, "The resource was not found."));
            return;
        }

        var admitted = await rateLimits.AdmitAsync(new RateLimitRequest(CredentialProfiles, null, null,
            credential.Row.TenantId, credential.Row.CredentialId), ct);
        if (admitted.IsFailure)
        {
            await RateLimitMiddleware.RejectAsync(context, admitted.Error, null);
            return;
        }

        await activity.RecordUseAsync(credential.Row.CredentialId, credential.Prefix, credential.Row.LastUsedAtUtc, ct);
        await next(context);
    }

    private static async Task RejectAsync(HttpContext context, ProblemDetailsFactory factory, Error error)
    {
        var problem = ProblemDetailsMapper.FromError(error, factory, context);
        context.Response.StatusCode = problem.Status!.Value;
        if (!await context.RequestServices.GetRequiredService<IProblemDetailsService>()
            .TryWriteAsync(new ProblemDetailsContext { HttpContext = context, ProblemDetails = problem }))
            await context.Response.WriteAsJsonAsync(problem, options: (System.Text.Json.JsonSerializerOptions?)null,
                contentType: "application/problem+json", cancellationToken: context.RequestAborted);
    }
}
