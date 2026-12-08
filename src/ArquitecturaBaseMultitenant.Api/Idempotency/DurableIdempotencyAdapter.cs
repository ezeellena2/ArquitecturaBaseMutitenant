using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Idempotency;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Idempotency;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Api.Idempotency;

/// <summary>
/// Adaptador HTTP del motor común de idempotencia <c>DurableReference</c> del núcleo (ADR 0077 §3, KAN-457).
/// </summary>
public sealed class DurableIdempotencyAdapter(IDurableIdempotencyService service) : IIdempotentRequestVerifier
{
    public Task<Result<IdempotentReference?>> ValidateAsync(
        IdempotentRequest request,
        CancellationToken cancellationToken) =>
        service.ValidateAsync(request, cancellationToken);
}
