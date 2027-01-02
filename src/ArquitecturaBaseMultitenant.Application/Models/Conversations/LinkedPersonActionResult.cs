namespace ArquitecturaBaseMultitenant.Application.Models.Conversations;

/// <summary>Qué pasó con una propuesta confirmada desde el canal. Los textos salen de los recursos del área, en el idioma de la persona.</summary>
public sealed record LinkedPersonActionResult(Guid ProposalId, string Action, LinkedPersonActionOutcome Outcome)
{
    /// <summary>El nombre de la acción, como en la tarjeta.</summary>
    public string Title { get; init; } = string.Empty;

    /// <summary>Lo que dice el área al guardar o el motivo por el que no dejó. Sin él, el canal usa su texto general.</summary>
    public string? Message { get; init; }

    /// <summary>La pantalla de lo que se guardó, sin el dominio. Sin ella, se ve desde la conversación.</summary>
    public string? Path { get; init; }

    public override string ToString() => nameof(LinkedPersonActionResult);
}

/// <summary>Cómo terminó la confirmación. Salvo en <c>Saved</c> y <c>AlreadyDone</c>, no se guardó nada; en <c>Unconfirmed</c> no se sabe.</summary>
public enum LinkedPersonActionOutcome
{
    /// <summary>Se guardó ahora.</summary>
    Saved,
    /// <summary>Ya estaba hecho, desde este canal o desde la aplicación.</summary>
    AlreadyDone,
    /// <summary>Hay que revisarla en la aplicación.</summary>
    NeedsScreen,
    /// <summary>Solo al revisar: se puede confirmar.</summary>
    Ready,
    /// <summary>La persona la corrigió: vale la última.</summary>
    Replaced,
    /// <summary>Pasó su plazo.</summary>
    Expired,
    /// <summary>Lo que se iba a cambiar, o algo que nombra, ya es otra cosa.</summary>
    Changed,
    /// <summary>La persona ya no tiene el permiso de la acción.</summary>
    Forbidden,
    /// <summary>El módulo de la acción está apagado.</summary>
    Off,
    /// <summary>Una regla del área no dejó guardarla.</summary>
    Rejected,
    /// <summary>Un intento quedó sin comprobar.</summary>
    Unconfirmed,
}
