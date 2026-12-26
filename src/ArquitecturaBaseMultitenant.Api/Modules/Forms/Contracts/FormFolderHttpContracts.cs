using System.Text.Json.Serialization;

namespace ArquitecturaBaseMultitenant.Api.Modules.Forms.Contracts;

/// <summary>Las carpetas para filtrar o asignar; <c>ids</c>, repetido, trae solo esas (hasta 100 y sin vacíos).</summary>
public sealed record FormFolderOptionsHttpQuery(
    int? Page, int? PageSize, string? Search, string? Scope, bool? RootsOnly, Guid? ExcludeFolderId, IReadOnlyList<Guid>? Ids);

// Los formularios que se pueden tildar en una carpeta van de a una página: una organización puede tener miles.
public sealed record FormFolderFormsHttpQuery(int? Page, int? PageSize, string? Search);

// Una carpeta nueva con los formularios que la persona ya eligió: van en el mismo pedido para que un corte no la deje vacía.
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record CreateFormFolderHttpRequest(
    string? Name, Guid? ParentFolderId, string? Icon, IReadOnlyList<Guid>? FormIds)
{
    public override string ToString() => nameof(CreateFormFolderHttpRequest);
}

// IconSupplied distingue no mandar el ícono, que lo deja como está, de mandarlo vacío, que vuelve al de siempre.
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record UpdateFormFolderHttpRequest
{
    private string? _icon;

    public string? Name { get; init; }

    public string? Icon
    {
        get => _icon;
        init
        {
            _icon = value;
            IconSupplied = true;
        }
    }

    public uint? Version { get; init; }

    [JsonIgnore]
    public bool IconSupplied { get; private set; }

    public override string ToString() => nameof(UpdateFormFolderHttpRequest);
}

// Sin padre queda en el menú como carpeta propia. El ícono puede cambiar en el mismo pedido, con la regla de la edición.
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record MoveFormFolderHttpRequest
{
    private string? _icon;

    public Guid? ParentFolderId { get; init; }

    public string? Icon
    {
        get => _icon;
        init
        {
            _icon = value;
            IconSupplied = true;
        }
    }

    public uint? Version { get; init; }

    [JsonIgnore]
    public bool IconSupplied { get; private set; }

    public override string ToString() => nameof(MoveFormFolderHttpRequest);
}

// Solo lo que entra y lo que sale: una carpeta puede tener más formularios que los que la pantalla llegó a leer.
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record UpdateFormFolderFormsHttpRequest(
    uint? Version, IReadOnlyList<Guid>? AddFormIds, IReadOnlyList<Guid>? RemoveFormIds);

// Las carpetas que quedan en un formulario o catálogo. Revision es la huella de las que vio la persona: si otra las cambió, no las pisa.
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record UpdateAssignedFoldersHttpRequest(string? Revision, IReadOnlyList<Guid>? FolderIds);
