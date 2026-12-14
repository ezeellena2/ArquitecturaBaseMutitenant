namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;

public interface IWhatsAppTemplateRefreshRepository
{
    /// <summary>Anota el pedido de las cuentas que no lo tenían desde <paramref name="staleBeforeUtc"/> y devuelve las que anotó.</summary>
    Task<IReadOnlyList<string>> TryClaimAsync(IReadOnlyCollection<string> wabaIds, DateTime nowUtc, DateTime staleBeforeUtc, CancellationToken ct);
}
