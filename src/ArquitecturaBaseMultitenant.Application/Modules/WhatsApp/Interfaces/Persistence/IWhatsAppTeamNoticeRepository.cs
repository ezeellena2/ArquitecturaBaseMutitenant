using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;

/// <summary>
/// Los avisos «Chats esperando» ya enviados: de la organización del claim o de Plataforma. Exige la transacción del caso de
/// uso; el lock serializa una vuelta del aviso por organización (o por Plataforma).
/// </summary>
public interface IWhatsAppTeamNoticeRepository
{
    Task LockAsync(bool platform, CancellationToken ct);
    /// <summary>La fila del chat que deja de esperar, con el bloqueo que igual toma su guardado: la entrada todavía no la bloqueó.</summary>
    Task LockChatAsync(bool platform, Guid chatId, CancellationToken ct);
    /// <summary>
    /// El lock de <see cref="LockAsync"/>, compartido entre quienes sacan chats de la espera: no se esperan entre ellos, sí a una
    /// vuelta en curso, cuya marca todavía sin confirmar no verían.
    /// </summary>
    Task LockSharedAsync(bool platform, CancellationToken ct);
    Task<IReadOnlyList<WhatsAppTeamNoticeBase>> ListAsync(bool platform, CancellationToken ct);
    /// <summary>La marca del equipo con su fila bloqueada, después de <see cref="LockSharedAsync"/>; null si no avisó en este período.</summary>
    Task<WhatsAppTeamNoticeBase?> GetForUpdateAsync(bool platform, Guid teamId, CancellationToken ct);
    void Add(WhatsAppTeamNoticeBase notice);
    void Remove(WhatsAppTeamNoticeBase notice);
}
