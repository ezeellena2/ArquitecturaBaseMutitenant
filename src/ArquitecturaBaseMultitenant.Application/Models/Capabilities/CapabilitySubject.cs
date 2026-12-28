namespace ArquitecturaBaseMultitenant.Application.Models.Capabilities;

/// <summary>La clase de identidad personal nombrada en una proyección enviada al modelo.</summary>
public enum CapabilitySubjectKind
{
    /// <summary>Una cuenta global registrada (<c>UserId</c>).</summary>
    Account,
    /// <summary>Una membresía o invitación de organización (<c>MemberId</c>), útil cuando aún no tiene cuenta.</summary>
    Member,
}

/// <summary>
/// Una persona o invitación nombrada en el resultado de una capacidad, junto con los textos (nombre, correo) con los que
/// apareció, para poder limpiarlos de las conversaciones guardadas ante una baja o revocación.
/// </summary>
public sealed record CapabilitySubject
{
    public CapabilitySubjectKind Kind { get; }

    public Guid Id { get; }

    /// <summary>Textos no vacíos con los que se nombró a la persona en la proyección (nunca teléfonos).</summary>
    public IReadOnlyList<string> Labels { get; }

    private CapabilitySubject(CapabilitySubjectKind kind, Guid id, IReadOnlyList<string> labels)
    {
        if (id == Guid.Empty) throw new ArgumentException("A subject id is required.", nameof(id));
        Kind = kind;
        Id = id;
        Labels = labels;
    }

    /// <summary>Declara una cuenta nombrada en la proyección junto con los textos usados para referirse a ella.</summary>
    public static CapabilitySubject Account(Guid userId, params string?[] labels) =>
        new(CapabilitySubjectKind.Account, userId, Clean(labels));

    /// <summary>Declara un miembro o invitación nombrada en la proyección (por ejemplo, una invitación sin cuenta aún).</summary>
    public static CapabilitySubject Member(Guid memberId, params string?[] labels) =>
        new(CapabilitySubjectKind.Member, memberId, Clean(labels));

    private static string[] Clean(string?[] labels) =>
        [.. labels.Where(label => !string.IsNullOrWhiteSpace(label))
            .Select(label => label!.Trim())
            .Distinct(StringComparer.Ordinal)];

    public bool Equals(CapabilitySubject? other) =>
        other is not null && Kind == other.Kind && Id == other.Id && Labels.SequenceEqual(other.Labels, StringComparer.Ordinal);

    public override int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(Kind);
        hash.Add(Id);
        foreach (var label in Labels) hash.Add(label, StringComparer.Ordinal);
        return hash.ToHashCode();
    }

    /// <summary>Evita filtrar nombres o correos si la instancia llegara a un registro de diagnóstico.</summary>
    public override string ToString() => nameof(CapabilitySubject);
}
