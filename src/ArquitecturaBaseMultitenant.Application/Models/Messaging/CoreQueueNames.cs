namespace ArquitecturaBaseMultitenant.Application.Models.Messaging;

/// <summary>
/// Las colas dedicadas del núcleo, además de <see cref="QueuedMessageDefinition.DefaultQueue"/>: lo que espera a un
/// proveedor externo no va en <c>work</c> (<c>ExternalWaitQueueTests</c>, KAN-469).
/// </summary>
public static class CoreQueueNames
{
    /// <summary>El drenaje del outbox, que espera al correo y a Meta (KAN-694).</summary>
    public const string Outbox = "outbox";

    /// <summary>El borrado de archivos liberados, que espera al almacén externo (KAN-698).</summary>
    public const string Files = "files";
}
