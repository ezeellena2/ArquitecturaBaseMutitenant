namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;

/// <summary>
/// Los textos que la exportación tapa, según por qué: los de quien borró su cuenta y los de quien fue invitado y nunca llegó a tener una acá.
/// Cada grupo lleva su propia marca.
/// </summary>
public sealed record AssistantExportRedaction(IReadOnlyList<string> DeletedAccounts, IReadOnlyList<string> InvitedPeople)
{
    public override string ToString() => nameof(AssistantExportRedaction);
}
