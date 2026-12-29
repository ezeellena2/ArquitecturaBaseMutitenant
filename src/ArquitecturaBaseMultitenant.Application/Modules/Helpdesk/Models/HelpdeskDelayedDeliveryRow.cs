namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;

/// <summary>Datos mínimos para fechar el aviso y abrir el pedido con su control de acceso.</summary>
public sealed record HelpdeskDelayedDeliveryRow(Guid Id, DateTime CreatedAtUtc);
