namespace ArquitecturaBaseMultitenant.Application.Models.AssistantActions;

/// <summary>Lo que entregó el guardado. <c>AlreadySaved</c> distingue el comprobante recuperado de un efecto nuevo.</summary>
public sealed record AssistantActionSaved(object Value, bool AlreadySaved)
{
    private const string RoutePrefix = "action:";

    /// <summary>
    /// La ruta lógica con la que el servidor reserva el intento. Un pedido HTTP siempre empieza con «/»: no la puede imitar.
    /// </summary>
    public static string RouteOf(AssistantActionDefinition action)
    {
        ArgumentNullException.ThrowIfNull(action);
        return RoutePrefix + action.Key;
    }
}
