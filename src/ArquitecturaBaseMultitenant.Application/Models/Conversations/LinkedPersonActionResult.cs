namespace ArquitecturaBaseMultitenant.Application.Models.Conversations;

/// <summary>Qué pasó con una propuesta confirmada desde el canal. No lleva nombres ni valores.</summary>
public sealed record LinkedPersonActionResult(Guid ProposalId, string Action, LinkedPersonActionOutcome Outcome);

/// <summary>Cómo terminó la confirmación.</summary>
public enum LinkedPersonActionOutcome
{
    /// <summary>Se guardó ahora.</summary>
    Saved,
    /// <summary>Ya estaba hecho, desde este canal o desde la aplicación.</summary>
    AlreadyDone,
    /// <summary>Hay que revisarla en la aplicación. No se guardó nada.</summary>
    NeedsScreen,
}
