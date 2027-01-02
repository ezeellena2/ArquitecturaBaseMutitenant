using System.Globalization;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Configuration;
using ArquitecturaBaseMultitenant.Application.Models.AssistantActions;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Resources;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.Extensions.Options;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Services;

/// <summary>Lo que se quiere hacer con un pedido que ya existe.</summary>
internal enum HelpdeskThreadUse { Reply, Confirm, Join, Remove }

/// <summary>Un pedido visible con las mismas capacidades que la ficha le ofrece a esa persona.</summary>
internal sealed record HelpdeskThread(HelpdeskMemberAccess Member, HelpdeskRequestDetailResponse Detail, bool Own)
{
    internal Guid Id => Detail.Request.Id;

    internal bool Allows(HelpdeskThreadUse use) => use switch
    {
        HelpdeskThreadUse.Reply => Detail.Can.Reply,
        HelpdeskThreadUse.Confirm => Detail.Can.Confirm,
        HelpdeskThreadUse.Join => Detail.Can.Join,
        _ => Detail.Can.Delete,
    };

    public override string ToString() => nameof(HelpdeskThread);
}

/// <summary>Un pedido que coincide con lo que nombró la persona. El título de un privado propio viene entero: quien lo muestra decide.</summary>
internal sealed record HelpdeskThreadRow(Guid Id, string? Number, string Title, bool IsPrivate)
{
    public override string ToString() => nameof(HelpdeskThreadRow);
}

/// <summary>Encuentra el pedido que nombró la persona, entre los que puede ver, y qué puede hacer con él ahora.</summary>
internal sealed class HelpdeskThreadResolver(HelpdeskMemberResolver members, IHelpdeskRequestReader requests, IHelpdeskSimilarReader similar,
    IHelpdeskSettingsReader settings, IOptions<HelpdeskOptions> options, TimeProvider clock)
{
    internal async Task<HelpdeskThread?> FindAsync(Guid id, CancellationToken ct)
    {
        if (await members.FindAsync(ct) is not { } member || await requests.ConversationAsync(id, member, ct) is not { } state
            || !member.Policy.CanRead(state.Scope, state.Participates)
            || await requests.FindDetailAsync(id, state.Scope, ct) is not { } detail) return null;
        var days = (await settings.FindAsync(ct))?.ConfirmationDays ?? HelpdeskSettingsLimits.DefaultConfirmationDays;
        return new(member, state.Present(detail, member, clock.GetUtcNow().UtcDateTime, days,
            await members.AuthorActiveAsync(state.Scope, member, ct), options.Value.JoinWritesEnabled), member.Policy.IsOwn(state.Scope));
    }

    /// <summary>Por su identificador, su número o su título. Con varios parecidos no elige: la persona aclara cuál.</summary>
    internal async Task<Result<HelpdeskThread>> ResolveAsync(HelpdeskThreadUse use, string text, CancellationToken ct)
    {
        if (!Guid.TryParse(text, out var id))
        {
            var rows = await SearchAsync(use, text, ct);
            var match = AssistantActionInputs.Match(rows, row => row.Number is { } number ? [row.Title, number] : [row.Title], text);
            // La búsqueda también mira la descripción: un solo resultado se muestra por su título antes de confirmar. Entre los de otras
            // personas alcanza con una palabra en común, así que uno que no coincide por el título nunca se elige solo.
            if (match is { Doubt: not null } || (match is null && rows.Count > (use == HelpdeskThreadUse.Join ? 0 : 1)))
                return HelpdeskRequestErrors.Ambiguous;
            if (rows.Count == 0) return HelpdeskRequestErrors.NotFound;
            id = (match?.Item ?? rows[0]).Id;
        }

        if (await FindAsync(id, ct) is not { } thread) return HelpdeskRequestErrors.NotFound;
        return thread.Allows(use) ? thread : HelpdeskRequestErrors.NotAllowed;
    }

    internal async Task<IReadOnlyList<HelpdeskThreadRow>> SearchAsync(HelpdeskThreadUse use, string? text, CancellationToken ct)
    {
        var search = string.IsNullOrWhiteSpace(text) ? null : AssistantActionInputs.SearchOf(text);
        // Lo compartido por otra persona se encuentra como en el alta: por el título, sin una lista para recorrer.
        if (use == HelpdeskThreadUse.Join) return await JoinableAsync(search, ct);
        if (await members.FindAsync(ct) is not { } member) return [];
        var query = new HelpdeskRequestsQuery(search, use == HelpdeskThreadUse.Confirm ? HelpdeskRequestType.Problem : null, null, null, null, null,
            AssistantActionLimits.Candidates)
        {
            Statuses = use switch
            {
                HelpdeskThreadUse.Confirm => [HelpdeskRequestStatus.Resolved],
                HelpdeskThreadUse.Remove => [HelpdeskRequestStatus.Resolved, HelpdeskRequestStatus.Deleted],
                _ => [HelpdeskRequestStatus.Received, HelpdeskRequestStatus.InProgress, HelpdeskRequestStatus.Resolved],
            },
        };
        var access = new HelpdeskReadAccess(member.TenantId, member, null, member.CanReadAll);
        var hidden = HelpdeskTexts.Get("Request.PrivateTitle", CultureInfo.CurrentUICulture);
        var found = (await requests.ListAsync(query, access, own: true, hidden, ct)).Page.Items.AsEnumerable();
        if (member.CanReadAll && use != HelpdeskThreadUse.Confirm)
            found = found.Concat((await requests.ListAsync(query, access, own: false, hidden, ct)).Page.Items);
        return [.. found.Where(row => row.Item.SystemFailure is null).DistinctBy(row => row.Item.Id)
            .Select(row => new HelpdeskThreadRow(row.Item.Id, row.Item.Number, row.Item.Title, row.Item.IsPrivate))];
    }

    private async Task<IReadOnlyList<HelpdeskThreadRow>> JoinableAsync(string? title, CancellationToken ct)
    {
        if (title is null || title.Length < HelpdeskSimilarRequest.MinimumTitleLength) return [];
        var open = new List<HelpdeskThreadRow>();
        foreach (var row in await similar.ListAsync(title, ct))
            if (await FindAsync(row.Id, ct) is { } thread && thread.Allows(HelpdeskThreadUse.Join)) open.Add(new(row.Id, row.Number, row.Title, false));
        return open;
    }
}
