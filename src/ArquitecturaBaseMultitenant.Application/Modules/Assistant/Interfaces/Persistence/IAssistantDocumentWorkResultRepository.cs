namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Persistence;

/// <summary>Resultados validados por operación y organización. Una propuesta usa un propósito de cifrado distinto al de lectura.</summary>
public interface IAssistantDocumentWorkResultRepository
{
    Task<string?> FindAsync(Guid operationId, DateTime nowUtc, CancellationToken ct, string? proposalKey = null);
    void Add(Guid operationId, string validatedResult, DateTime nowUtc, string? proposalKey = null);
}
