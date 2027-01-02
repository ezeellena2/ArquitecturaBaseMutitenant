using System.Text.Json.Serialization;

namespace ArquitecturaBaseMultitenant.Application.Models.Files;

/// <summary>Si la instalación puede procesar videos. Sin las dos herramientas no se ofrece ninguna carga.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<VideoToolStatus>))]
public enum VideoToolStatus
{
    Ready,

    /// <summary>No se indicó ninguna carpeta.</summary>
    NotConfigured,

    /// <summary>La carpeta indicada no es una ruta absoluta o no tiene FFmpeg y FFprobe.</summary>
    Missing,
}
