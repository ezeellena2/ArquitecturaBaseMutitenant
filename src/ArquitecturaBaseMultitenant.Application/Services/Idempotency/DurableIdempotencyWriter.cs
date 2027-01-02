using ArquitecturaBaseMultitenant.Application.Common.Exceptions;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Idempotency;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Capabilities;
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

    public void BindReceipt(string kind, Guid targetId)
    {
        if (requestContext.ActionCaller is not { } caller) return;
        var credential = currentUser.IntegrationCredentialId;
        var channel = credential is null ? CapabilityChannel.WhatsApp : CapabilityChannel.Mcp;
        if (caller.Access != Access.Business || currentUser.Access != Access.Business || caller.Channel != channel
            || requestContext.ActionOwner is not { } expected || tenantContext.TenantId != expected.TenantId
            || (credential ?? currentUser.UserId) != expected.OwnerId)
            throw Invariant.Broken("An action receipt requires its authenticated business owner.");
        Bind(kind, targetId);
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
