using System.ComponentModel.DataAnnotations;
using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Domain.Common;

namespace ArquitecturaBaseMultitenant.Application.Models.Notifications;

/// <summary>Filtra el historial. El texto busca por formulario o por número: «82» y «S-82» encuentran la S-000082.</summary>
public sealed record ListNoticeEntriesRequest : CursorRequest
{
    public const int SearchMaxLength = PagedRequest.MaxSearchLength;

    public string? Search { get; init; }
    public NoticeEntryState? State { get; init; }
    public string? Kind { get; init; }
    public DateTime? FromUtc { get; init; }
    public DateTime? ToUtc { get; init; }

    public override string ToString() => nameof(ListNoticeEntriesRequest);
}

public enum NoticeEntryState
{
    Unread = 1,
    Saved,
}

/// <summary>
/// Una página de Novedades. <c>Missing</c> nombra lo que no se pudo leer, <c>RetentionDays</c> es el plazo vigente y
/// <c>ModuleOff</c> nombra un módulo apagado, solo a quien tiene novedades suyas guardadas.
/// </summary>
public sealed record NoticeEntryListResponse(
    [property: MaxLength(CursorRequest.MaxLimit)] IReadOnlyList<NoticeEntryResponse> Items, string? NextCursor, bool HasMore,
    [property: MaxLength(NotificationListResponse.Limit)] IReadOnlyList<string> Missing, int RetentionDays, string? ModuleOff);

/// <summary>Una novedad. <c>Id</c> es el de la campana. Sin <c>Link</c>, lo que la originó ya no está.</summary>
public sealed record NoticeEntryResponse([property: MaxLength(TextLimits.NotificationId)] string Id, string Kind, string Text,
    string Label, string Subject, DateTime OccurredAtUtc, bool Read, bool Saved, string? Link, DateTime ExpiresAtUtc)
{
    public override string ToString() => nameof(NoticeEntryResponse);
}

public sealed record NoticeEntryRow(Guid Id, string Kind, Guid OriginId, Guid SubjectId, string Label, string SubjectLabel,
    DateTime OccurredAtUtc, DateTime ExpiresAtUtc, bool Read, bool Saved)
{
    public string PublicId => $"{Kind}:{Id:D}";

    public override string ToString() => nameof(NoticeEntryRow);
}

public sealed record NoticeOriginRow(string Kind, Guid OriginId);

/// <summary>Lo que una persona puede ver de un área: sus tipos, sobre estos orígenes.</summary>
public sealed record NoticeHistoryScope(IReadOnlyList<string> Kinds, IReadOnlyCollection<Guid> OriginIds);
