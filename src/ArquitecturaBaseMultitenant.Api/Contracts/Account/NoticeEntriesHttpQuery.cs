using ArquitecturaBaseMultitenant.Application.Models.Notifications;

namespace ArquitecturaBaseMultitenant.Api.Contracts.Account;

/// <summary>Los filtros de Novedades. El período de la persona nunca viaja: sale de su sesión.</summary>
public sealed record NoticeEntriesHttpQuery(string? After, int Limit = 10, string? Search = null, NoticeEntryState? State = null,
    string? Kind = null, DateTime? From = null, DateTime? To = null)
{
    public override string ToString() => nameof(NoticeEntriesHttpQuery);

    public ListNoticeEntriesRequest ToModel() => new()
    {
        After = After,
        Limit = Limit,
        Search = Search,
        State = State,
        Kind = Kind,
        FromUtc = From,
        ToUtc = To,
    };
}
