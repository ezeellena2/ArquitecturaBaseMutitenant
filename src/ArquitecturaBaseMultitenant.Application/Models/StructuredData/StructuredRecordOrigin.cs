namespace ArquitecturaBaseMultitenant.Application.Models.StructuredData;

/// <summary>La bandeja de la conversación de la que salió una respuesta: la de los clientes o la del equipo (E15, precisión 10).</summary>
public enum StructuredConversationInbox
{
    Customers,
    Internal,
}

/// <summary>
/// De dónde vino una respuesta (E15, B7 y 267): la cuenta que mandó el formulario (<c>null</c> si se borró) y cuándo, y la
/// conversación con su bandeja, que vienen solo si quien mira tiene el permiso de esa bandeja.
/// </summary>
public sealed record StructuredRecordOrigin(
    Guid? SentByUserId,
    DateTime SentAtUtc,
    Guid? ConversationId,
    StructuredConversationInbox? ConversationInbox)
{
    public DateTime? LocationRequested { get; init; }
    public DateTime? LocationReceived { get; init; }
    public DateTime? LocationSkipped { get; init; }
    public bool ByAssistant { get; init; }
    public string? AssistantName { get; init; }
    public IReadOnlyList<StructuredProposedValue> Proposed { get; init; } = [];

    public override string ToString() => nameof(StructuredRecordOrigin);
}
