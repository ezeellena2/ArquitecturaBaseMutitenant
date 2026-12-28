namespace ArquitecturaBaseMultitenant.Application.Models.Messaging;

/// <summary>Qué evidencia permite dejar de contar un mensaje como trabado en el panel de Plataforma.</summary>
public enum QueuedMessageResolution
{
    /// <summary>Terminó el mensaje o su revisión siguiente.</summary>
    Itself,

    /// <summary>Terminó después otro del mismo tipo para la misma organización.</summary>
    LaterByOrganization,

    /// <summary>Se completó el mismo trabajo individual.</summary>
    SameWork,

    /// <summary>Terminó después otro envío del mismo asunto.</summary>
    SameSubject,

    /// <summary>Ya no queda ninguno de los archivos que debía borrar.</summary>
    FilesReleased,
}
