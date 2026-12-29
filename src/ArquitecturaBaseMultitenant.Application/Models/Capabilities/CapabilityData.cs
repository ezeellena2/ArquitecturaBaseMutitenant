using System.Runtime.CompilerServices;
using System.Text.Json.Serialization;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Capabilities;
using ArquitecturaBaseMultitenant.Application.Models.Home;
using ArquitecturaBaseMultitenant.Domain.Capabilities;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Models.Capabilities;

/// <summary>
/// Lo que devuelve una lectura del catálogo: un dato tipado por capacidad, que cada canal serializa a su manera (el turno del
/// Asistente, el resultado del MCP). Nunca lleva más de lo que la pantalla equivalente muestra a quien llama.
/// </summary>
public abstract record CapabilityData
{
    /// <summary>Respuesta de las herramientas cuando el pedido requiere elegir una empresa.</summary>
    public const string CompanyRequired = "Capability.CompanyRequired";

    /// <summary>Una proyección acotada para el modelo. El MCP serializa el resultado previsto para su credencial.</summary>
    [JsonIgnore]
    public CapabilityAssistantProjection? AssistantProjection { get; init; }
}

/// <summary>Vuelve a consultar la misma página y versión durante el turno. La comparación pertenece al área.</summary>
internal sealed class CapabilityReadCheck(ReadCapability capability, CapabilityArguments arguments, Func<CapabilityData, bool> matches,
    Func<IEnumerable<IReadCapabilitySource>, CapabilityArguments, CancellationToken, Task<Result<CapabilityData>>> reload)
{
    internal ReadCapability Capability { get; } = capability;
    internal System.Text.Json.JsonElement Arguments { get; } = arguments.Json.Clone();
    internal bool Matches(CapabilityData current) => matches(current);

    internal Task<Result<CapabilityData>> ReloadAsync(IEnumerable<IReadCapabilitySource> sources, CapabilityArguments parsed,
        CancellationToken ct) => reload(sources, parsed, ct);

    // El área fija su tipo sin retener la instancia del alcance anterior. Una fuente ausente, sustituida o ambigua no sirve.
    internal static CapabilityReadCheck For<TSource>(ReadCapability capability, CapabilityArguments arguments,
        Func<CapabilityData, bool> matches) where TSource : class, IReadCapabilitySource =>
        new(capability, arguments, matches, async (sources, parsed, ct) =>
        {
            var candidates = sources.Where(source => source.Capabilities.Any(read =>
                read.Key == capability.Key && read.Version == capability.Version)).Take(2).ToArray();
            if (candidates is not [TSource current]) return CapabilityErrors.NotAvailable;
            return await current.ExecuteAsync(capability, parsed, ct);
        });
}

/// <summary>Lo que una lectura permite copiar al turno y las cuentas o miembros que quedan asociados al mensaje.</summary>
public sealed record CapabilityAssistantProjection
{
    public CapabilityAssistantProjection(object data, IReadOnlyList<Guid> subjectUserIds)
    {
        ArgumentNullException.ThrowIfNull(data);
        ArgumentNullException.ThrowIfNull(subjectUserIds);
        Data = data;
        SubjectUserIds = subjectUserIds;
        Subjects = [];
    }

    [OverloadResolutionPriority(1)]
    public CapabilityAssistantProjection(object data, IReadOnlyList<CapabilitySubject> subjects)
    {
        ArgumentNullException.ThrowIfNull(data);
        ArgumentNullException.ThrowIfNull(subjects);
        Data = data;
        Subjects = subjects;
        SubjectUserIds = [.. subjects.Where(subject => subject.Kind == CapabilitySubjectKind.Account)
            .Select(subject => subject.Id).Distinct()];
    }

    public object Data { get; init; }

    /// <summary>Opciones que el canal puede presentar para concretar la consulta. Nunca prueban permiso al seleccionarlas.</summary>
    public IReadOnlyList<CapabilityCompanyChoice> Choices { get; init; } = [];

    /// <summary>Solo para revalidar las filas entregadas durante el turno. Sin textos ni datos de presentación.</summary>
    [JsonIgnore]
    internal IReadOnlyList<PendingItem> PendingItems { get; init; } = [];

    /// <summary>Comparación de filas y totales que dependen del destinatario. No se guarda ni se envía al modelo.</summary>
    [JsonIgnore]
    internal CapabilityReadCheck? Recheck { get; init; }

    public IReadOnlyList<Guid> SubjectUserIds { get; init; }

    public IReadOnlyList<CapabilitySubject> Subjects { get; init; }

    /// <summary>Identificadores de miembros o invitaciones nombradas en la proyección.</summary>
    public IReadOnlyList<Guid> SubjectMemberIds =>
        [.. Subjects.Where(subject => subject.Kind == CapabilitySubjectKind.Member)
            .Select(subject => subject.Id).Distinct()];

    /// <summary>Textos con los que se nombró a cada persona o invitación en la proyección.</summary>
    public IReadOnlyList<string> SubjectLabels =>
        [.. Subjects.SelectMany(subject => subject.Labels).Distinct(StringComparer.Ordinal)];

    public override string ToString() => nameof(CapabilityAssistantProjection);
}
