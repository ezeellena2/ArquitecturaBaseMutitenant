using System.Text.Json.Serialization;

namespace ArquitecturaBaseMultitenant.Application.Models.StructuredData;

/// <summary>Entrada de lectura. Sólo el contenido preparado y las definiciones que el servicio ya autorizó.</summary>
public sealed record StructuredDocumentInput(StructuredDocumentContent Content, IReadOnlyList<StructuredDocumentCandidate> Candidates)
{
    /// <summary>Identidad durable y alcance técnico del trabajo. Se usan para presupuesto y reintentos, nunca para el pedido al proveedor.</summary>
    public Guid OperationId { get; init; }
    public Guid ChannelId { get; init; }
    public Guid DocumentId { get; init; }
    /// <summary>El dueño vuelve a comprobar el trabajo justo antes del efecto y registra si llegó a intentarlo.</summary>
    public Func<CancellationToken, Task<bool>>? BeforeProviderAttempt { get; init; }

    public override string ToString() => nameof(StructuredDocumentInput);
}

public abstract record StructuredDocumentContent
{
    public sealed override string ToString() => nameof(StructuredDocumentContent);
}

/// <summary>Archivo ya admitido por el extractor. El llamador abre y dispone el stream.</summary>
public sealed record StructuredDocumentBinary(string MediaType, Stream Content) : StructuredDocumentContent;

public sealed record StructuredDocumentText(string Text) : StructuredDocumentContent;

public sealed record StructuredDocumentTable(IReadOnlyList<string> Headers, IReadOnlyList<StructuredDocumentTableRow> Rows) : StructuredDocumentContent;

public sealed record StructuredDocumentTableRow(int SourceRow, IReadOnlyList<string?> Cells)
{
    public override string ToString() => nameof(StructuredDocumentTableRow);
}

public sealed record StructuredDocumentCandidate(Guid DefinitionId, Guid VersionId, string Name, string Recognition,
    IReadOnlyList<StructuredDocumentQuestion> Questions)
{
    public override string ToString() => nameof(StructuredDocumentCandidate);
}

public sealed record StructuredDocumentQuestion(Guid FieldId, StructuredQuestionType Type, string Label, string Data)
{
    public override string ToString() => nameof(StructuredDocumentQuestion);
}

public sealed record StructuredDocumentClassification(IReadOnlyList<Guid> DefinitionIds, string ReadText, string? Topic)
{
    public IReadOnlyList<StructuredDocumentSearchValue> SearchValues { get; init; } = [];
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyDictionary<Guid, Guid>? ChoiceVersions { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public StructuredDocumentOfferExplanation? OfferExplanation { get; init; }
    public override string ToString() => nameof(StructuredDocumentClassification);
}

public enum StructuredDocumentSearchKind { Amount, TaxId, Operation }

public sealed record StructuredDocumentSearchValue(StructuredDocumentSearchKind Kind, string Value)
{
    public override string ToString() => nameof(StructuredDocumentSearchValue);
}

public sealed record StructuredDocumentExtraction(IReadOnlyList<StructuredDocumentProposedValue> Values)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Explanation { get; init; }
    public override string ToString() => nameof(StructuredDocumentExtraction);
}

public sealed record StructuredDocumentSheetMap(Guid? DefinitionId, IReadOnlyList<StructuredDocumentColumn> Columns);

public sealed record StructuredDocumentColumn(Guid FieldId, int ColumnIndex);

/// <summary>Un valor sin confirmar. Nombre de banco leído por separado para el contraste local de O45.</summary>
public sealed record StructuredDocumentProposedValue(StructuredCapturedValue Value, string? BankName = null)
{
    public override string ToString() => nameof(StructuredDocumentProposedValue);
}
