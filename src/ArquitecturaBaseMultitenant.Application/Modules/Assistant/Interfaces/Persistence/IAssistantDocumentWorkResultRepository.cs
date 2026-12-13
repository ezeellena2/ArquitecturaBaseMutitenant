namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Persistence;

/// <summary>La copia privada del resultado validado, acotada a la organización y a la operación de lectura.</summary>
public interface IAssistantDocumentWorkResultRepository
{
    Task<string?> FindAsync(Guid operationId, DateTime nowUtc, CancellationToken ct);
    void Add(Guid operationId, string validatedResult, DateTime nowUtc);
}
