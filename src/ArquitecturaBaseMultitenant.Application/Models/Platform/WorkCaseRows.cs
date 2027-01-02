namespace ArquitecturaBaseMultitenant.Application.Models.Platform;

/// <summary>Un caso tal como lo ve su fuente. Nunca trae un nombre, un teléfono ni un texto de la organización.</summary>
public sealed record WorkCaseRow(Guid Id, string FunctionKey, WorkState State, DateTime SinceUtc);

/// <summary>Un pedido con problemas, con la clase de problema que informa la base.</summary>
public sealed record QueuedWorkCaseRow(Guid Id, string FunctionKey, string Kind, DateTime SinceUtc, DateTime InsertedAtUtc,
    DateTime? PublishedAtUtc, DateTime? ChangedAtUtc);

/// <summary>Un paso de la historia. El texto sale de los recursos de la función, con <paramref name="Key"/>.</summary>
public sealed record WorkCaseStepRow(DateTime AtUtc, string Key);

public sealed record WorkCaseEvidenceRow(WorkCaseRow Case, WorkCaseSummaryResponse? Summary, IReadOnlyList<WorkCaseStepRow> History)
{
    public IReadOnlyList<WorkCasePartStatus> Parts { get; init; } = [];
    public bool HasMoreParts { get; init; }
}

/// <summary>Los archivos de un lote que se pueden volver a pedir, y cuántos quedan afuera por qué.</summary>
public sealed record FileBatchRow(IReadOnlyList<Guid> Recoverable, int InUse, int Busy);

public sealed record WorkScopeOpeningRow(Guid EventId, Guid OperatorId, Guid? TenantId, DateTime OpenedAtUtc);
