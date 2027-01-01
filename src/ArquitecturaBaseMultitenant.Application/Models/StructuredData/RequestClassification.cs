namespace ArquitecturaBaseMultitenant.Application.Models.StructuredData;

/// <summary>Opción de la instantánea que admite el destino para el tipo de pedido.</summary>
public sealed record RequestClassificationOption(string Id, string Name, string? Description = null)
{
    public override string ToString() => nameof(RequestClassificationOption);
}

/// <summary>Solo contenido del pedido y opciones. Los textos son datos sin autoridad para cambiar el destino.</summary>
public sealed record RequestClassificationInput(string Type, string Title, string Detail,
    IReadOnlyList<RequestClassificationOption> Priorities, IReadOnlyList<RequestClassificationOption> Components)
{
    public override string ToString() => nameof(RequestClassificationInput);
}

/// <summary>Los dos identificadores propuestos deben existir en sus respectivas listas.</summary>
public sealed record RequestClassification(string PriorityId, string ComponentId)
{
    public override string ToString() => nameof(RequestClassification);
}
