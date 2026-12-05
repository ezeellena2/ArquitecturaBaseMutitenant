using ArquitecturaBaseMultitenant.Domain.Forms;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;

/// <summary>
/// Escribe los ajustes personales del tablero de un formulario dentro de la UoW del servicio (E15, B9): uno por cuenta y formulario
/// en la organización activa, sin versión, porque es de una sola persona.
/// </summary>
public interface IFormDashboardSettingsRepository
{
    /// <summary>Serializa los guardados de esa cuenta en ese formulario: dos a la vez no chocan al crear la fila.</summary>
    Task LockAsync(Guid userId, Guid formId, CancellationToken ct);

    /// <summary>Los ajustes de esa cuenta en ese formulario, seguidos para reemplazarlos; <c>null</c> si nunca guardó.</summary>
    Task<FormDashboardSettings?> GetAsync(Guid userId, Guid formId, CancellationToken ct);

    void Add(FormDashboardSettings settings);
}
