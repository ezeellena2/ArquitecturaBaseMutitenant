namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;

/// <summary>
/// En el bloqueo del chat de entrada, confirmar la marca única por mensaje, el borrador y el trabajo de salida juntos.
/// La cola solo recibe chat y mensaje. Al borrar la cuenta elimina también los borradores y sus trabajos pendientes.
/// </summary>
internal interface IHelpdeskChatRepository
{
    Task<bool> SeenAsync(Guid chatId, Guid messageId, CancellationToken ct);
    // Orientación sin identidad. No consulta, crea ni reemplaza un borrador. Se descarta al perder la ventana.
    void StageVerification(Guid chatId, Guid messageId);
    Task<bool> IsVerificationAsync(Guid chatId, Guid messageId, CancellationToken ct);
    Task<bool> CompletedAsync(Guid chatId, Guid draftId, CancellationToken ct);
    Task<HelpdeskChatCheckpoint?> ReadAsync(Guid chatId, CancellationToken ct);
    void Stage(Guid chatId, Guid? userId, Guid messageId, string protectedDraft, DateTime expiresAtUtc);
}

internal sealed record HelpdeskChatCheckpoint(Guid MessageId, string ProtectedDraft)
{
    public override string ToString() => nameof(HelpdeskChatCheckpoint);
}
