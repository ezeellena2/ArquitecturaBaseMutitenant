using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Users;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Extensions;
using Microsoft.EntityFrameworkCore;
using OpenIddict.Abstractions;
using static OpenIddict.Abstractions.OpenIddictConstants;

namespace ArquitecturaBaseMultitenant.Infrastructure.Identity.OpenIddict;

/// <summary>Crea la autorización OIDC que vincula una sesión con la cuenta, el acceso y la organización elegida. Guarda ese alcance en propiedades de la autorización dentro de la transacción del ingreso.</summary>
internal sealed class ConnectAuthorizationStore(
    IOpenIddictApplicationManager applications,
    IOpenIddictAuthorizationManager authorizations,
    ApplicationDbContext context) : IConnectAuthorizationStore
{
    internal const string SessionIdProperty = "session_id";

    public async Task<ConnectAuthorizationValidation> LockActiveSessionAsync(Guid userId, Guid? tenantId,
        string securityStamp, CancellationToken cancellationToken)
    {
        context.RequireTransaction();
        var userRows = await context.Database.SqlQuery<int>($"""
            SELECT 1 AS "Value"
            FROM identity."AspNetUsers" u
            WHERE u."Id" = {userId} AND u."SecurityStamp" = {securityStamp} AND u."Status" = 'Active'
            FOR SHARE OF u
            """).ToArrayAsync(cancellationToken);
        if (userRows.Length == 0) return ConnectAuthorizationValidation.InvalidSession;
        if (tenantId is not { } organizationId) return ConnectAuthorizationValidation.Valid;
        var tenantRows = await context.Database.SqlQuery<int>($"""
            SELECT 1 AS "Value"
            FROM platform."Tenants" t
            WHERE t."Id" = {organizationId} AND t."Status" = 'Active'
            FOR SHARE OF t
            """).ToArrayAsync(cancellationToken);
        return tenantRows.Length == 0
            ? ConnectAuthorizationValidation.InactiveTenant
            : ConnectAuthorizationValidation.Valid;
    }

    public async Task<string> CreateAsync(Guid userId, Access access, Guid? tenantId,
        string sessionId, string clientId, IReadOnlyCollection<string> scopes,
        CancellationToken cancellationToken)
    {
        context.RequireTransaction();
        var application = await applications.FindByClientIdAsync(clientId, cancellationToken)
            ?? throw new InvalidOperationException("The OpenID Connect client does not exist.");
        var applicationId = await applications.GetIdAsync(application, cancellationToken)
            ?? throw new InvalidOperationException("The OpenID Connect client has no identifier.");
        var descriptor = new OpenIddictAuthorizationDescriptor
        {
            ApplicationId = applicationId,
            Subject = userId.ToString("D"),
            Status = Statuses.Valid,
            Type = AuthorizationTypes.AdHoc,
        };
        descriptor.Scopes.UnionWith(scopes);
        descriptor.Properties[SessionIdProperty] = JsonSerializer.SerializeToElement(sessionId);
        descriptor.Properties[TokenRevoker.AccessProperty] = JsonSerializer.SerializeToElement(
            access.ToString().ToLowerInvariant());
        if (tenantId is { } organizationId)
        {
            descriptor.Properties[TokenRevoker.TenantIdProperty] = JsonSerializer.SerializeToElement(
                organizationId.ToString("D"));
        }

        var authorization = await authorizations.CreateAsync(descriptor, cancellationToken);
        return await authorizations.GetIdAsync(authorization, cancellationToken)
            ?? throw new InvalidOperationException("The OpenID Connect authorization has no identifier.");
    }
}
