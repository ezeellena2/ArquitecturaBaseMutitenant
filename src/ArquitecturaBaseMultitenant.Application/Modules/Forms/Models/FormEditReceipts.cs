using ArquitecturaBaseMultitenant.Application.Models.Idempotency;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;

/// <summary>Identifica el efecto confirmado sin reproducir los datos del catálogo ni el contenido de una carpeta.</summary>
public static class FormEditReceipts
{
    public const string Options = "action.catalog.options";
    public const string Folder = "action.folder.edit";
    public const string Move = "action.folder.move";
    public const string FolderForms = "action.folder.forms";
    public const string FormFolders = "action.form.folders";
    public const string CatalogFolders = "action.catalog.folders";

    internal static IReadOnlyList<string> Kinds { get; } = [Options, Folder, Move, FolderForms, FormFolders, CatalogFolders];

    public static IdempotentReplayResponse Saved(string kind, Guid targetId) =>
        IdempotentReplayResponse.Json(kind, targetId, 200, new { saved = true });
}
