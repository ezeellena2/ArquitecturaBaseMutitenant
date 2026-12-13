using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;

public interface IAssistantProposalLookup
{
    Task<Result<StructuredAuthoringProposal>> FindAsync(Guid turnId, Guid proposalId, CancellationToken ct);

    /// <summary>La misma lectura dentro de la UoW de creación, bajo el lock que respeta el reemplazo.</summary>
    Task<Result<StructuredAuthoringProposal>> LockAsync(Guid turnId, Guid proposalId, CancellationToken ct);

    /// <summary>Abre fuera de la UoW la planilla que quedó vinculada al mensaje original.</summary>
    Task<Result<StructuredAuthoringFile>> ReadSpreadsheetAsync(StructuredAuthoringSpreadsheet spreadsheet, CancellationToken ct);
}
