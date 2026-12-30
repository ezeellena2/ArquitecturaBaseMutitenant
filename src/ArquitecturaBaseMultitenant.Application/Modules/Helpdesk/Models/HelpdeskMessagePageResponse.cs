using ArquitecturaBaseMultitenant.Domain.Helpdesk;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;

/// <summary>La página solo acredita novedades que se alcanzaron sin huecos.</summary>
public sealed record HelpdeskMessagePageResponse(IReadOnlyList<HelpdeskMessageResponse> Items, string? NextCursor,
    bool HasMore, long? SeenRevision, string? Receipt)
{
    public override string ToString() => nameof(HelpdeskMessagePageResponse);
}

public sealed record HelpdeskMessageResponse(Guid Id, string? AuthorName, bool FromSupport, string Text,
    DateTime CreatedAtUtc, DateTime? EditedAtUtc, HelpdeskDeliveryState DeliveryState)
{
    public override string ToString() => nameof(HelpdeskMessageResponse);
}

public sealed record HelpdeskThreadScopeRow(HelpdeskRequestScope Scope, long Revision, bool Participates);
public sealed record HelpdeskMessageRow(Guid? AuthorId, HelpdeskMessageResponse Item);
public sealed record HelpdeskMessagePageRow(IReadOnlyList<HelpdeskMessageRow> Items, string? NextCursor, long Through);
