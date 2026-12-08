using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Models.Auth;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Services;

/// <summary>
/// El aviso a la cuenta encontrada por un pedido de «Recuperar mi cuenta» (ADR 0043 y 0076 §4): corre al momento como
/// consumidor de <see cref="NotifyAccountRecovery"/> y por minuto desde <c>AccountRecoveryNoticeJob</c> como rescate.
/// </summary>
public interface IAccountRecoveryNoticeService : IQueuedMessageConsumer<NotifyAccountRecovery>
{
    /// <summary>Encola el aviso de los pedidos registrados que todavía no lo tienen y devuelve cuántos resolvió.</summary>
    Task<Result<int>> NotifyAccountsAsync(CancellationToken cancellationToken);
}
