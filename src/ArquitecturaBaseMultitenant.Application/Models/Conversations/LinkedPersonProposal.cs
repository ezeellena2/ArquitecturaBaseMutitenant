namespace ArquitecturaBaseMultitenant.Application.Models.Conversations;

/// <summary>
/// Lo que preparó el Asistente, como lo ve ahora quien lo pidió. Los nombres y los valores salen del servidor, nunca del modelo.
/// </summary>
public sealed record LinkedPersonProposal(Guid Id, string Title, LinkedPersonProposalState State)
{
    /// <summary>Sobre qué se hace, al editar o quitar.</summary>
    public string? Subject { get; init; }

    public IReadOnlyList<LinkedPersonProposalLine> Lines { get; init; } = [];

    /// <summary>Lo que pasa afuera al confirmarla, o por qué se termina en la aplicación.</summary>
    public string? Effect { get; init; }

    /// <summary>La persona lo pidió privado: el canal muestra solo <see cref="Effect"/> y el enlace, sin lo que contó.</summary>
    public bool IsPrivate { get; init; }

    public override string ToString() => nameof(LinkedPersonProposal);
}

/// <summary>Un dato de la propuesta con su nombre visible y, al editar, lo que había antes.</summary>
public sealed record LinkedPersonProposalLine(string Name, string Value, string? Before = null)
{
    public override string ToString() => nameof(LinkedPersonProposalLine);
}

/// <summary><c>Confirmable</c>: alcanza con un botón. <c>NeedsScreen</c>: se termina en la aplicación. <c>Closed</c>: ya no se puede confirmar.</summary>
public enum LinkedPersonProposalState { Confirmable, NeedsScreen, Closed }
