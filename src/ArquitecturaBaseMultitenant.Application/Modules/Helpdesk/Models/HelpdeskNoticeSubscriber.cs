namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;

/// <summary>Destinatario de un episodio, sin dirección ni datos del pedido.</summary>
public sealed record HelpdeskNoticeSubscriber(Guid UserId, Guid PeriodId, HelpdeskNoticeChoices Choices);
