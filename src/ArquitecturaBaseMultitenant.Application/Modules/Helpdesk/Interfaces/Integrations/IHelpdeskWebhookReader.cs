using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Integrations;

/// <summary>Autentica y extrae únicamente el vínculo y la fecha de las señales de esta instalación.</summary>
public interface IHelpdeskWebhookReader
{
    const int MaximumBytes = 5 * 1024 * 1024;
    Task<Result<HelpdeskSignal?>> ReadAsync(Stream body, string? signature, CancellationToken ct);
}

/// <summary>La señal nunca elige una organización, ni informa el estado de un pedido vigente.</summary>
public sealed record HelpdeskSignal(HelpdeskTicketChange Change, string JiraKey, bool Deleted)
{
    public override string ToString() => nameof(HelpdeskSignal);
}
