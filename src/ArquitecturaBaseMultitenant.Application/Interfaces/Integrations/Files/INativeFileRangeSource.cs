namespace ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Files;

/// <summary>
/// Capacidad opcional del flujo que devuelve IFileStore.OpenReadAsync para un objeto de versión fija.
/// La apertura solo obtiene los metadatos. Cada lectura pide al origen como máximo el tramo indicado,
/// sin recorrer el prefijo ni descargar el resto. El llamador sigue siendo dueño del flujo.
/// </summary>
public interface INativeFileRangeSource
{
    long ContentLength { get; }

    /// <summary>Lee desde una posición absoluta. Devuelve cero al final del objeto o si el destino está vacío.</summary>
    ValueTask<int> ReadAtAsync(long offset, Memory<byte> destination, CancellationToken cancellationToken);
}
