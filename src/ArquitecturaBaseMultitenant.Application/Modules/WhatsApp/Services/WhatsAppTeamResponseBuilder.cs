using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Conversations;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Identity;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

/// <summary>
/// Arma equipos con los nombres de sus integrantes. En la organización cada integrante es un miembro activo (memberId) y
/// su nombre sale de su cuenta (vacío si no lo tiene, como en Usuarios); en Plataforma, el nombre o correo del operador. Un integrante
/// que dejó de estar activo no se muestra. Las cuentas se leen por los puertos del núcleo, nunca de las tablas de identidad.
/// </summary>
internal sealed class WhatsAppTeamResponseBuilder(IWhatsAppTeamReader teams, IUserDisplayNameReader names,
    IPlatformOperatorDisplayReader operators, IConversationAgentReader agents)
{
    internal async Task<PagedResult<WhatsAppTeamResponse>> ListAsync(bool platform, WhatsAppTeamListRequest request, CancellationToken ct)
    {
        var page = platform ? await teams.ListPlatformAsync(request, ct) : await teams.ListOrganizationAsync(null, request, ct);
        return page.WithItems(await RowsAsync(page.Items, platform, ct));
    }

    internal async Task<Result<WhatsAppTeamDetailResponse>> DetailAsync(bool platform, Guid id, CancellationToken ct)
    {
        var row = platform ? await teams.FindPlatformAsync(id, ct) : await teams.FindOrganizationAsync(id, ct);
        return row is not null ? await DetailAsync(row, platform, ct) : WhatsAppErrors.TeamNotFound;
    }

    internal async Task<Result<WhatsAppTeamResponse>> ResponseAsync(bool platform, Guid id, CancellationToken ct)
    {
        var row = platform ? await teams.FindPlatformAsync(id, ct) : await teams.FindOrganizationAsync(id, ct);
        return row is not null ? (await RowsAsync([row], platform, ct))[0] : WhatsAppErrors.TeamNotFound;
    }

    internal async Task<IReadOnlyList<WhatsAppTeamResponse>> RowsAsync(IReadOnlyList<WhatsAppTeamRow> rows, bool platform, CancellationToken ct)
    {
        var people = await PeopleAsync(rows.SelectMany(row => row.MemberIds), platform, ct);
        var assistantNames = await AssistantNamesAsync(rows, platform, ct);
        return [.. rows.Select(row =>
        {
            var members = Members(row, people);
            return new WhatsAppTeamResponse(row.Id, row.Name, row.Inbox, members.Count,
                [.. members.Take(WhatsAppFeature.MaxMemberPreview).Select(member => member.Name)], row.NotifyAfterMinutes, row.Version)
            {
                AssistantId = platform ? null : row.AssistantId,
                AssistantName = row.AssistantId is { } id ? assistantNames.GetValueOrDefault(id) : null,
            };
        })];
    }

    internal async Task<WhatsAppTeamDetailResponse> DetailAsync(WhatsAppTeamRow row, bool platform, CancellationToken ct)
    {
        var assistantNames = await AssistantNamesAsync([row], platform, ct);
        return new(row.Id, row.Name, row.Inbox, Members(row, await PeopleAsync(row.MemberIds, platform, ct)), row.NotifyAfterMinutes, row.Version)
        {
            AssistantId = platform ? null : row.AssistantId,
            AssistantName = row.AssistantId is { } id ? assistantNames.GetValueOrDefault(id) : null,
        };
    }

    private async Task<Dictionary<Guid, string>> AssistantNamesAsync(IReadOnlyList<WhatsAppTeamRow> rows, bool platform, CancellationToken ct)
    {
        if (platform) return [];
        var ids = rows.Where(row => row.AssistantId.HasValue).Select(row => row.AssistantId!.Value).Distinct().ToArray();
        return ids.Length == 0 ? [] : (await agents.ReadIdentitiesAsync(ids, ct)).ToDictionary(agent => agent.Id, agent => agent.Name);
    }

    /// <summary>Integrante → cuenta y nombre; en la organización, solo los miembros activos.</summary>
    internal async Task<IReadOnlyDictionary<Guid, TeamPerson>> PeopleAsync(IEnumerable<Guid> ids, bool platform, CancellationToken ct)
    {
        var distinct = ids.Distinct().ToArray();
        if (platform)
            return (await operators.ListAsync(distinct, ct)).ToDictionary(person => person.UserId,
                person => new TeamPerson(person.UserId, PlatformWhatsAppOperatorResolver.Label(person.DisplayName, person.PrimaryEmail)));
        var accounts = (await teams.ListActiveMembersAsync(distinct, ct)).ToDictionary(member => member.MemberId, member => member.UserId);
        var displayNames = await names.FindAsync([.. accounts.Values.Distinct()], ct);
        return accounts.ToDictionary(pair => pair.Key, pair => new TeamPerson(pair.Value, displayNames.GetValueOrDefault(pair.Value) ?? string.Empty));
    }

    private static List<WhatsAppReferenceResponse> Members(WhatsAppTeamRow row, IReadOnlyDictionary<Guid, TeamPerson> people) =>
        [.. row.MemberIds.Where(people.ContainsKey).Select(id => new WhatsAppReferenceResponse(id, people[id].Name))
            .OrderBy(member => member.Name, StringComparer.CurrentCulture).ThenBy(member => member.Id)];

    internal sealed record TeamPerson(Guid UserId, string Name);
}
