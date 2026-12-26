using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Serialization;
using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Models.Idempotency;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;

/// <summary>Destino al abrir un formulario desde el menú de carpetas según el permiso efectivo (CM5).</summary>
[JsonConverter(typeof(JsonStringEnumConverter<FormFolderOpenTarget>))]
public enum FormFolderOpenTarget
{
    Records,
    Approvals,
    Entry,
    Design,
}

// Una carpeta en una fila de los listados. Lleva el nombre de la que la contiene para leerse «Ventas / Mayoristas».
public sealed record FormFolderBadge(Guid Id, string Name, string Icon, string? ParentName = null)
{
    public override string ToString() => nameof(FormFolderBadge);
}

// Las carpetas de primer nivel, y si esa persona las administra: de eso depende que vea «Nueva carpeta».
public sealed record FormFolderMenuResponse(bool CanManageFolders, IReadOnlyList<FormFolderMenuRootItem> Folders)
{
    public override string ToString() => nameof(FormFolderMenuResponse);
}

// Una carpeta del menú. Lo que tiene adentro se pide recién al abrirla.
public sealed record FormFolderMenuRootItem(Guid Id, string Name, string Icon, string? SystemKey, uint Version)
{
    public override string ToString() => nameof(FormFolderMenuRootItem);
}

// Lo que se ve al abrir una carpeta: los primeros formularios y el total. El resto está en el listado filtrado.
public sealed record FormFolderPanelResponse(Guid Id, string Name, string Icon, string? SystemKey, uint Version,
    bool CanManage, int? CatalogCount, IReadOnlyList<FormFolderMenuFormItem> Forms, int TotalFormCount, bool HasMoreForms,
    IReadOnlyList<FormFolderPanelSubfolderItem> Subfolders)
{
    public override string ToString() => nameof(FormFolderPanelResponse);
}

// Una subcarpeta dentro del panel, con el mismo corte que la que la contiene.
public sealed record FormFolderPanelSubfolderItem(Guid Id, string Name, string Icon, string? SystemKey, uint Version,
    IReadOnlyList<FormFolderMenuFormItem> Forms, int TotalFormCount, bool HasMoreForms)
{
    public override string ToString() => nameof(FormFolderPanelSubfolderItem);
}

// Un formulario en el panel, con la pantalla que le sirve a esa persona: el permiso lo decide el servidor y no la app.
public sealed record FormFolderMenuFormItem(Guid Id, string Name, FormFolderOpenTarget OpenTarget, bool CanAddRecord)
{
    public override string ToString() => nameof(FormFolderMenuFormItem);
}

// Una carpeta para filtrar o elegir como destino. No dice cuántos formularios tiene: quien solo administra catálogos no los ve.
public sealed record FormFolderOptionRow(Guid Id, Guid? ParentFolderId, string? ParentName, string Name, string Icon, string? SystemKey)
{
    public override string ToString() => nameof(FormFolderOptionRow);
}

// Los recuentos que se leen antes de borrar y qué se puede hacer con la carpeta.
public sealed record FormFolderDetailResponse(Guid Id, Guid? ParentFolderId, string? ParentName, string Name, string Icon,
    string? SystemKey, uint Version, int SubfolderCount, int FormCount, int CatalogCount, int DirectFormCount,
    int DirectCatalogCount, bool CanMove, bool CanDelete)
{
    public override string ToString() => nameof(FormFolderDetailResponse);
}

// La carpeta recién creada con su versión, para abrirla o tildarla sin volver a leer.
public sealed record FormFolderCreatedResponse(Guid Id, Guid? ParentFolderId, string Name, string Icon, string? SystemKey, uint Version)
{
    public override string ToString() => nameof(FormFolderCreatedResponse);
}

// Un formulario para tildar en una carpeta. Distingue los borradores, que se guardan pero no salen en el menú hasta publicarlos.
public sealed record FormFolderFormOptionRow(Guid Id, string Name, FormStatus Status, bool Assigned)
{
    public override string ToString() => nameof(FormFolderFormOptionRow);
}

/// <summary>
/// Las carpetas de un formulario o catálogo. <c>Revision</c> es la que manda la pantalla y <c>Version</c>, el mismo conjunto
/// como número, la que piden las acciones del Asistente y MCP: las dos salen de las carpetas, nunca del diseño.
/// </summary>
public sealed record FormAssignedFoldersResponse(string Revision, IReadOnlyList<Guid> FolderIds, uint Version)
{
    public static FormAssignedFoldersResponse Of(IReadOnlyCollection<Guid> folderIds)
    {
        Guid[] ordered = [.. folderIds.Distinct().Order()];
        return new(FormFolderMembershipRevision.Compute(ordered), ordered, FormFolderMembershipRevision.ToVersion(ordered));
    }

    public override string ToString() => nameof(FormAssignedFoldersResponse);
}

/// <summary>Dónde se abre un formulario (E26): una fila por cada carpeta en la que aparece para esa persona.</summary>
public sealed record FormFolderFormPlace(Guid FormId, string FormName, Guid FolderId, string FolderName, Guid? ParentFolderId,
    string? ParentFolderName, FormFolderOpenTarget OpenTarget, bool CanAddRecord)
{
    public override string ToString() => nameof(FormFolderFormPlace);
}

