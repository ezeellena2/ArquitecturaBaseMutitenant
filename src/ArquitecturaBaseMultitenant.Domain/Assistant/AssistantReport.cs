using ArquitecturaBaseMultitenant.Domain.Common;

namespace ArquitecturaBaseMultitenant.Domain.Assistant;

/// <summary>
/// El reporte de un turno (ADR 0074, pilar 2): el dataset con su versión, la consulta estructurada en JSON y las personas que
/// proyectó al crearse. Va con el mensaje del asistente, privado y con RLS, y se borra con él. Nunca guarda filas ni nombres:
/// la tarjeta y la descarga vuelven a ejecutar la consulta con los permisos de ese momento. Uno por mensaje.
/// </summary>
public sealed class AssistantReport : Entity, IAssistantMessageItem
{
    public const int DatasetLength = 80;

    private AssistantReport() { }
    private AssistantReport(Guid id) : base(id) { }

    public Guid TenantId { get; private set; }
    public Guid ConversationId { get; private set; }
    public Guid MessageId { get; private set; }
    public Guid OwnerUserId { get; private set; }
    /// <summary>La clave del dataset sin versión, como <c>members</c>.</summary>
    public string Dataset { get; private set; } = string.Empty;
    public int DatasetVersion { get; private set; }
    /// <summary>JSON: la consulta estructurada (filtros, agrupaciones, métricas y orden); nunca filas ni nombres.</summary>
    public string Query { get; private set; } = "{}";
    /// <summary>Las personas que proyectó la dimensión sujeto al crearse: si una se da de baja, el reporte deja de mostrarse.</summary>
    public Guid[] SubjectUserIds { get; private set; } = [];
    public DateTime CreatedAtUtc { get; private set; }

    public static AssistantReport Create(Guid id, Guid conversationId, Guid messageId, Guid ownerUserId, string dataset, int datasetVersion,
        string query, IReadOnlyCollection<Guid> subjectUserIds, DateTime nowUtc)
    {
        if (id == Guid.Empty) throw new ArgumentException("A report id is required.", nameof(id));
        if (conversationId == Guid.Empty) throw new ArgumentException("A conversation is required.", nameof(conversationId));
        if (messageId == Guid.Empty) throw new ArgumentException("A message is required.", nameof(messageId));
        if (ownerUserId == Guid.Empty) throw new ArgumentException("An owner is required.", nameof(ownerUserId));
        ArgumentException.ThrowIfNullOrWhiteSpace(dataset);
        if (dataset.Length > DatasetLength) throw new ArgumentException("The dataset key is too long.", nameof(dataset));
        ArgumentOutOfRangeException.ThrowIfLessThan(datasetVersion, 1);
        ArgumentException.ThrowIfNullOrWhiteSpace(query);
        ArgumentNullException.ThrowIfNull(subjectUserIds);
        if (nowUtc.Kind != DateTimeKind.Utc) throw new ArgumentException("UTC is required.", nameof(nowUtc));
        return new AssistantReport(id)
        {
            ConversationId = conversationId,
            MessageId = messageId,
            OwnerUserId = ownerUserId,
            Dataset = dataset,
            DatasetVersion = datasetVersion,
            Query = query,
            SubjectUserIds = [.. subjectUserIds.Where(subject => subject != Guid.Empty).Distinct().Order()],
            CreatedAtUtc = nowUtc,
        };
    }
}
