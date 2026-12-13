using ArquitecturaBaseMultitenant.Application.Models.StructuredData;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;

public interface IStructuredDocumentConversation
{
    /// <summary>Prepara una respuesta del asistente dentro de la transacción y toma primero el lock del chat.</summary>
    Task<IStructuredDocumentReply?> LockReplyAsync(StructuredDocumentOrigin origin, CancellationToken ct) =>
        Task.FromResult<IStructuredDocumentReply?>(null);
}

public interface IStructuredDocumentReply
{
    Task SendAsync(StructuredDocumentMessage message, CancellationToken ct);
}

public interface IStructuredDocumentChoiceSink
{
    /// <summary>Resuelve una opción sellada dentro de la transacción de la entrada al chat.</summary>
    Task ChooseAsync(StructuredDocumentSelection selection, CancellationToken ct) => Task.CompletedTask;
}
