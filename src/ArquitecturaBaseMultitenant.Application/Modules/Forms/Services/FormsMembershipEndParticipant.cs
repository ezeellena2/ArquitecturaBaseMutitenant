using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Legal;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Models.Legal;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

/// <summary>
/// Fin de una membresía en Formularios (E16, B5 y precisión 9): los valores de los datos de las personas son de la persona en la
/// organización, así que se van con ella. Dentro del alcance y la UoW del llamador, toma el bloqueo de la persona y borra su fila de
/// valores; la FK con <c>ON DELETE CASCADE</c> no alcanza, porque el miembro no se borra y el borrado tiene que quedar en la
/// auditoría.
/// </summary>
internal sealed class FormsMembershipEndParticipant(IFormPersonDataRepository personData, ITenantContext tenant)
    : IMembershipEndParticipant
{
    public async Task OnEndedAsync(MembershipEndContext context, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (tenant.RequiredTenantId != context.TenantId)
            throw new InvalidOperationException("The membership end needs the caller's tenant scope.");

        await personData.LockMemberAsync(context.MemberId, ct);
        if (await personData.GetValuesAsync(context.MemberId, expectedVersion: null, ct) is { } values)
            personData.RemoveValues(values);
    }
}
