using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.AssistantActions;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Api.Modules.Forms;

/// <summary>
/// Guarda las acciones de carpetas con el servicio de la pantalla. El botón entrega una confirmación recuperable.
/// </summary>
internal sealed class FormFolderActionWriter(
    IFormFolderService folders,
    IFormFolderAssignmentService assignments) : IAssistantActionWriter
{
    public IReadOnlyList<string> SaveRoutes { get; } =
    [
        "POST api/organization/forms/folders",
        "PUT api/organization/forms/folders/{id}",
        "PUT api/organization/forms/folders/{id}/parent",
        "PUT api/organization/forms/folders/{id}/forms",
        "PUT api/organization/forms/{id}/folders",
        "PUT api/organization/forms/catalogs/{id}/folders",
    ];

    public async Task<Result<AssistantActionWriteResult>> WriteAsync(object request, CancellationToken ct)
    {
        var result = await ApplyAsync(request, ct);
        if (result.IsFailure || request is CreateFormFolderRequest) return result;
        var receipt = request switch
        {
            UpdateFormFolderRequest update => FormEditReceipts.Saved(FormEditReceipts.Folder, update.FolderId),
            MoveFormFolderRequest move => FormEditReceipts.Saved(FormEditReceipts.Move, move.FolderId),
            UpdateFormFolderFormsRequest forms => FormEditReceipts.Saved(FormEditReceipts.FolderForms, forms.FolderId),
            UpdateAssignedFoldersRequest folders => FormEditReceipts.Saved(
                folders.IsCatalog ? FormEditReceipts.CatalogFolders : FormEditReceipts.FormFolders, folders.TargetId),
            _ => throw new InvalidOperationException("Unknown form folder edit."),
        };
        return AssistantActionWriteResult.FromReceipt(receipt);
    }

    internal async Task<Result<AssistantActionWriteResult>> ApplyAsync(object request, CancellationToken ct) => request switch
    {
        CreateFormFolderRequest create => await CreateAsync(create, ct),
        UpdateFormFolderRequest update => AssistantActionWriteResult.Of(await folders.UpdateAsync(update, ct)),
        MoveFormFolderRequest move => AssistantActionWriteResult.Of(await folders.MoveAsync(move, ct)),
        UpdateFormFolderFormsRequest folderForms => AssistantActionWriteResult.Of(await assignments.UpdateFolderFormsAsync(folderForms, ct)),
        UpdateAssignedFoldersRequest { IsCatalog: true } catalogFolders =>
            AssistantActionWriteResult.Of(await assignments.UpdateCatalogFoldersAsync(catalogFolders, ct)),
        UpdateAssignedFoldersRequest formFolders =>
            AssistantActionWriteResult.Of(await assignments.UpdateFormFoldersAsync(formFolders, ct)),
        _ => throw new InvalidOperationException("Unknown form folder save request."),
    };

    private async Task<Result<AssistantActionWriteResult>> CreateAsync(CreateFormFolderRequest request, CancellationToken ct)
    {
        var created = await folders.CreateAsync(request, ct);
        return created.IsFailure
            ? created.Error
            : AssistantActionWriteResult.FromReceipt(FormFolderWriteReceipts.Created(created.Value));
    }
}
