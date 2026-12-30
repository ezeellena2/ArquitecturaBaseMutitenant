using ArquitecturaBaseMultitenant.Application.Models.Files;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;

/// <summary>Reservas de la organización activa. Las altas y renovaciones requieren el bloqueo transaccional de la cuenta.</summary>
public interface IHelpdeskVideoRepository
{
    Task<HelpdeskVideoLimits?> LimitsAsync(CancellationToken ct);

    /// <summary>Para renovar, obtiene la última reserva de la cadena. El recibo siempre recupera el identificador exacto.</summary>
    Task<FileUploadGrant?> FindAsync(Guid grantId, bool latest, CancellationToken ct);

    /// <summary>Manifiesto privado, ordenado por índice y acotado a la cantidad de partes del permiso.</summary>
    Task<IReadOnlyList<FileUploadBlock>> BlocksAsync(Guid grantId, CancellationToken ct);

    /// <summary>Enésima alta más reciente de la persona en la organización, incluso si cambió su período.</summary>
    Task<DateTime?> FindLimitingGrantAsync(Guid userId, DateTime afterUtc, int limit, CancellationToken ct);

    /// <summary>Registra el permiso y consume el anterior en una sola transacción. Un único sucesor por permiso.</summary>
    void Add(FileUploadGrant grant, Guid? previousGrantId, DateTime createdAtUtc);
}
