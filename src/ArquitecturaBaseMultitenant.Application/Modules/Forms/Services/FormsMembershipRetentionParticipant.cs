using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Legal;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

/// <summary>
/// A quién conserva Formularios cuando su invitación venció hace más del plazo (ADR 0062): a quien le cargaron algún dato (E16), hasta
/// que se lo vacíen o alguien resuelva la invitación. No mira si el módulo está prendido: apagado, los valores siguen guardados.
/// </summary>
internal sealed class FormsMembershipRetentionParticipant(IFormPersonDataRepository repository, IFormPersonDataReader reader)
    : IMembershipRetentionParticipant
{
    public async Task<IReadOnlyCollection<Guid>> ListRetainedAsync(IReadOnlyCollection<Guid> memberIds, CancellationToken ct) =>
        await reader.ListMembersWithValuesAsync(memberIds, ct);

    public async Task<bool> LockAndCheckRetainedAsync(Guid memberId, CancellationToken ct)
    {
        await repository.LockMemberAsync(memberId, ct);
        return (await reader.ListMembersWithValuesAsync([memberId], ct)).Count > 0;
    }
}
