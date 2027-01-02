using ArquitecturaBaseMultitenant.Application.Common.Exceptions;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Features;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Features;

namespace ArquitecturaBaseMultitenant.Application.Services.Features;

/// <summary>
/// Relee el máximo de cada aporte sin caché (ADR 0069 §4). Con lector de organización, una sola consulta aporta
/// el plan y la excepción de todas las claves, y un mismo instante decide qué sigue vigente.
/// </summary>
internal sealed class ModuleLimitResolver
{
    private readonly Dictionary<string, (IModuleLimitContributor Contributor, ModuleLimitDefinition Definition)> limits =
        new(StringComparer.Ordinal);

    private readonly (IOrganizationModuleLimitReader Reader, TimeProvider Clock)? organizationLimits;

    /// <summary>El que usa la aplicación. El otro resuelve solo máximos de Plataforma.</summary>
    internal ModuleLimitResolver(IEnumerable<IModuleLimitContributor> contributors, IOrganizationModuleLimitReader reader,
        TimeProvider clock) : this(contributors) => organizationLimits = (reader, clock);

    public ModuleLimitResolver(IEnumerable<IModuleLimitContributor> contributors)
    {
        foreach (var contributor in contributors)
            foreach (var definition in contributor.Limits)
                if (!limits.TryAdd(definition.Key, (contributor, definition)))
                    throw new InvalidOperationException($"Module limit key '{definition.Key}' is declared more than once.");
    }

    /// <summary>La lectura individual de una organización aplica la misma regla que un lote de una clave.</summary>
    internal async Task<ModuleLimitCeiling> ResolveAsync(string key, Guid? organizationId, CancellationToken ct)
    {
        if (organizationId.HasValue && organizationLimits.HasValue)
            return (await ResolveManyAsync([key], organizationId, ct))[key];

        var limit = Find(key);
        var maximum = await limit.Contributor.ReadPlatformMaximumAsync(key, ct);
        return CreateCeiling(limit.Definition, maximum);
    }

    internal async Task<IReadOnlyDictionary<string, ModuleLimitCeiling>> ResolveManyAsync(IReadOnlyCollection<string> keys,
        Guid? organizationId, CancellationToken ct)
    {
        var result = new Dictionary<string, ModuleLimitCeiling>(keys.Count, StringComparer.Ordinal);
        var groups = keys.Distinct(StringComparer.Ordinal).Select(Find).GroupBy(limit => limit.Contributor);
        foreach (var group in groups)
        {
            var definitions = group.Select(limit => limit.Definition).ToArray();
            var maximums = await group.Key.ReadPlatformMaximumsAsync([.. definitions.Select(definition => definition.Key)], ct);
            foreach (var definition in definitions)
                result.Add(definition.Key, CreateCeiling(definition, maximums[definition.Key]));
        }
        if (organizationId is not { } id || organizationLimits is not { } source || result.Count == 0)
            return result;

        var rows = await source.Reader.ListAsync(id, result.Keys, ct);
        if (rows.Count != result.Count)
            throw Invariant.Broken("Expected one organization limit per requested key.");

        var nowUtc = source.Clock.GetUtcNow().UtcDateTime;
        var pending = new HashSet<string>(result.Keys, StringComparer.Ordinal);
        foreach (var row in rows)
        {
            if (row.OrganizationId != id || !pending.Remove(row.Key))
                throw Invariant.Broken("Unexpected organization or key in module limits.");

            result[row.Key] = ModuleLimitPolicy.Resolve(limits[row.Key].Definition, result[row.Key], row.Plan, row.Special, nowUtc);
        }
        return result;
    }

    /// <summary>Las claves que declara un módulo, en el orden de su aporte.</summary>
    internal IReadOnlyList<string> KeysOf(string featureKey) =>
        [.. limits.Keys.Where(key => ModuleLimitDefinition.BelongsTo(key, featureKey))];

    internal ModuleLimitDefinition? FindForModule(string featureKey, string key) =>
        ModuleLimitDefinition.BelongsTo(key, featureKey) && limits.TryGetValue(key, out var item) ? item.Definition : null;

    private (IModuleLimitContributor Contributor, ModuleLimitDefinition Definition) Find(string key) =>
        limits.TryGetValue(key, out var limit) ? limit
            : throw new ArgumentException($"Module limit key '{key}' is not declared by any module.", nameof(key));

    private static ModuleLimitCeiling CreateCeiling(ModuleLimitDefinition definition, ModuleLimitValue maximum)
    {
        if (!HasOnly(definition.Kind, maximum))
            throw new InvalidOperationException($"Module limit '{definition.Key}' is a {definition.Kind} and its platform maximum is not.");
        return new ModuleLimitCeiling(definition.Key, maximum.Count, maximum.Amount) { Default = definition.Default };
    }

    private static bool HasOnly(ModuleLimitKind kind, ModuleLimitValue value) => kind switch
    {
        ModuleLimitKind.Count => value is { Count: not null, Amount: null },
        ModuleLimitKind.Amount => value is { Count: null, Amount: not null },
        _ => false,
    };
}
