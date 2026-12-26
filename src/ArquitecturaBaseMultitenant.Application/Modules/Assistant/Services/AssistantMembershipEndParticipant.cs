using ArquitecturaBaseMultitenant.Application.Common.Exceptions;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Identity;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Legal;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Models.Legal;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Tenancy;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;

/// <summary>
/// Al salir de una organización se va el historial privado, aunque estuviera guardado. El consumo y el cupo siguen vigentes
/// y cada turno interrumpido conserva su trabajo técnico para cerrar el gasto.
/// </summary>
internal sealed class AssistantMembershipEndParticipant(IAssistantAccountDeletionCleanupRepository cleanup, ITenantContext tenant,
    IUserStatusReader accounts, AssistantAudioCleanupWriter audio, AssistantFileReleaseIssuer releases, TimeProvider clock) : IMembershipEndParticipant
{
    public async Task OnEndedAsync(MembershipEndContext context, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (tenant.RequiredTenantId != context.TenantId)
            throw Invariant.Broken("The membership end needs the caller's tenant scope.");

        // La baja ejecuta su propio participante en esta misma transacción: también elimina los trabajos y anonimiza el gasto.
        // Una versión anterior puede haber activado al miembro sin período y aun así tener conversaciones.
        if (context.UserId is not { } owner || context.Reason == MemberRemovalReason.AccountDeleted) return;
        await accounts.LockForCleanupAsync(owner, ct);
        foreach (var work in await cleanup.LockMembershipWorksAsync(owner, context.TenantId, ct))
            work.RequestStop();
        await cleanup.ClearOwnedSnapshotsAsync(owner, context.TenantId, ct);
        await audio.RemoveMembershipAsync(owner, context.TenantId, ct);
        if (await cleanup.RemoveConversationsAsync(owner, context.TenantId, clock.GetUtcNow().UtcDateTime, ct))
            await releases.RequestAsync(ct);
    }
}
