using System.Reflection;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Features;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Features;
using ArquitecturaBaseMultitenant.Application.Services.Features;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using Microsoft.Extensions.Time.Testing;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Services.Features;

/// <summary>
/// Comprueba los máximos declarados por los módulos y que cada organización recibe solo sus propios topes,
/// tanto en la consulta individual como en el lote (ADR 0069 §4).
/// </summary>
public sealed class ModuleLimitResolverTests
{
    private const string ModulesNamespace = "ArquitecturaBaseMultitenant.Application.Modules.";
    private static readonly Assembly ApplicationAssembly = typeof(IModuleLimitContributor).Assembly;
    private static readonly Money Budget = new(250m, CurrencyCode.Create("USD").Value);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Gives_the_platform_maximum_with_or_without_an_organization()
    {
        var contributor = new FixtureContributor(
            [new("fixture.days", ModuleLimitKind.Count, 90, 1), new("fixture.budget", ModuleLimitKind.Amount, null, null)],
            new Dictionary<string, ModuleLimitValue>
            {
                ["fixture.days"] = new(30, null),
                ["fixture.budget"] = new(null, Budget),
            });
        var resolver = new ModuleLimitResolver([contributor]);

        var forOrganization = await resolver.ResolveAsync("fixture.days", Guid.NewGuid(), Ct);
        var withoutOrganization = await resolver.ResolveAsync("fixture.days", null, Ct);
        var amount = await resolver.ResolveAsync("fixture.budget", null, Ct);

        Assert.Equal(("fixture.days", 30, (Money?)null), (forOrganization.Key, forOrganization.Count, forOrganization.Amount));
        Assert.Equal(forOrganization, withoutOrganization);
        Assert.Equal(("fixture.budget", (int?)null, Budget), (amount.Key, amount.Count, amount.Amount));
        Assert.Equal(["fixture.days", "fixture.days", "fixture.budget"], contributor.Reads);
    }

    [Fact]
    public async Task Organization_limits_expire_and_follow_the_current_maximum_in_both_paths()
    {
        var first = Guid.NewGuid();
        var second = Guid.NewGuid();
        var clock = new FakeTimeProvider();
        var endUtc = clock.GetUtcNow().UtcDateTime.AddHours(1);
        const string key = "fixture.days";
        var maxima = new Dictionary<string, ModuleLimitValue> { [key] = new(2000, null) };
        var contributor = new FixtureContributor([new(key, ModuleLimitKind.Count, 900, 1)], maxima);
        var reader = new LimitReader((id, _) =>
        [
            new(id, key, (new(key, id == first ? 500 : 250, null), endUtc.AddDays(1), null),
                id == first ? (new ModuleLimitCeiling(key, 800, null), endUtc) : null),
        ]);
        var resolver = new ModuleLimitResolver([contributor], reader, clock);

        await CheckAsync(first, 800);
        await CheckAsync(second, 250);
        clock.Advance(TimeSpan.FromHours(1));
        await CheckAsync(first, 500);
        maxima[key] = new(350, null);
        await CheckAsync(first, 350);
        await CheckAsync(second, 250);
        Assert.Equal(10, reader.Calls);
        await CheckAsync(null, 350);
        Assert.Empty(await resolver.ResolveManyAsync([], first, Ct));
        Assert.Equal(10, reader.Calls);

        async Task CheckAsync(Guid? organizationId, int expected)
        {
            var single = await resolver.ResolveAsync(key, organizationId, Ct);
            var batch = await resolver.ResolveManyAsync([key, key], organizationId, Ct);
            Assert.Equal(expected, single.Count);
            Assert.Equal(single, Assert.Single(batch).Value);
            Assert.Equal(900, single.Default);
            Assert.Equal(100, single.Effective(100));
        }
    }

    [Fact]
    public async Task Organization_limits_read_distinct_keys_together_across_contributors()
    {
        var organizationId = Guid.NewGuid();
        var counts = new FixtureContributor([new("fixture.days", ModuleLimitKind.Count, 90, 1)],
            new Dictionary<string, ModuleLimitValue> { ["fixture.days"] = new(30, null) });
        var amounts = new FixtureContributor([new("other.budget", ModuleLimitKind.Amount, null, null)],
            new Dictionary<string, ModuleLimitValue> { ["other.budget"] = new(null, Budget) });
        var lower = new Money(90m, Budget.Currency);
        var reader = new LimitReader((id, keys) =>
        {
            Assert.Equal(organizationId, id);
            Assert.Equal(["fixture.days", "other.budget"], keys.Order(StringComparer.Ordinal));
            return
            [
                new(id, "fixture.days", null, null),
                new(id, "other.budget", null, (new("other.budget", null, lower), null)),
            ];
        });
        var resolver = new ModuleLimitResolver([counts, amounts], reader, new FakeTimeProvider());

        var result = await resolver.ResolveManyAsync(["other.budget", "fixture.days", "other.budget"], organizationId, Ct);

        Assert.Equal(lower, result["other.budget"].Amount);
        Assert.Equal(30, result["fixture.days"].Count);
        Assert.Equal(1, reader.Calls);
        Assert.Equal(["fixture.days"], counts.Reads);
        Assert.Equal(["other.budget"], amounts.Reads);
    }

