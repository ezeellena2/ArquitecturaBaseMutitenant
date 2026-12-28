using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Application.Models.Capabilities;

/// <summary>
/// La clave de la pantalla donde se ve o se confirma una capacidad: una sola clave o una por acceso cuando la misma capacidad
/// vale en varios lados (por ejemplo, los avisos de la campana).
/// </summary>
public sealed record CapabilityScreen
{
    private readonly IReadOnlyList<(Access Access, string Key)>? _byAccess;

    /// <summary>La clave única de pantalla cuando no varía por acceso.</summary>
    public string? Key { get; }

    /// <summary>Las claves por acceso cuando la capacidad se muestra en pantallas distintas según el acceso.</summary>
    public IReadOnlyDictionary<Access, string>? ByAccess =>
        _byAccess?.ToDictionary(entry => entry.Access, entry => entry.Key);

    private CapabilityScreen(string key)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        Key = key.Trim();
    }

    private CapabilityScreen(IReadOnlyList<(Access Access, string Key)> byAccess)
    {
        if (byAccess.Count == 0)
            throw new ArgumentException("At least one access screen is required.", nameof(byAccess));
        _byAccess = byAccess;
    }

    /// <summary>Convierte directamente la clave declarada de una pantalla, como <c>"business.roles"</c>.</summary>
    public static implicit operator CapabilityScreen(string key) => new(key);

    /// <summary>Declara qué pantalla corresponde a cada acceso para capacidades compartidas.</summary>
    public static CapabilityScreen PerAccess(string? business = null, string? consumer = null, string? platform = null)
    {
        var entries = new List<(Access Access, string Key)>(3);
        Add(Access.Business, business);
        Add(Access.Consumer, consumer);
        Add(Access.Platform, platform);
        return new CapabilityScreen(entries);

        void Add(Access access, string? key)
        {
            if (key is null) return;
            ArgumentException.ThrowIfNullOrWhiteSpace(key);
            entries.Add((access, key.Trim()));
        }
    }

    /// <summary>La clave de pantalla para el acceso indicado, o <c>null</c> si no declara una para ese acceso.</summary>
    public string? ForAccess(Access access)
    {
        if (Key is not null) return Key;
        if (_byAccess is null) return null;
        foreach (var (candidate, key) in _byAccess)
            if (candidate == access) return key;
        return null;
    }

    /// <summary>Todas las claves declaradas, con el acceso al que corresponden o <c>null</c> si es única.</summary>
    public IReadOnlyList<(Access? Access, string Key)> Entries() =>
        Key is not null ? [(null, Key)]
        : [.. _byAccess!.Select(entry => ((Access?)entry.Access, entry.Key))];

    public bool Equals(CapabilityScreen? other)
    {
        if (other is null) return false;
        if (Key is not null || other.Key is not null)
            return string.Equals(Key, other.Key, StringComparison.Ordinal);
        return _byAccess is not null && other._byAccess is not null && _byAccess.SequenceEqual(other._byAccess);
    }

    public override int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(Key, StringComparer.Ordinal);
        if (_byAccess is not null)
            foreach (var entry in _byAccess) hash.Add(entry);
        return hash.ToHashCode();
    }
}
