namespace ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;

/// <summary>
/// El turno de una organización en su cola (ADR 0080): lleva solo la organización y el id del turno, que lo identifica como
/// el vigente de esa organización y cola (<see cref="IOrganizationTurnQueue"/>). Un turno de la versión anterior llega sin id
/// (<see cref="TurnId"/> nulo, ADR 0060) y trabaja solo si no hay otro vigente.
/// </summary>
public interface IOrganizationTurnMessage : IQueuedMessage
{
    Guid? TurnId { get; }

    /// <summary>
    /// El carril del turno, cuando el mensaje declara más de uno por organización
    /// (<see cref="Models.Messaging.QueuedMessageFairness.LanesPerOrganization"/>); 0 en los de un solo carril.
    /// </summary>
    int Lane => 0;
}