    [Theory]
    [InlineData("foreign")]
    [InlineData("missing")]
    [InlineData("other-key")]
    [InlineData("duplicate")]
    public async Task Organization_limits_never_fall_back_on_inconsistent_reads(string fault)
    {
        const string key = "fixture.days";
        var organizationId = Guid.NewGuid();
        const string secondKey = "fixture.hours";
        var contributor = new FixtureContributor(
            [new(key, ModuleLimitKind.Count, 90, 1), new(secondKey, ModuleLimitKind.Count, 12, 1)],
            new Dictionary<string, ModuleLimitValue> { [key] = new(30, null), [secondKey] = new(12, null) });
        var row = new OrganizationModuleLimitRow(organizationId, key, null, null);
        var reader = new LimitReader((_, _) => fault switch
        {
            "foreign" => [row with { OrganizationId = Guid.NewGuid() }],
            "missing" => [],
            "other-key" => [row with { Key = "fixture.other" }],
            _ => [row, row],
        });
        var resolver = new ModuleLimitResolver([contributor], reader, new FakeTimeProvider());

        await Assert.ThrowsAsync<InvalidOperationException>(() => resolver.ResolveAsync(key, organizationId, Ct));
        // Con dos filas para dos claves, la cantidad por sí sola no detecta la clave duplicada.
        string[] keys = fault == "duplicate" ? [key, secondKey] : [key];
        await Assert.ThrowsAsync<InvalidOperationException>(() => resolver.ResolveManyAsync(keys, organizationId, Ct));
    }

    [Fact]
    public async Task An_unknown_key_is_a_bug()
    {
        var contributor = new FixtureContributor([new("fixture.days", ModuleLimitKind.Count, 90, 1)],
            new Dictionary<string, ModuleLimitValue> { ["fixture.days"] = new(30, null) });
        var resolver = new ModuleLimitResolver([contributor]);

        await Assert.ThrowsAsync<ArgumentException>(() => resolver.ResolveAsync("fixture.other", null, Ct));
        await Assert.ThrowsAsync<ArgumentException>(() => resolver.ResolveAsync("FIXTURE.DAYS", null, Ct));
        Assert.Empty(contributor.Reads);
    }

    [Fact]
    public async Task Batch_preserves_the_single_key_fallback_and_ceiling_types()
    {
        var counts = new FixtureContributor([new("fixture.days", ModuleLimitKind.Count, 90, 1)],
            new Dictionary<string, ModuleLimitValue> { ["fixture.days"] = new(30, null) });
        var amounts = new FixtureContributor([new("other.budget", ModuleLimitKind.Amount, null, null)],
            new Dictionary<string, ModuleLimitValue> { ["other.budget"] = new(null, Budget) });
        var resolver = new ModuleLimitResolver([counts, amounts]);

        var ceilings = await resolver.ResolveManyAsync(["other.budget", "fixture.days", "fixture.days"], Guid.NewGuid(), Ct);

        Assert.Equal(30, ceilings["fixture.days"].Effective(null));
        Assert.Equal(Budget, ceilings["other.budget"].Amount);
        Assert.Equal(["fixture.days"], counts.Reads);
        Assert.Equal(["other.budget"], amounts.Reads);
    }

    [Theory]
    [InlineData(ModuleLimitKind.Count, false, true)]
    [InlineData(ModuleLimitKind.Count, false, false)]
    [InlineData(ModuleLimitKind.Count, true, true)]
    [InlineData(ModuleLimitKind.Amount, true, false)]
    [InlineData(ModuleLimitKind.Amount, false, false)]
    [InlineData(ModuleLimitKind.Amount, true, true)]
    public async Task A_maximum_of_the_other_class_is_a_bug(ModuleLimitKind kind, bool withCount, bool withAmount)
    {
        var definition = kind == ModuleLimitKind.Count
            ? new ModuleLimitDefinition("fixture.limit", kind, 90, 1)
            : new ModuleLimitDefinition("fixture.limit", kind, null, null);
        var resolver = new ModuleLimitResolver([new FixtureContributor([definition],
            new Dictionary<string, ModuleLimitValue> { ["fixture.limit"] = new(withCount ? 30 : null, withAmount ? Budget : null) })]);

        await Assert.ThrowsAsync<InvalidOperationException>(() => resolver.ResolveAsync("fixture.limit", Guid.NewGuid(), Ct));
    }

