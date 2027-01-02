using ArquitecturaBaseMultitenant.Application.Models.Notifications;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Services;

/// <summary>El historial de Novedades de la persona en la organización y el período de la sesión.</summary>
public interface INoticeHistoryService
{
    Task<Result<NoticeEntryListResponse>> ListAsync(ListNoticeEntriesRequest request, CancellationToken cancellationToken);
    Task<Result<NoticeEntryResponse>> GetAsync(string id, CancellationToken cancellationToken);

    /// <summary>Guarda o quita de guardadas. Repetirlo da el mismo resultado y guardar no extiende el plazo.</summary>
    Task<Result> SetSavedAsync(string id, bool saved, CancellationToken cancellationToken);

    /// <summary>Organizaciones con novedades vencidas, también las suspendidas.</summary>
    Task<Result<IReadOnlyList<Guid>>> ListOrganizationsWithExpiredAsync(CancellationToken cancellationToken);

    /// <summary>Borra una tanda de vencidas en la organización activa y devuelve cuántas borró.</summary>
    Task<Result<int>> CleanupExpiredAsync(CancellationToken cancellationToken);
}
