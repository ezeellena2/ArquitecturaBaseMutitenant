using System.Runtime.ExceptionServices;
using SkiaSharp;

namespace ArquitecturaBaseMultitenant.Infrastructure.Files;

/// <summary>
/// Le da a Skia dónde guardar la imagen sin que se entere de una falla. Una excepción que cruza su código nativo termina el proceso en
/// Linux, y avisarle que no se pudo escribir lo termina en Windows: con el disco lleno se cortaban los pedidos de todas las organizaciones.
/// </summary>
internal sealed class FileImageWriter(Stream destination) : SKManagedWStream(destination, disposeManagedStream: false)
{
    private Exception? _failure;

    /// <summary>Lanza la falla que hubo mientras Skia guardaba. Hay que llamarlo antes de usar el resultado.</summary>
    internal void ThrowIfFailed()
    {
        if (_failure is not null) ExceptionDispatchInfo.Throw(_failure);
    }

    // Después de una falla contesta que sí y descarta lo que siga, hasta que Skia termine.
    protected override bool OnWrite(IntPtr buffer, IntPtr size)
    {
        if (_failure is not null) return true;
        try
        {
            return base.OnWrite(buffer, size);
        }
        catch (Exception error)
        {
            _failure = error;
            return true;
        }
    }

    // Vaciar el destino también puede fallar: lo hace quien lo abrió, ya en .NET.
    protected override void OnFlush() { }
}
