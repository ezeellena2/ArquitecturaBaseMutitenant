namespace ArquitecturaBaseMultitenant.Application.Models.Files;

public static class StoredFileCleanupPolicy
{
    public const int BatchSize = 100;

    /// <summary>Cuántas páginas vuelve a encolar el rescate por dueño en una vuelta; el resto queda para la siguiente.</summary>
    public const int MaxPagesPerRun = 20;

    /// <summary>
    /// Cuántas veces vuelve el rescate sobre un archivo antes de dejarlo para revisar. Cada pedido reintenta un día por su cuenta y el
    /// rescate pasa una vez por día: son unas tres semanas. Las consultas del reclamo y del descubrimiento repiten el número como literal.
    /// </summary>
    public const int MaxRescueAttempts = 10;

    /// <summary>
    /// La espera entre dos rescates se duplica desde una hora hasta este tope. Es menor que un día para que la pasada siguiente, que
    /// corre a la misma hora, no lo encuentre por vencer.
    /// </summary>
    public static readonly TimeSpan MaxRescueDelay = TimeSpan.FromHours(20);

    public static readonly TimeSpan JournalGrace = TimeSpan.FromHours(24);
    public static readonly TimeSpan ReleasedGrace = TimeSpan.FromHours(1);

    /// <summary>Lo que espera un archivo a que conteste el almacén, para que uno colgado no gaste el plazo de su lote.</summary>
    public static readonly TimeSpan FileTimeout = TimeSpan.FromSeconds(10);

    /// <summary>Lo que tiene un lote cortado para guardar lo que ya borró, cuando su plazo venció o la copia se apaga.</summary>
    public static readonly TimeSpan ProgressGrace = TimeSpan.FromSeconds(5);
}
