using ArquitecturaBaseMultitenant.Api.Mcp;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Api.Modules.Forms;

/// <summary>
/// Guarda por MCP los cambios de carpetas con los mismos servicios que la pantalla: las reglas y los permisos no se repiten acá.
/// </summary>
internal sealed class FormFolderMcpWriter(
    IFormFolderService folders,
    IFormFolderAssignmentService assignments) : IMcpActionWriter
{
    public IReadOnlyList<string> SaveRoutes { get; } =
    [
        "POST api/organization/forms/folders",
        "PUT api/organization/forms/folders/{id}",
        "PUT api/organization/forms/folders/{id}/parent",
        "DELETE api/organization/forms/folders/{id}",
        "PUT api/organization/forms/folders/{id}/forms",
        "PUT api/organization/forms/{id}/folders",
        "PUT api/organization/forms/catalogs/{id}/folders",
    ];

    public async Task<Result<McpActionWriteResult>> WriteAsync(object request, CancellationToken ct) => request switch
    {
        CreateFormFolderRequest create => await CreateAsync(create, ct),
        UpdateFormFolderRequest update => McpActionWriteResult.Of(await folders.UpdateAsync(update, ct)),
        MoveFormFolderRequest move => McpActionWriteResult.Of(await folders.MoveAsync(move, ct)),
        DeleteFormFolderRequest remove => await RemoveAsync(remove, ct),
        UpdateFormFolderFormsRequest folderForms => McpActionWriteResult.Of(await assignments.UpdateFolderFormsAsync(folderForms, ct)),
        UpdateAssignedFoldersRequest { IsCatalog: true } catalogFolders =>
            McpActionWriteResult.Of(await assignments.UpdateCatalogFoldersAsync(catalogFolders, ct)),
        UpdateAssignedFoldersRequest formFolders =>
            McpActionWriteResult.Of(await assignments.UpdateFormFoldersAsync(formFolders, ct)),
        _ => throw new InvalidOperationException("Unknown form folder save request."),
    };

    private async Task<Result<McpActionWriteResult>> CreateAsync(CreateFormFolderRequest request, CancellationToken ct)
    {
        var created = await folders.CreateAsync(request, ct);
        return created.IsFailure
            ? created.Error
            : McpActionWriteResult.FromReceipt(FormFolderWriteReceipts.Created(created.Value));
    }

    private async Task<Result<McpActionWriteResult>> RemoveAsync(DeleteFormFolderRequest request, CancellationToken ct)
    {
        var deleted = await folders.DeleteAsync(request, ct);
        return deleted.IsFailure ? deleted.Error : new McpActionWriteResult(new { removed = true });
    }
}
