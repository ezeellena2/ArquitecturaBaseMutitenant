using ArquitecturaBaseMultitenant.Application.Common.Validation;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Resources;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

/// <summary>
/// Escribe el alta, el cambio y la baja de equipos de organización y de Plataforma dentro de la transacción que abre cada
/// servicio: bloquea y relee los integrantes vigentes antes de escribir, y al borrar desengancha bots y conversaciones.
/// </summary>
internal sealed class WhatsAppTeamWriter(IWhatsAppTeamRepository teams, IPlatformWhatsAppTeamRepository platformTeams,
    IWhatsAppTeamReader reader, IWhatsAppBotRepository bots, IPlatformWhatsAppBotRepository platformBots,
    IWhatsAppChatRepository chats, IPlatformWhatsAppChatRepository platformChats, PlatformWhatsAppOperatorResolver operators)
{
    internal async Task<Result<WhatsAppTeamChange>> CreateAsync(WhatsAppInbox? inbox, CreateWhatsAppTeamRequest request, CancellationToken ct)
    {
        if (!await ValidateMembersAsync(inbox is null, request.MemberIds!, ct))
            return FieldErrors.Validation("memberIds", WhatsAppTexts.Get("WhatsApp.Validation.SelectionInvalid"));
        if (inbox is { } box)
        {
            var team = WhatsAppTeam.Create(request.Name!, box, request.NotifyAfterMinutes, request.MemberIds!);
            teams.Add(team);
            return new WhatsAppTeamChange(team.Id, null, team.MemberIds.Count);
        }

        var platformTeam = PlatformWhatsAppTeam.Create(request.Name!, request.NotifyAfterMinutes, request.MemberIds!);
        platformTeams.Add(platformTeam);
        return new WhatsAppTeamChange(platformTeam.Id, null, platformTeam.MemberIds.Count);
    }

    internal async Task<Result<WhatsAppTeamChange>> UpdateAsync(bool platform, Guid id, UpdateWhatsAppTeamRequest request, CancellationToken ct)
    {
        WhatsAppTeamBase? team = platform ? await platformTeams.GetAsync(id, request.Version, ct) : await teams.GetAsync(id, request.Version, ct);
        if (team is null) return WhatsAppErrors.TeamNotFound;
        if (!await ValidateMembersAsync(platform, request.MemberIds!, ct))
            return FieldErrors.Validation("memberIds", WhatsAppTexts.Get("WhatsApp.Validation.SelectionInvalid"));
        var before = team.MemberIds.Count;
        var previousNotifyAfterMinutes = team.NotifyAfterMinutes;
        team.Update(request.Name!, request.NotifyAfterMinutes, request.MemberIds!);
        return new WhatsAppTeamChange(team.Id, before, team.MemberIds.Count) { PreviousNotifyAfterMinutes = previousNotifyAfterMinutes };
    }

    internal async Task<Result<WhatsAppTeamChange>> DeleteAsync(bool platform, Guid id, DeleteWhatsAppTeamRequest request, CancellationToken ct)
    {
        if (platform) await platformTeams.LockAsync([id], ct);
        else await teams.LockAsync([id], ct);
        WhatsAppTeamBase? team = platform ? await platformTeams.GetAsync(id, request.Version, ct) : await teams.GetAsync(id, request.Version, ct);
        if (team is null) return WhatsAppErrors.TeamNotFound;
        if (platform)
        {
            await platformBots.LockAsync(ct);
            (await platformBots.GetAsync(null, ct))?.LeaveTeam(team.Id);
            foreach (var chat in await platformChats.ListByTeamAsync(team.Id, ct)) chat.LeaveTeam();
            platformTeams.Remove((PlatformWhatsAppTeam)team);
        }
        else
        {
            foreach (var bot in await bots.ListAsync(ct)) bot.LeaveTeam(team.Id);
            foreach (var chat in await chats.ListByTeamAsync(team.Id, ct)) chat.LeaveTeam();
            teams.Remove((WhatsAppTeam)team);
        }

        return new WhatsAppTeamChange(team.Id, team.MemberIds.Count, null);
    }

    /// <summary>
    /// Los integrantes se bloquean con el mismo lock que toma lo que los da de baja o les saca el acceso (B12) y se releen
    /// después: si ese cambio está en curso, esto lo espera y decide con lo que quedó. En la organización, la primera
    /// lectura sin tracking solo ubica las cuentas que hay que bloquear; en Plataforma el lock es el global de operadores.
    /// </summary>
    private async Task<bool> ValidateMembersAsync(bool platform, IReadOnlyList<Guid> memberIds, CancellationToken ct)
    {
        if (memberIds.Count == 0) return true;
        if (platform)
        {
            await platformChats.LockOperatorsAsync(ct);
            return await operators.AreOperatorsAsync(memberIds, ct);
        }

        var active = await reader.ListActiveMembersAsync(memberIds, ct);
        if (active.Count != memberIds.Count) return false;
        await chats.LockAssigneesAsync([.. active.Select(member => member.UserId).Distinct()], ct);
        return (await reader.ListActiveMembersAsync(memberIds, ct)).Count == memberIds.Count;
    }
}

/// <summary>
/// Lo que cambió un equipo: su id, cuántos integrantes tenía antes y después, para el evento de seguridad de Plataforma, y el plazo
/// de aviso que tenía, para su espera.
/// </summary>
internal sealed record WhatsAppTeamChange(Guid Id, int? Before, int? After)
{
    internal int? PreviousNotifyAfterMinutes { get; init; }
}