    [Fact]
    public void A_key_declared_twice_is_a_bug()
    {
        var first = new FixtureContributor([new("fixture.days", ModuleLimitKind.Count, 90, 1)], new Dictionary<string, ModuleLimitValue>());
        var second = new FixtureContributor([new("fixture.days", ModuleLimitKind.Count, null, 0)], new Dictionary<string, ModuleLimitValue>());
        var twiceInOne = new FixtureContributor(
            [new("fixture.hours", ModuleLimitKind.Count, null, 0), new("fixture.hours", ModuleLimitKind.Count, null, 0)],
            new Dictionary<string, ModuleLimitValue>());

        Assert.Throws<InvalidOperationException>(() => new ModuleLimitResolver([first, second]));
        Assert.Throws<InvalidOperationException>(() => new ModuleLimitResolver([twiceInOne]));
    }

    [Theory]
    [InlineData(10, 90, 30, 10)]
    [InlineData(50, 90, 30, 30)]
    [InlineData(30, 90, 30, 30)]
    [InlineData(null, 90, 30, 30)]
    [InlineData(null, 20, 30, 20)]
    [InlineData(null, null, 30, 30)]
    [InlineData(5, null, 30, 5)]
    public async Task Effective_is_the_lower_of_the_choice_or_the_default_and_the_ceiling(
        int? organizationValue, int? defaultValue, int maximum, int expected)
    {
        var resolver = new ModuleLimitResolver([new FixtureContributor([new("fixture.days", ModuleLimitKind.Count, defaultValue, 1)],
            new Dictionary<string, ModuleLimitValue> { ["fixture.days"] = new(maximum, null) })]);

        var ceiling = await resolver.ResolveAsync("fixture.days", Guid.NewGuid(), Ct);

        Assert.Equal(expected, ceiling.Effective(organizationValue));
    }

    [Fact]
    public void Effective_of_an_amount_ceiling_is_a_bug() =>
        Assert.Throws<InvalidOperationException>(() => new ModuleLimitCeiling("fixture.budget", null, Budget).Effective(10));

    [Fact]
    public void Real_declarations_have_unique_keys_prefixed_by_a_feature_of_their_module_and_a_coherent_minimum_and_default()
    {
        var declarations = ApplicationAssembly.GetTypes()
            .Where(type => IsConcrete(type, typeof(IModuleLimitContributor)))
            .Select(type => new Declaration(ModuleOf(type), Instantiate<IModuleLimitContributor>(type).Limits))
            .ToArray();

        Assert.Empty(DeclarationProblems(declarations, FeaturesByModule()));
    }

    [Fact]
    public void Detector_rejects_incoherent_declarations()
    {
        var features = new Dictionary<string, IReadOnlySet<string>>(StringComparer.Ordinal)
        {
            ["Fixture"] = new HashSet<string>(["fixture"], StringComparer.Ordinal),
            ["Other"] = new HashSet<string>(["other"], StringComparer.Ordinal),
        };
        ModuleLimitDefinition[] valid =
        [
            new("fixture.days", ModuleLimitKind.Count, 90, 1),
            new("fixture.hours", ModuleLimitKind.Count, null, 0),
            new("fixture.budget", ModuleLimitKind.Amount, null, null),
        ];

        Assert.Empty(DeclarationProblems([new("Fixture", valid)], features));
        Assert.All(new ModuleLimitDefinition[][]
        {
            [new("other.days", ModuleLimitKind.Count, 90, 1)],
            [new("unknown.days", ModuleLimitKind.Count, 90, 1)],
            [new("fixture", ModuleLimitKind.Count, 90, 1)],
            [new("fixture.", ModuleLimitKind.Count, 90, 1)],
            [new("fixture.days", ModuleLimitKind.Count, 90, null)],
            [new("fixture.days", ModuleLimitKind.Count, 90, -1)],
            [new("fixture.days", ModuleLimitKind.Count, 0, 1)],
            [new("fixture.budget", ModuleLimitKind.Amount, 10, null)],
            [new("fixture.budget", ModuleLimitKind.Amount, null, 0)],
            [new("fixture.days", ModuleLimitKind.Count, 90, 1), new("fixture.days", ModuleLimitKind.Count, 90, 1)],
        }, limits => Assert.NotEmpty(DeclarationProblems([new("Fixture", limits)], features)));
        Assert.NotEmpty(DeclarationProblems([new(null, [new("fixture.days", ModuleLimitKind.Count, 90, 1)])], features));
        Assert.NotEmpty(DeclarationProblems(
            [new("Fixture", [new("fixture.days", ModuleLimitKind.Count, 90, 1)]), new("Fixture", [new("fixture.days", ModuleLimitKind.Count, 30, 1)])],
            features));
    }

