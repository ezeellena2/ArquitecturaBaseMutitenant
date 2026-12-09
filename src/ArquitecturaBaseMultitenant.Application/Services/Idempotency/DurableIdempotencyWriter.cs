using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Idempotency;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Idempotency;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Application.Services.Idempotency;

/// <summary>
/// Escribe el vínculo <see cref="DurableIdempotencyBinding"/> (o <see cref="PlatformDurableIdempotencyBinding"/>) dentro de la
/// <c>IUnitOfWork</c> abierta por el servicio dueño y marca la referencia para el filtro HTTP recién después del commit (ADR 0077 §3).
/// </summary>
internal sealed class DurableIdempotencyWriter(
    IIdempotentRequestContext requestContext,
    ICurrentUser currentUser,
    ITenantContext tenantContext,
    IDurableIdempotencyRepository repository,
    IEnumerable<IDurableIdempotencyContributor> contributors,
    IAfterCommit afterCommit,
    TimeProvider clock) : IDurableIdempotencyWriter
{
    private readonly HashSet<string> declaredKinds = contributors.Select(contributor => contributor.Kind).ToHashSet(StringComparer.Ordinal);

    public void BindIntegration(string kind, Guid targetId)
    {
        if (currentUser.IntegrationCredentialId is not null) Bind(kind, targetId);
    }

    public void Bind(string kind, Guid targetId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(kind);
        if (targetId == Guid.Empty)
        {
            throw new ArgumentException("A target resource ID is required.", nameof(targetId));
        }

        if (!declaredKinds.Contains(kind))
        {
            throw new InvalidOperationException($"Durable idempotency contributor '{kind}' is not registered.");
        }

        if (requestContext.Request is not { } request)
        {
            throw new InvalidOperationException(
                "Durable idempotency binding requires an active durable request.");
        }

        // La columna física OwnerUserId identifica al actor autenticado en este alcance.
        var ownerId = currentUser.IntegrationCredentialId ?? currentUser.UserId;
        if (ownerId is null || ownerId == Guid.Empty)
        {
            throw new InvalidOperationException("Durable idempotency binding requires an authenticated owner.");
        }

        var nowUtc = clock.GetUtcNow().UtcDateTime;
        // El operador entra temporalmente a la organización; la reserva y el replay siguen siendo de Plataforma.
        if (tenantContext.TenantId is not null && currentUser.Access != Access.Platform)
        {
            repository.Add(DurableIdempotencyBinding.Create(
                ownerId.Value,
                request.Key,
                kind,
                request.Route,
                request.BodyHash,
                targetId,
                nowUtc));
        }
        else
        {
            repository.AddPlatform(PlatformDurableIdempotencyBinding.Create(
                ownerId.Value,
                request.Key,
                kind,
                request.Route,
                request.BodyHash,
                targetId,
                nowUtc));
        }

        afterCommit.Add(() => requestContext.CommitBinding(kind, targetId));
    }
}
