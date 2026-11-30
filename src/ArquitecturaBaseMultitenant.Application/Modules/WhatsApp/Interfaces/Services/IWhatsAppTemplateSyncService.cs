using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;

/// <summary>La sincronización periódica del estado de las plantillas con Meta, cuenta por cuenta, y el alta de las faltantes en cada organización.</summary>
public interface IWhatsAppTemplateSyncService
{
    /// <summary>Trae de Meta las plantillas de esa cuenta vigente y guarda su estado en una transacción independiente.</summary>
    Task<Result<bool>> SyncAccountAsync(WhatsAppTemplateAccountRow account, CancellationToken cancellationToken);

    /// <summary>Crea en Meta las plantillas de la organización actual que todavía faltan en esa cuenta activa.</summary>
    Task<Result> SyncOrganizationMissingAsync(WhatsAppTemplateAccountRow account, CancellationToken cancellationToken);
}