    private sealed record Declaration(string? Module, IReadOnlyList<ModuleLimitDefinition> Limits);

    /// <summary>Lo que está mal en las declaraciones: una clave repetida, sin la feature de su módulo como prefijo, o sin coherencia entre la clase, el mínimo y la entrada.</summary>
    private static IEnumerable<string> DeclarationProblems(
        IReadOnlyList<Declaration> declarations, Dictionary<string, IReadOnlySet<string>> featuresByModule)
    {
        var repeated = declarations.SelectMany(declaration => declaration.Limits)
            .GroupBy(limit => limit.Key, StringComparer.Ordinal)
            .Where(group => group.Count() > 1)
            .Select(group => $"{group.Key}: declared more than once");
        var incoherent = declarations.SelectMany(declaration => declaration.Limits
            .Select(limit => LimitProblem(limit, declaration.Module is not null && featuresByModule.TryGetValue(declaration.Module, out var keys) ? keys : null))
            .OfType<string>());
        return [.. repeated, .. incoherent];
    }

    private static string? LimitProblem(ModuleLimitDefinition limit, IReadOnlySet<string>? moduleFeatures)
    {
        var separator = limit.Key.LastIndexOf('.');
        if (separator <= 0 || separator == limit.Key.Length - 1 || moduleFeatures?.Contains(limit.Key[..separator]) != true)
            return $"{limit.Key}: the key is not <feature of its module>.<field>";
        return limit.Kind switch
        {
            ModuleLimitKind.Count when limit.Minimum is not >= 0 => $"{limit.Key}: a Count needs a minimum of 0 or more",
            ModuleLimitKind.Count when limit.Default < limit.Minimum => $"{limit.Key}: the default is below the minimum",
            ModuleLimitKind.Amount when limit.Default is not null || limit.Minimum is not null => $"{limit.Key}: an Amount has no default or minimum",
            _ => null,
        };
    }

    /// <summary>Las features que declara cada módulo con su <see cref="IFeatureDefinitionContributor"/>.</summary>
    private static Dictionary<string, IReadOnlySet<string>> FeaturesByModule() => ApplicationAssembly.GetTypes()
        .Where(type => IsConcrete(type, typeof(IFeatureDefinitionContributor)) && ModuleOf(type) is not null)
        .GroupBy(type => ModuleOf(type)!, StringComparer.Ordinal)
        .ToDictionary(group => group.Key, group => (IReadOnlySet<string>)group
            .SelectMany(type => Instantiate<IFeatureDefinitionContributor>(type).Definitions)
            .Select(definition => definition.Key)
            .ToHashSet(StringComparer.Ordinal), StringComparer.Ordinal);

    private static bool IsConcrete(Type type, Type contract) =>
        type is { IsClass: true, IsAbstract: false } && contract.IsAssignableFrom(type);

    private static string? ModuleOf(Type type) => type.Namespace?.StartsWith(ModulesNamespace, StringComparison.Ordinal) == true
        ? type.Namespace[ModulesNamespace.Length..].Split('.')[0]
        : null;

    /// <summary>
    /// Lo que declara un aporte no depende de lo que recibe: se arma con sus dependencias vacías, que la declaración no
    /// usa. Leer el máximo sí las necesita, y eso lo prueba cada módulo.
    /// </summary>
    private static T Instantiate<T>(Type type)
    {
        var constructor = type.GetConstructors(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic).Single();
        var arguments = constructor.GetParameters()
            .Select(parameter => parameter.ParameterType.IsValueType ? Activator.CreateInstance(parameter.ParameterType) : null)
            .ToArray();
        return (T)constructor.Invoke(arguments);
    }

    private sealed class LimitReader(Func<Guid, IReadOnlyCollection<string>, IReadOnlyList<OrganizationModuleLimitRow>> read)
        : IOrganizationModuleLimitReader
    {
        internal int Calls { get; private set; }

        public Task<IReadOnlyList<OrganizationModuleLimitRow>> ListAsync(Guid organizationId, IReadOnlyCollection<string> keys,
            CancellationToken ct)
        {
            Assert.Equal(Ct, ct);
            Calls++;
            return Task.FromResult(read(organizationId, keys));
        }
    }

    private sealed class FixtureContributor(IReadOnlyList<ModuleLimitDefinition> limits, IReadOnlyDictionary<string, ModuleLimitValue> maxima)
        : IModuleLimitContributor
    {
        internal List<string> Reads { get; } = [];

        public IReadOnlyList<ModuleLimitDefinition> Limits => limits;

        public Task<ModuleLimitValue> ReadPlatformMaximumAsync(string key, CancellationToken cancellationToken)
        {
            Reads.Add(key);
            return Task.FromResult(maxima[key]);
        }
    }
}
