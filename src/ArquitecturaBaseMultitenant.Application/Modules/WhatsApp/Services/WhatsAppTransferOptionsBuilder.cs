using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

/// <summary>
/// Arma las opciones de «Pasar» de una conversación de organización (<c>inbox</c> con valor) o de una consulta de Plataforma
/// (<c>inbox</c> nulo), y los equipos de la bandeja para filtrarla: solo lee, fuera de la transacción. Un equipo cuenta los
/// integrantes que siguen vigentes; las personas son las de su equipo o, sin equipo, las de todos los equipos de la bandeja, y
/// solo las que el pase acepta (KAN-86): cuenta activa y permiso de atender esa bandeja (<see cref="WhatsAppAttendancePolicy"/>).
/// </summary>
internal sealed class WhatsAppTransferOptionsBuilder(IWhatsAppTeamReader teams, WhatsAppTeamResponseBuilder teamPeople,
    WhatsAppConversationResponseBuilder responses, WhatsAppAttendancePolicy attendance)
{
    internal async Task<Result<PagedResult<WhatsAppTransferTeamResponse>>> TeamsAsync(WhatsAppInbox? inbox, Guid id,
        WhatsAppTransferOptionListRequest request, CancellationToken ct)
    {
        if (await responses.RowAsync(inbox, id, ct) is null) return WhatsAppErrors.ConversationNotFound;
        var page = await PageAsync(inbox, request, ct);
        var people = await teamPeople.PeopleAsync(page.Items.SelectMany(team => team.MemberIds), inbox is null, ct);
        return page.Map(team => new WhatsAppTransferTeamResponse(team.Id, team.Name, team.MemberIds.Count(people.ContainsKey)));
    }

    internal async Task<Result<PagedResult<WhatsAppTransferPersonResponse>>> PeopleAsync(WhatsAppInbox? inbox, Guid id,
        WhatsAppTransferOptionListRequest request, CancellationToken ct)
    {
        if (await responses.RowAsync(inbox, id, ct) is not { } row) return WhatsAppErrors.ConversationNotFound;
        var memberIds = await teams.ListTransferMembersAsync(inbox, row.Team?.Id, ct);
        var people = await teamPeople.PeopleAsync(memberIds, inbox is null, ct);
        var attendants = await attendance.ListAttendantsAsync([.. people.Values.Select(person => person.UserId).Distinct()], inbox, ct);
        return await responses.PeopleAsync(inbox, people.Where(person => attendants.Contains(person.Value.UserId)).ToDictionary(), request, ct);
    }

    internal async Task<PagedResult<WhatsAppReferenceResponse>> InboxTeamsAsync(WhatsAppInbox? inbox,
        WhatsAppInboxTeamListRequest request, CancellationToken ct) =>
        (await PageAsync(inbox, request, ct)).Map(team => new WhatsAppReferenceResponse(team.Id, team.Name));

    private async Task<PagedResult<WhatsAppTeamRow>> PageAsync(WhatsAppInbox? inbox, PagedRequest request, CancellationToken ct) =>
        inbox is { } box ? await teams.ListOrganizationAsync(box, request, ct) : await teams.ListPlatformAsync(request, ct);
}
