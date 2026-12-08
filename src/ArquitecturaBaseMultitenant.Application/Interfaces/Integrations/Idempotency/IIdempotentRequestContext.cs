using ArquitecturaBaseMultitenant.Application.Models.Idempotency;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Idempotency;

public interface IIdempotentRequestContext
{
    IdempotentRequest? Request { get; }

    void CommitBinding(string kind, Guid targetId);
}
