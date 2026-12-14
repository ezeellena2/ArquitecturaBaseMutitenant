using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;

/// <summary>El descubrimiento del rescate de los turnos de WhatsApp (ADR 0080 §4), sin alcance activo.</summary>
public interface IWhatsAppTurnReader
{
    /// <summary>
    /// Las organizaciones con un ítem de <paramref name="kind"/> vencido antes de <paramref name="dueBeforeUtc"/>, en una sola
    /// consulta (<c>SECURITY DEFINER</c>, KAN-456).
    /// </summary>
    Task<IReadOnlyList<Guid>> ListOrganizationsWithDueItemsAsync(WhatsAppTurnItemKind kind, DateTime dueBeforeUtc, CancellationToken ct);
}
