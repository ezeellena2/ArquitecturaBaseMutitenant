namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;

public interface IWhatsAppTemplateRefreshRepository
{
    /// <summary>Anota el pedido de las cuentas que no lo tenían desde <paramref name="staleBeforeUtc"/>; true si anotó alguna.</summary>
    Task<bool> TryClaimAsync(IReadOnlyCollection<string> wabaIds, DateTime nowUtc, DateTime staleBeforeUtc, CancellationToken ct);
}
