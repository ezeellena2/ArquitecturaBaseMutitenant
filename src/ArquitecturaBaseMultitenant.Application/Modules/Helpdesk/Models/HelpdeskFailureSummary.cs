using ArquitecturaBaseMultitenant.Domain.Helpdesk;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;

/// <summary>Solo columnas autorizadas del pedido de Sistema, sin unir el diagnóstico privado de Plataforma.</summary>
internal sealed record HelpdeskFailureSummaryRow(Guid? OrganizationId, string Reference, DateTime OccurredAtUtc,
    HelpdeskRequestStatus Status)
{
    public override string ToString() => nameof(HelpdeskFailureSummaryRow);
}

/// <summary>Datos de la ficha F12. El texto neutro lo traduce la web y la identidad se conserva en el contexto de lectura.</summary>
internal sealed record HelpdeskFailureSummary(string Reference, DateTime OccurredAtUtc, HelpdeskRequestStatus Status)
{
    public override string ToString() => nameof(HelpdeskFailureSummary);
}
