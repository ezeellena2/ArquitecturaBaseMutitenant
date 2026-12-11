namespace ArquitecturaBaseMultitenant.Application.Models.Files;

/// <summary>Archivo, recurso que lo vincula y padre de ese recurso cuando la ruta lo identifica.</summary>
public readonly record struct StoredFileReadTarget(Guid FileId, Guid ResourceId, Guid? ParentId = null)
{
    /// <summary>Restringe la entrega al recurso propio del actor, según la política del módulo.</summary>
    public bool OwnResourceOnly { get; init; }
}

public enum StoredFileVariant { Content, Thumbnail }

public enum StoredFileDelivery { Attachment, Inline, InlineWithRanges }
