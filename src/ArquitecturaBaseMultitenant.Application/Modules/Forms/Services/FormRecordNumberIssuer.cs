using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

/// <summary>
/// Toma el bloqueo exclusivo de <c>FormDefinitionStates</c> dentro de la transacción de captura y emite el siguiente número correlativo
/// sin tocar el <c>xmin</c> del borrador (E14, §6.7 y T7).
/// </summary>
internal sealed class FormRecordNumberIssuer(IFormRecordRepository records)
{
    public async Task<Result<int>> IssueNextAsync(Guid definitionId, CancellationToken ct)
    {
        var state = await records.LockStateAsync(definitionId, ct);
        if (state is null)
        {
            return FormRecordErrors.InvalidResponse;
        }

        return state.IssueNextNumber();
    }
}
