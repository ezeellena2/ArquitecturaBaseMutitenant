using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Integrations;

/// <summary>Transporte de los medios de Meta, separado del envío de mensajes.</summary>
public interface IWhatsAppMediaClient
{
    /// <summary>Abre el archivo durante <paramref name="consume"/>. La lectura debe usar el token recibido por el callback.</summary>
    Task<WhatsAppMediaDownloadResult<T>> DownloadAsync<T>(string mediaId, string phoneNumberId, string token,
        Func<WhatsAppMediaDownload, CancellationToken, Task<T>> consume, CancellationToken ct);

    /// <summary>Sube el contenido verificado, toma posesión del stream y devuelve el ID sin enviar ningún mensaje.</summary>
    Task<WhatsAppMediaUploadResult> UploadAsync(string phoneNumberId, string token, Stream content, string mediaType,
        string fileName, CancellationToken ct);
}