// El destino fijo de una plantilla estándar. Sin FolderId, esa carpeta todavía no existe y se crea al usarla.
public sealed record FormTemplateSystemFolderResponse(string SystemKey, Guid? FolderId, string Name, string Icon)
{
    public override string ToString() => nameof(FormTemplateSystemFolderResponse);
}

/// <summary>Las carpetas para un selector. <c>Scope</c> dice de qué listado es, así ofrece solo las que ahí pueden traer algo.</summary>
public sealed record ListFormFolderOptionsRequest : PagedRequest
{
    public string? Scope { get; init; }
    public bool RootsOnly { get; init; }
    public Guid? ExcludeFolderId { get; init; }

    /// <summary>Hasta <see cref="FormFolderLimits.MaxOptionIds"/>: las ya elegidas, estén o no en la página del selector.</summary>
    public IReadOnlyList<Guid>? Ids { get; init; }
}

/// <summary>Busca por nombre los formularios que la persona puede abrir desde las carpetas (Asistente y MCP).</summary>
public sealed record SearchFormFolderMenuFormsRequest : PagedRequest
{
    /// <summary>Una carpeta raíz limita la búsqueda a ella y a sus subcarpetas.</summary>
    public Guid? FolderId { get; init; }
}

/// <summary>Los formularios que se pueden sumar a una carpeta o sacar de ella, con los que ya tiene marcados.</summary>
public sealed record ListFormFolderFormsRequest : PagedRequest
{
    public Guid FolderId { get; init; }
}

/// <summary>El alta de una carpeta, la misma para la pantalla, el Asistente y MCP.</summary>
public sealed record CreateFormFolderRequest(string? Name, Guid? ParentFolderId, string? Icon, IReadOnlyList<Guid>? FormIds)
{
    public override string ToString() => nameof(CreateFormFolderRequest);
}

/// <summary>Cambia el nombre o el ícono. <c>ReplaceIcon</c> separa no tocar el ícono de volver al de siempre.</summary>
public sealed record UpdateFormFolderRequest(Guid FolderId, string? Name, string? Icon, bool ReplaceIcon, uint? Version)
{
    public override string ToString() => nameof(UpdateFormFolderRequest);
}

/// <summary>Cambia de lugar, y de ícono si viene. Sin padre pasa al primer nivel.</summary>
public sealed record MoveFormFolderRequest(Guid FolderId, Guid? ParentFolderId, string? Icon, bool ReplaceIcon, uint? Version)
{
    public override string ToString() => nameof(MoveFormFolderRequest);
}

/// <summary>Lleva la versión que vio la persona: si la carpeta cambió, los recuentos que leyó antes de confirmar ya no valen.</summary>
public sealed record DeleteFormFolderRequest(Guid FolderId, uint? Version);

/// <summary>Lo que entra y lo que sale de una carpeta, sin mandar todo lo que tiene.</summary>
public sealed record UpdateFormFolderFormsRequest(Guid FolderId, uint? Version, IReadOnlyList<Guid>? AddFormIds, IReadOnlyList<Guid>? RemoveFormIds);

/// <summary>
/// Las carpetas que quedan en un formulario o catálogo. <c>IsCatalog</c> solo le dice al escritor de MCP cuál de las dos rutas es.
/// </summary>
public sealed record UpdateAssignedFoldersRequest(Guid TargetId, string? Revision, IReadOnlyList<Guid>? FolderIds)
{
    [JsonIgnore]
    public bool IsCatalog { get; init; }
}

/// <summary>Recibo técnico de alta idempotente de carpetas vía MCP (E26, B6).</summary>
public static class FormFolderWriteReceipts
{
    public const string ReferenceKind = "mcp.form-folder";

    public static IdempotentReplayResponse Created(FormFolderCreatedResponse folder)
    {
        ArgumentNullException.ThrowIfNull(folder);
        return IdempotentReplayResponse.Json(ReferenceKind, folder.Id, 201, folder, $"/api/organization/forms/folders/{folder.Id:D}");
    }
}

/// <summary>Token determinístico del conjunto de carpetas de un elemento (evita 409 falsos con T7 y editores).</summary>
public static class FormFolderMembershipRevision
{
    public static string Compute(IEnumerable<Guid> folderIds)
    {
        ArgumentNullException.ThrowIfNull(folderIds);
        var ordered = folderIds.Distinct().Order().Select(id => id.ToString("D"));
        var payload = string.Join(',', ordered);
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(payload));
        return Convert.ToBase64String(hash).TrimEnd('=').Replace('+', '-').Replace('/', '_');
    }

    /// <summary>Versión numérica derivada de la pertenencia a carpetas para propuestas del Asistente y MCP sin alterar el xmin del diseño.</summary>
    public static uint ToVersion(IEnumerable<Guid> folderIds)
    {
        var revision = Compute(folderIds);
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(revision));
        return BinaryPrimitives.ReadUInt32LittleEndian(hash);
    }
}
