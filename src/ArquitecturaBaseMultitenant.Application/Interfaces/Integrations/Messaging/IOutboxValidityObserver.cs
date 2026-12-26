namespace ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;

/// <summary>
/// Puerto neutral disparado dentro de la unidad de trabajo que guarda la configuración de Plataforma cuando acorta la vigencia de una clase
/// de mensaje: el módulo que ya programó un cierre con la anterior encola acá su señal (trabajo 12). Alargarla no avisa, porque nunca le da
/// más tiempo a lo que está en curso.
/// </summary>
public interface IOutboxValidityObserver
{
    Task OnValidityShortenedAsync(OutboxValidityCategory category, CancellationToken cancellationToken);
}
