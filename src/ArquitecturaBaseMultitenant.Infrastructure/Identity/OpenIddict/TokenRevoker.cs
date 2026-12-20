using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Configuration.Security;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Identity;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Security;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Authentication;
using ArquitecturaBaseMultitenant.Domain.Users;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Extensions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using OpenIddict.Abstractions;

namespace ArquitecturaBaseMultitenant.Infrastructure.Identity.OpenIddict;

/// <summary>Invalida de inmediato autorizaciones y tokens del acceso indicado.</summary>
internal sealed class TokenRevoker(
    IOpenIddictAuthorizationManager authorizations,
    IOpenIddictTokenManager tokens,
    IClosedBrowserSessionRepository closedSessions,
    ISecureTokenGenerator hashes,
    IOptions<SessionLifetimeOptions> lifetimes,
    TimeProvider timeProvider,
    ApplicationDbContext context) : ITokenRevoker
{
    internal const string AccessProperty = "access";
    internal const string TenantIdProperty = "tenant_id";

    public async Task RevokeAuthorizationAsync(string authorizationId, CancellationToken cancellationToken)
    {
        context.RequireTransaction();
        var authorization = await authorizations.FindByIdAsync(authorizationId, cancellationToken);
        if (authorization is null)
        {
            return;
        }

        await tokens.RevokeByAuthorizationIdAsync(authorizationId, cancellationToken);
        await authorizations.TryRevokeAsync(authorization, cancellationToken);
    }

    public async Task RevokeUserAsync(Guid userId, CancellationToken cancellationToken)
    {
        context.RequireTransaction();
        var subject = userId.ToString("D");
        await authorizations.RevokeBySubjectAsync(subject, cancellationToken);
        await tokens.RevokeBySubjectAsync(subject, cancellationToken);
    }

    /// <summary>
    /// KAN-739: además de revocar, deja la sesión del navegador cerrada hasta que vence su última cookie. Toma el mismo lock
    /// que la creación de una autorización (<c>ConnectAuthorizationService</c>), antes de buscar las de la sesión: una
    /// autorización en curso termina primero y entra en la revocación, o espera y ve el cierre. El sello de la cuenta no
    /// cambia, así que los demás dispositivos siguen conectados (ADR 0044).
    /// </summary>
    public async Task RevokeSessionAsync(Guid userId, string sessionId, CancellationToken cancellationToken)
    {
        context.RequireTransaction();
        ArgumentException.ThrowIfNullOrWhiteSpace(sessionId);
        var sessionIdHash = hashes.Hash(sessionId);
        await closedSessions.LockAsync(sessionIdHash, cancellationToken);
        if (!await closedSessions.IsClosedAsync(sessionIdHash, cancellationToken))
        {
            closedSessions.Add(ClosedBrowserSession.Close(sessionIdHash, timeProvider.GetUtcNow().UtcDateTime,
                TimeSpan.FromDays(lifetimes.Value.BrowserCookieDays)));
        }

        await RevokeMatchingAsync(authorizations.FindBySubjectAsync(userId.ToString("D"), cancellationToken),
            properties => HasValue(properties, ConnectAuthorizationStore.SessionIdProperty, sessionId),
            cancellationToken);
    }

    public Task RevokeAccessAsync(Guid userId, Access access, CancellationToken cancellationToken)
    {
        context.RequireTransaction();
        var value = access switch
        {
            Access.Consumer => "consumer",
            Access.Business => "business",
            Access.Platform => "platform",
            _ => throw new ArgumentOutOfRangeException(nameof(access)),
        };
        return RevokeMatchingAsync(authorizations.FindBySubjectAsync(userId.ToString("D"), cancellationToken),
            properties => HasValue(properties, AccessProperty, value), cancellationToken);
    }

    public async Task RevokeTenantAsync(Guid tenantId, CancellationToken cancellationToken)
    {
        context.RequireTransaction();
        // Por el índice IX_OpenIddictAuthorizations_TenantId, con su misma expresión: no recorre las autorizaciones de las
        // demás organizaciones. ConnectAuthorizationStore guarda TenantIdProperty con el formato "D".
        var ids = await context.Database.SqlQuery<Guid>($"""
            SELECT "Id" AS "Value" FROM platform."OpenIddictAuthorizations"
            WHERE ("Properties"::jsonb ->> 'tenant_id') = {tenantId.ToString("D")}
            """).ToArrayAsync(cancellationToken);
        await RevokeAsync([.. ids.Select(id => id.ToString("D"))], cancellationToken);
    }

    private async Task RevokeMatchingAsync(
        IAsyncEnumerable<object> source,
        Func<IReadOnlyDictionary<string, JsonElement>, bool> matches,
        CancellationToken cancellationToken)
    {
        var matchingIds = new List<string>();
        await foreach (var authorization in source.WithCancellation(cancellationToken))
        {
            if (!matches(await authorizations.GetPropertiesAsync(authorization, cancellationToken)))
            {
                continue;
            }

            var id = await authorizations.GetIdAsync(authorization, cancellationToken);
            if (id is not null)
            {
                matchingIds.Add(id);
            }
        }

        await RevokeAsync(matchingIds, cancellationToken);
    }

    // Se llama con la lectura ya terminada: PostgreSQL no permite dos comandos simultáneos en la misma conexión de esta UoW.
    private async Task RevokeAsync(IReadOnlyList<string> ids, CancellationToken cancellationToken)
    {
        foreach (var id in ids)
        {
            var authorization = await authorizations.FindByIdAsync(id, cancellationToken);
            if (authorization is null)
            {
                continue;
            }

            await tokens.RevokeByAuthorizationIdAsync(id, cancellationToken);
            await authorizations.TryRevokeAsync(authorization, cancellationToken);
        }
    }

    private static bool HasValue(IReadOnlyDictionary<string, JsonElement> properties, string key, string value) =>
        properties.TryGetValue(key, out var element) &&
        element.ValueKind == JsonValueKind.String &&
        string.Equals(element.GetString(), value, StringComparison.OrdinalIgnoreCase);
}
