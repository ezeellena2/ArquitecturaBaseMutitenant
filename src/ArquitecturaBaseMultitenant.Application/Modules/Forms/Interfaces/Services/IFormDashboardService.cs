using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Services;

/// <summary>El tablero de las respuestas de un formulario, con los filtros de la planilla, y los ajustes de quien lo mira (E15, B9).</summary>
public interface IFormDashboardService
{
    /// <summary>Las tarjetas del tablero, agrupadas por día, semana o mes en la zona de quien mira.</summary>
    Task<Result<FormDashboardResponse>> GetAsync(Guid formId, FormDashboardRequest request, CancellationToken cancellationToken);

    /// <summary>Lo que quitó y qué cuenta cada tarjeta para quien mira, sin lo que ya no existe en la versión activa.</summary>
    Task<Result<FormDashboardSettingsResponse>> GetSettingsAsync(Guid formId, CancellationToken cancellationToken);

    /// <summary>Reemplaza todos los ajustes de quien mira, sin versión; con más de 100 claves, <c>Forms.Dashboard.SettingsInvalid</c>.</summary>
    Task<Result> UpdateSettingsAsync(Guid formId, UpdateFormDashboardSettingsRequest request, CancellationToken cancellationToken);
}
