using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Models.AssistantActions;

/// <summary>Lo que entregó el guardado. <c>AlreadySaved</c> distingue el comprobante recuperado de un efecto nuevo.</summary>
public sealed record AssistantActionSaved(object Value, bool AlreadySaved)
{
    /// <summary>La pantalla de lo que se acaba de guardar, si el área la dice. Un comprobante recuperado no la trae.</summary>
    public string? Path { get; init; }

    private const string RoutePrefix = "action:";

    /// <summary>
    /// Por qué no se muestra lo guardado: el acceso se perdió entre guardar y entregar. Lo hecho queda, y <see cref="Value"/> no lleva datos.
    /// </summary>
    public Error? Withheld { get; private init; }

    /// <summary>Se guardó, pero quien llama ya no puede ver el resultado. Nunca es un rechazo: decir que no se guardó sería falso.</summary>
    public static AssistantActionSaved WithoutAccess(Error reason, bool alreadySaved) => new(new object(), alreadySaved) { Withheld = reason };

    /// <summary>
    /// La ruta lógica con la que el servidor reserva el intento. Un pedido HTTP siempre empieza con «/»: no la puede imitar.
    /// </summary>
    public static string RouteOf(AssistantActionDefinition action)
    {
        ArgumentNullException.ThrowIfNull(action);
        return RoutePrefix + action.Key;
    }
}
