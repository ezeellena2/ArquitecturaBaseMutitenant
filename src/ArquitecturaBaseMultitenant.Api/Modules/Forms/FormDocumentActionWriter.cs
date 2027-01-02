using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.AssistantActions;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Api.Modules.Forms;

/// <summary>Vuelve a abrir un documento con el servicio de la pantalla. Descartar y registrar se confirman solo ahí.</summary>
internal sealed class FormDocumentActionWriter(IFormDocumentLifecycleService service) : IAssistantActionWriter
{
    public IReadOnlyList<string> SaveRoutes { get; } = ["POST api/organization/forms/documents/{id}/reopen"];

    public async Task<Result<AssistantActionWriteResult>> WriteAsync(object request, CancellationToken ct)
    {
        if (request is not ReopenFormDocumentActionRequest reopen)
            throw new InvalidOperationException("Unknown document save request.");
        var result = await service.ReopenAsync(reopen.DocumentId, reopen.Version, ct);
        return result.IsFailure ? result.Error
            : AssistantActionWriteResult.FromReceipt(FormDocumentReopenReceipts.Saved(reopen.DocumentId));
    }
}
