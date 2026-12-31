using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.AssistantActions;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Api.Modules.Forms;

/// <summary>Guarda las opciones editables por botón y devuelve solo el comprobante del catálogo.</summary>
internal sealed class FormCatalogActionWriter(IFormCatalogService service) : IAssistantActionWriter
{
    public IReadOnlyList<string> SaveRoutes { get; } = ["PUT api/organization/forms/catalogs/{id}"];

    public async Task<Result<AssistantActionWriteResult>> WriteAsync(object request, CancellationToken ct)
    {
        if (request is not UpdateFormCatalogRequest update)
            throw new InvalidOperationException("Unknown catalog edit.");
        var result = await service.UpdateAsync(update, ct);
        return result.IsFailure ? result.Error
            : AssistantActionWriteResult.FromReceipt(FormEditReceipts.Saved(FormEditReceipts.Options, update.CatalogId));
    }
}
