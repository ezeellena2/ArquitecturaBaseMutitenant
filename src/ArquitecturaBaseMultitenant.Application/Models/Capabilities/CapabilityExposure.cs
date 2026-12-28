using System.Text.Json.Serialization;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Application.Models.Capabilities;

/// <summary>La clase de exposición que fija por qué canales nace habilitada una capacidad del catálogo.</summary>
public enum CapabilityExposureKind
{
    /// <summary>Dato o acción de la organización: sale en Asistente, WhatsApp del empleado y MCP.</summary>
    [JsonStringEnumMemberName("organization")] Organization,
    /// <summary>Dato o acción propia de la persona: nunca sale por MCP y solo por WhatsApp en acceso Empresa.</summary>
    [JsonStringEnumMemberName("person")] Person,
    /// <summary>Dato o acción de Plataforma que puede nombrar personas: nace cerrado fuera de la web.</summary>
    [JsonStringEnumMemberName("platform")] Platform,
    /// <summary>Consulta de Plataforma sin personas nombradas: habilitable para operadores fuera de la web.</summary>
    [JsonStringEnumMemberName("platformWithoutPeople")] PlatformWithoutPeople,
}

/// <summary>Un canal retirado explícitamente de una capacidad, junto con el motivo visible en el catálogo.</summary>
public sealed record CapabilityChannelExclusion(CapabilityChannel Channel, string Reason);

/// <summary>
/// Por qué canales se ofrece y ejecuta una lectura, un reporte o una acción del catálogo. Todo parte de uno de los cuatro
/// presets cerrados y puede retirar canales con <see cref="Without"/> indicando el motivo.
/// </summary>
public sealed record CapabilityExposure
{
    private const string PersonMcpReason = "Una credencial MCP es un sistema, no una persona.";
    private const string PersonalWhatsAppReason = "El WhatsApp de una organización no accede a la cuenta personal.";
    private const string PlatformWebOnlyReason = "Lo de Plataforma que nombra personas queda solo en la web.";

    /// <summary>Dato o acción de la organización: disponible en Asistente, WhatsApp del empleado y MCP.</summary>
    public static readonly CapabilityExposure Organization = new(CapabilityExposureKind.Organization, []);

    /// <summary>Dato o acción de la persona que consulta: nunca sale por MCP.</summary>
    public static readonly CapabilityExposure Person = new(CapabilityExposureKind.Person, []);

    /// <summary>Dato o acción de Plataforma: cerrado fuera de la web por defecto.</summary>
    public static readonly CapabilityExposure Platform = new(CapabilityExposureKind.Platform, []);

    /// <summary>Consulta de Plataforma que no nombra personas: apta para canales del operador fuera de la web.</summary>
    public static readonly CapabilityExposure PlatformWithoutPeople = new(CapabilityExposureKind.PlatformWithoutPeople, []);

    public CapabilityExposureKind Kind { get; }

    public IReadOnlyList<CapabilityChannelExclusion> Exclusions { get; }

    private CapabilityExposure(CapabilityExposureKind kind, IReadOnlyList<CapabilityChannelExclusion> exclusions)
    {
        Kind = kind;
        Exclusions = exclusions;
    }

    /// <summary>Retira un canal adicional de esta exposición con el motivo que explica por qué no aplica.</summary>
    public CapabilityExposure Without(CapabilityChannel channel, string reason)
    {
        if (!Enum.IsDefined(channel)) throw new ArgumentOutOfRangeException(nameof(channel));
        ArgumentException.ThrowIfNullOrWhiteSpace(reason);
        var trimmed = reason.Trim();
        var updated = Exclusions.Where(item => item.Channel != channel)
            .Append(new CapabilityChannelExclusion(channel, trimmed))
            .OrderBy(item => item.Channel)
            .ToArray();
        return new CapabilityExposure(Kind, updated);
    }

    /// <summary>Si esta exposición admite el canal para el acceso indicado.</summary>
    public bool Allows(CapabilityChannel channel, Access? access)
    {
        if (!Enum.IsDefined(channel)) return false;
        if (Exclusions.Any(item => item.Channel == channel)) return false;
        return Kind switch
        {
            CapabilityExposureKind.Organization => true,
            CapabilityExposureKind.Person => channel switch
            {
                CapabilityChannel.Assistant => true,
                CapabilityChannel.WhatsApp => access == Access.Business,
                CapabilityChannel.Mcp => false,
                _ => false,
            },
            CapabilityExposureKind.Platform => channel == CapabilityChannel.Assistant,
            CapabilityExposureKind.PlatformWithoutPeople => true,
            _ => false,
        };
    }

    /// <summary>El motivo por el que un canal no está habilitado, o <c>null</c> si sí lo está.</summary>
    public string? ExclusionReason(CapabilityChannel channel, Access? access)
    {
        if (Exclusions.FirstOrDefault(item => item.Channel == channel) is { } explicitExclusion)
            return explicitExclusion.Reason;
        if (Allows(channel, access)) return null;
        return Kind switch
        {
            CapabilityExposureKind.Person when channel == CapabilityChannel.Mcp => PersonMcpReason,
            CapabilityExposureKind.Person when channel == CapabilityChannel.WhatsApp => PersonalWhatsAppReason,
            CapabilityExposureKind.Platform => PlatformWebOnlyReason,
            _ => "Canal no habilitado para esta capacidad.",
        };
    }

    public bool Equals(CapabilityExposure? other) =>
        other is not null && Kind == other.Kind && Exclusions.SequenceEqual(other.Exclusions);

    public override int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(Kind);
        foreach (var exclusion in Exclusions) hash.Add(exclusion);
        return hash.ToHashCode();
    }
}
