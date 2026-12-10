namespace ArquitecturaBaseMultitenant.Application.Models.StructuredData;

/// <summary>El resultado agregado del canal al publicar o consultar una publicación.</summary>
public enum StructuredPublicationState
{
    Published,
    Pending,
    Uncertain,
    Failed,
}

/// <summary>Un problema devuelto al comprobar la estructura contra los límites del canal o al publicar.</summary>
public sealed record StructuredFormIssue(
    Guid? FieldId,
    Guid? TitleId,
    Guid? ChoiceId,
    string Path,
    string Code,
    int? Limit = null,
    int? Length = null,
    string? Reason = null,
    int? Minimum = null);

/// <summary>El resultado puro de comprobar una versión estructurada contra los límites del canal.</summary>
public sealed record StructuredFormCheck(IReadOnlyList<StructuredFormIssue> Issues, int? ComponentCount = null,
    StructuredFormRowsWarning? RowsWarning = null)
{
    public static StructuredFormCheck Valid { get; } = new([]);

    public bool IsValid => Issues.Count == 0;
}

/// <summary>El máximo de un bloque supera la cantidad que puede ofrecer el canal.</summary>
public sealed record StructuredFormRowsWarning(Guid FieldId, int Limit, int Max);

/// <summary>El pedido al canal para publicar una versión sellada bajo una publicación abierta.</summary>
public sealed record StructuredPublicationRequest(Guid PublicationId, StructuredFormVersion Version)
{
    public override string ToString() => nameof(StructuredPublicationRequest);
}

/// <summary>
/// Lo que devuelve el canal al publicar o al verificar una publicación. <see cref="RequiresReview"/> acompaña a
/// <see cref="StructuredPublicationState.Uncertain"/> cuando la verificación automática no puede decidir.
/// </summary>
public sealed record StructuredPublicationResult(
    StructuredPublicationState State,
    bool RequiresReview,
    string? FlowName,
    string? ErrorCode,
    IReadOnlyList<StructuredFormIssue> Issues,
    DateTime? NextCheckAtUtc = null)
{
    public override string ToString() => nameof(StructuredPublicationResult);
}

/// <summary>Una opción de ejemplo en memoria para abrir la vista previa interactiva del canal.</summary>
public sealed record StructuredSampleOption(string Text, string? Detail = null, Guid? ItemId = null)
{
    public override string ToString() => nameof(StructuredSampleOption);
}

/// <summary>Los datos en memoria para construir el enlace temporal de vista previa interactiva.</summary>
public sealed record StructuredPreviewRequest(
    Guid VersionId,
    string Culture,
    IReadOnlyDictionary<Guid, IReadOnlyList<StructuredSampleOption>> Samples,
    StructuredFormVersion? Version = null)
{
    public override string ToString() => nameof(StructuredPreviewRequest);
}

/// <summary>El enlace temporal de vista previa interactiva y su vencimiento UTC.</summary>
public sealed record StructuredPreview(string Url, DateTime ExpiresAtUtc)
{
    public override string ToString() => nameof(StructuredPreview);
}
