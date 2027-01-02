namespace ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;

/// <summary>Lee el plazo de historial vigente en Configuración de Plataforma. B9 aporta la fuente antes de habilitar la escritura.</summary>
public interface INoticeHistoryRetentionReader
{
    Task<int> FindRetentionDaysAsync(CancellationToken ct);
}
