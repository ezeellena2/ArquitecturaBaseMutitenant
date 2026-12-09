using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

/// <summary>
/// Toma el lock consultivo del equipo y relee su existencia vigente o en la bandeja esperada dentro de la transacción.
/// </summary>
internal sealed class WhatsAppTeamGuard(IWhatsAppTeamRepository teams, IPlatformWhatsAppTeamRepository platformTeams,
    IWhatsAppTeamReader reader, WhatsAppWaitingNoticeTriggerIssuer? waitingNoticeTriggers = null)
{
    internal Task ScheduleWaitingNoticeAsync(bool platform, WhatsAppChatBase chat, Guid? previousTeamId,
        DateTime? previousWaitingSinceUtc, CancellationToken ct) =>
        waitingNoticeTriggers is null ? Task.CompletedTask :
            waitingNoticeTriggers.ScheduleForChangeAsync(platform, chat, previousTeamId, previousWaitingSinceUtc, ct);

    internal Task<IReadOnlyList<WhatsAppTeamMemberRow>> ListActiveMembersAsync(IReadOnlyCollection<Guid> memberIds, CancellationToken ct) =>
        reader.ListActiveMembersAsync(memberIds, ct);

    internal Task LockAsync(WhatsAppInbox? inbox, Guid teamId, CancellationToken ct) =>
        inbox is null ? platformTeams.LockAsync([teamId], ct) : teams.LockAsync([teamId], ct);

    internal async Task<bool> ExistsInScopeAsync(WhatsAppInbox? inbox, Guid teamId, CancellationToken ct) =>
        inbox is { } box
            ? (await reader.FindOrganizationAsync(teamId, ct))?.Inbox == box
            : await reader.FindPlatformAsync(teamId, ct) is not null;

    internal async Task<bool> LockAndExistsAsync(bool platform, Guid teamId, CancellationToken ct)
    {
        if (platform)
        {
            await platformTeams.LockAsync([teamId], ct);
            return (await platformTeams.ListAsync([teamId], ct)).Count > 0;
        }

        await teams.LockAsync([teamId], ct);
        return (await teams.ListAsync([teamId], ct)).Count > 0;
    }
}
