namespace ArquitecturaBaseMultitenant.Application.Models.Messaging;

/// <summary>
/// Un ítem pendiente que el turno de una organización reclamó en la tabla del módulo (ADR 0080 §2): su id y cuántas veces
/// falló antes.
/// </summary>
public sealed record OrganizationTurnItem(Guid Id, int Attempts);

/// <summary>Qué pasó con un ítem del tramo: terminó (en cualquier estado final) o hay que reintentarlo más tarde.</summary>
public enum OrganizationTurnItemOutcome
{
    Done,
    RetryLater,
}
