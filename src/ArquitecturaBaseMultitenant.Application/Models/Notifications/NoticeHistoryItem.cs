namespace ArquitecturaBaseMultitenant.Application.Models.Notifications;

/// <summary>Hecho del productor con dos etiquetas visibles. No incluye motivo, autor, datos de acceso ni contenido.</summary>
public sealed record NoticeHistoryItem(string Kind, Guid UserId, Guid OriginId, Guid SubjectId, Guid OccurrenceId,
    DateTime OccurredAtUtc, string Label, string SubjectLabel)
{
    public override string ToString() => nameof(NoticeHistoryItem);
}
