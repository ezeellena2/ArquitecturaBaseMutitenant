using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Domain.Forms;

/// <summary>Errores de carpetas de formularios y catálogos (E26); sus textos viven en FormsTexts.</summary>
public static class FormFolderErrors
{
    public const string NotFoundCode = "Forms.Folder.NotFound";
    public static readonly Error NotFound = Error.NotFound(NotFoundCode, "We couldn't find the folder.");

    public const string NameTakenCode = "Forms.Folder.NameTaken";
    public static readonly Error NameTaken = NameTakenOn("name");
    /// <summary>El mismo conflicto bajo otro campo: al copiar una plantilla, <c>name</c> es el nombre del formulario.</summary>
    public static Error NameTakenOn(string field) =>
        Field(NameTakenCode, "A folder with this name already exists here.", field, ErrorType.Conflict);

    public const string LimitReachedCode = "Forms.Folder.LimitReached";
    public static readonly Error LimitReached = Error.Conflict(LimitReachedCode, "The organization reached the limit of 500 folders.");

    public const string MaxDepthExceededCode = "Forms.Folder.MaxDepthExceeded";
    public static readonly Error MaxDepthExceeded = Field(MaxDepthExceededCode, "Folders support at most two levels.", "parentFolderId", ErrorType.Conflict);

    public const string HasSubfoldersCode = "Forms.Folder.HasSubfolders";
    public static readonly Error HasSubfolders = Error.Conflict(HasSubfoldersCode, "A folder with subfolders cannot move inside another folder.");

    public const string CannotMoveIntoSelfCode = "Forms.Folder.CannotMoveIntoSelf";
    public static readonly Error CannotMoveIntoSelf = Field(CannotMoveIntoSelfCode, "A folder cannot move inside itself.", "parentFolderId", ErrorType.Conflict);

    public const string SystemProtectedCode = "Forms.Folder.SystemProtected";
    public static readonly Error SystemProtected = Error.Conflict(SystemProtectedCode, "System folders cannot be moved or deleted.");

    public const string SystemDestinationRequiredCode = "Forms.Folder.SystemDestinationRequired";
    public static readonly Error SystemDestinationRequired = Field(SystemDestinationRequiredCode,
        "A copy of a standard template must be saved in its system folder.", "folderId", ErrorType.Conflict);

    public const string IconInvalidCode = "Forms.Folder.IconInvalid";
    public static readonly Error IconInvalid = Field(IconInvalidCode, "The folder icon must be a single emoji.", "icon", ErrorType.Validation);

    public const string InvalidFilterCode = "Forms.Folder.InvalidFilter";
    public static readonly Error InvalidFilter = Field(InvalidFilterCode, "Choose either a folder or withoutFolder, not both.", "folderId", ErrorType.Validation);

    public const string AmbiguousCode = "Forms.Folder.Ambiguous";
    /// <summary>Más de una carpeta coincide con el nombre en el Asistente: vuelve al modelo para pedir precisión.</summary>
    public static readonly Error Ambiguous = Error.Validation(AmbiguousCode, "More than one folder matches.");

    private static ValidationError Field(string code, string description, string field, ErrorType type) =>
        new(code, description, new Dictionary<string, string[]> { [field] = [code] }, type);
}
