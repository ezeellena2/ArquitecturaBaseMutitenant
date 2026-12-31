using ArquitecturaBaseMultitenant.Application.Models.Messaging;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;

/// <summary>Informa la disponibilidad sin revelar el destino ni autorizar un envío.</summary>
public interface IServiceNoticeAvailability
{
    Task<ServiceNoticeAvailability> ReadAsync(Guid userId, CancellationToken ct);
}

/// <summary>Resuelve el enlace del aviso citado para la cuenta y el método todavía vigentes.</summary>
public interface IServiceNoticeReply
{
    Task<string?> ResolvePathAsync(Guid outboxMessageId, Guid userId, Guid phoneMethodId, CancellationToken ct);
}
