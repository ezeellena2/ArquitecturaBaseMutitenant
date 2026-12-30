using ArquitecturaBaseMultitenant.Application.Models.Idempotency;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Idempotency;

/// <summary>
/// Expone al escritor la solicitud ya reservada por el consumidor y al consumidor el vínculo confirmado.
/// Cada intento usa la misma clave de la operación. El alcance no reserva ni libera claves en el almacén.
/// </summary>
public interface IIdempotentRequestScope
{
    IDisposable Enter(IdempotentRequest request);

    (string Kind, Guid TargetId)? CommittedBinding { get; }
}
