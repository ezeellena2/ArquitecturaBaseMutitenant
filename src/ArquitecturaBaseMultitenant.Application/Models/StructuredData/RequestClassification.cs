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

/// <summary>Un identificador por cada lista ofrecida. Lo que el destino no admite va vacío.</summary>
public sealed record RequestClassification(string? PriorityId = null, string? ComponentId = null)
{
    public bool Answers(RequestClassificationInput input)
    {
        ArgumentNullException.ThrowIfNull(input);
        return Chosen(input.Priorities, PriorityId) && Chosen(input.Components, ComponentId);
    }

    private static bool Chosen(IReadOnlyList<RequestClassificationOption> options, string? id) =>
        options.Count == 0 ? id is null : options.Any(option => option.Id == id);

    public override string ToString() => nameof(RequestClassification);
}
