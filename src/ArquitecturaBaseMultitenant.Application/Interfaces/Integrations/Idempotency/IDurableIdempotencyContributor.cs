using ArquitecturaBaseMultitenant.Application.Models.Idempotency;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Idempotency;

/// <summary>
/// Extensión por caso de uso del motor común de idempotencia durable del núcleo (ADR 0077 §3, KAN-457): revalida el permiso y la
/// pertenencia vigentes sobre <c>targetId</c> y proyecta la respuesta original (<c>StatusCode</c>, <c>Location?</c> y DTO).
/// </summary>
public interface IDurableIdempotencyContributor
{
    string Kind { get; }

    Task<Result<IdempotentReplayResponse>> ReplayAsync(Guid targetId, CancellationToken cancellationToken);
}
