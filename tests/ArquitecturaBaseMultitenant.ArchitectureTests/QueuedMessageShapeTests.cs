using System.Reflection;
using ArquitecturaBaseMultitenant.Application;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Models.Messaging;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Infrastructure.Queues;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.ArchitectureTests;

/// <summary>
/// ADR 0076 §4 (B7, KAN-439): comprueba que todo <see cref="IQueuedMessage"/> de los ensamblados de producción lleve
/// únicamente <see cref="Guid"/>, <c>Guid?</c>, enums, números enteros o <see cref="decimal"/>, <see cref="bool"/>,
/// <see cref="DateTime"/> UTC e <see cref="IReadOnlyList{T}"/> de <see cref="Guid"/> (sin textos ni datos personales),
/// que toda identidad declarada en un <see cref="IQueuedMessageContributor"/> sea única y válida, y que cada definición
/// tenga su <see cref="IQueuedMessageConsumer{TMessage}"/> registrado en DI (un turno por organización, su
/// <see cref="IOrganizationTurnWork{TTurn}"/>).
/// </summary>
public sealed class QueuedMessageShapeTests
{
    private static readonly Assembly[] ProductionAssemblies =
    [
        Assembly.Load("ArquitecturaBaseMultitenant.Domain"),
        Assembly.Load("ArquitecturaBaseMultitenant.Application"),
        Assembly.Load("ArquitecturaBaseMultitenant.Infrastructure"),
        Assembly.Load("ArquitecturaBaseMultitenant.Api"),
    ];

    private static readonly HashSet<Type> AllowedScalarTypes =
    [
        typeof(Guid),
        typeof(bool),
        typeof(byte),
        typeof(sbyte),
        typeof(short),
        typeof(ushort),
        typeof(int),
        typeof(uint),
        typeof(long),
        typeof(ulong),
        typeof(decimal),
        typeof(DateTime),
    ];

    [Fact]
    public void Every_queued_message_in_production_carries_only_ids_enums_numbers_booleans_utc_dates_and_guid_lists()
    {
        var messageTypes = ProductionAssemblies
            .SelectMany(assembly => assembly.GetTypes())
            .Where(type => !type.IsInterface && typeof(IQueuedMessage).IsAssignableFrom(type))
            .ToArray();

        var violations = messageTypes.SelectMany(FindShapeViolations).ToArray();
        Assert.Empty(violations);
    }

    [Fact]
    public void Every_contributed_message_identity_is_unique_valid_and_has_its_consumer_in_di()
    {
        var registrations = BuildApplicationAndModuleServices();
        using var provider = registrations.BuildServiceProvider();
        var contributors = provider.GetServices<IQueuedMessageContributor>().ToArray();

        // Verifica también que ninguna clase IQueuedMessageContributor de producción haya quedado sin registrar en DI.
        var contributorTypesInAssemblies = ProductionAssemblies
            .SelectMany(assembly => assembly.GetTypes())
            .Where(type => type is { IsClass: true, IsAbstract: false }
                && typeof(IQueuedMessageContributor).IsAssignableFrom(type))
            .ToHashSet();
        var registeredContributorTypes = contributors.Select(contributor => contributor.GetType()).ToHashSet();
        Assert.Equal(
            contributorTypesInAssemblies.Select(type => type.FullName).Order(StringComparer.Ordinal),
            registeredContributorTypes.Select(type => type.FullName).Order(StringComparer.Ordinal));

        var catalog = new QueuedMessageCatalog(contributors);
        foreach (var definition in catalog.All)
        {
            Assert.True(QueuedMessageDefinition.IsValidIdentity(definition.Identity), definition.Identity);
            Assert.Empty(FindShapeViolations(definition.MessageType));

            // Un turno por organización lo consume el turno común de Infrastructure; el módulo registra su trabajo (ADR 0080).
            var consumerContract = definition.Fairness?.Kind == QueuedMessageFairnessKind.PerOrganizationTurn
                ? typeof(IOrganizationTurnWork<>).MakeGenericType(definition.MessageType)
                : typeof(IQueuedMessageConsumer<>).MakeGenericType(definition.MessageType);
            Assert.Contains(registrations, descriptor => descriptor.ServiceType == consumerContract);
        }
    }

    [Fact]
    public void Shape_and_catalog_detectors_accept_valid_messages_and_reject_text_floats_duplicates_or_missing_consumers()
    {
        Assert.Empty(FindShapeViolations(typeof(ValidProbeMessage)));

        Assert.Contains(FindShapeViolations(typeof(TextProbeMessage)), violation => violation.Contains("RawEmail", StringComparison.Ordinal));
        Assert.Contains(FindShapeViolations(typeof(StringListProbeMessage)), violation => violation.Contains("Names", StringComparison.Ordinal));
        Assert.Contains(FindShapeViolations(typeof(DoubleProbeMessage)), violation => violation.Contains("Amount", StringComparison.Ordinal));
        Assert.Contains(FindShapeViolations(typeof(NonUtcDateProbeMessage)), violation => violation.Contains("CreatedAt", StringComparison.Ordinal));

        Assert.Throws<InvalidOperationException>(() => new QueuedMessageCatalog(
        [
            new InlineContributor(QueuedMessageDefinition.For<ValidProbeMessage>("files.delete-stored", [])),
            new InlineContributor(QueuedMessageDefinition.For<SecondValidProbeMessage>("files.delete-stored", [])),
        ]));

        Assert.Throws<InvalidOperationException>(() => new QueuedMessageCatalog(
        [
            new InlineContributor(QueuedMessageDefinition.For<ValidProbeMessage>("files.delete-one", [])),
            new InlineContributor(QueuedMessageDefinition.For<ValidProbeMessage>("files.delete-two", [])),
        ]));

        var servicesWithConsumer = new ServiceCollection();
        servicesWithConsumer.AddScoped<IQueuedMessageConsumer<ValidProbeMessage>, ValidProbeConsumer>();
        Assert.Empty(MissingConsumers(
            [QueuedMessageDefinition.For<ValidProbeMessage>("files.delete-stored", [])],
            servicesWithConsumer));

        var servicesWithoutConsumer = new ServiceCollection();
        Assert.Equal(
            ["files.delete-stored"],
            MissingConsumers(
                [QueuedMessageDefinition.For<ValidProbeMessage>("files.delete-stored", [])],
                servicesWithoutConsumer));
    }

    private static IReadOnlyList<string> FindShapeViolations(Type messageType)
    {
        var violations = new List<string>();
        var properties = messageType.GetProperties(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        foreach (var property in properties)
        {
            if (property.Name == "EqualityContract" && property.PropertyType == typeof(Type))
            {
                continue;
            }

            if (!IsAllowedPropertyType(property.PropertyType))
            {
                violations.Add($"{messageType.FullName}.{property.Name} ({property.PropertyType.Name})");
                continue;
            }

            var coreType = Nullable.GetUnderlyingType(property.PropertyType) ?? property.PropertyType;
            if (coreType == typeof(DateTime) && !property.Name.EndsWith("Utc", StringComparison.Ordinal))
            {
                violations.Add($"{messageType.FullName}.{property.Name} (DateTime must end with 'Utc')");
            }
        }

        return violations;
    }

    private static bool IsAllowedPropertyType(Type propertyType)
    {
        if (propertyType == typeof(IReadOnlyList<Guid>))
        {
            return true;
        }

        var coreType = Nullable.GetUnderlyingType(propertyType) ?? propertyType;
        return coreType.IsEnum || AllowedScalarTypes.Contains(coreType);
    }

    private static string[] MissingConsumers(
        IEnumerable<QueuedMessageDefinition> definitions,
        IServiceCollection registrations) =>
    [
        .. definitions
            .Where(definition =>
            {
                var contract = typeof(IQueuedMessageConsumer<>).MakeGenericType(definition.MessageType);
                return !registrations.Any(descriptor => descriptor.ServiceType == contract);
            })
            .Select(definition => definition.Identity),
    ];

    internal static ServiceCollection BuildApplicationAndModuleServices()
    {
        var services = new ServiceCollection();
        services.AddSingleton<IConfiguration>(new ConfigurationBuilder().Build());
        services.AddApplication();

        var applicationAssembly = Assembly.Load("ArquitecturaBaseMultitenant.Application");
        foreach (var moduleType in applicationAssembly.GetTypes()
            .Where(type => type is { IsAbstract: true, IsSealed: true }
                && type.Namespace?.StartsWith("ArquitecturaBaseMultitenant.Application.Modules.", StringComparison.Ordinal) == true))
        {
            foreach (var addMethod in moduleType.GetMethods(BindingFlags.Public | BindingFlags.Static)
                .Where(method => method.Name.StartsWith("Add", StringComparison.Ordinal)
                    && method.GetParameters() is [{ ParameterType: var paramType }]
                    && paramType == typeof(IServiceCollection)))
            {
                addMethod.Invoke(null, [services]);
            }
        }

        return services;
    }

    private enum ProbeKind
    {
        Standard = 0,
        Priority = 1,
    }

    private sealed record ValidProbeMessage(
        Guid? TenantId,
        Guid EntityId,
        ProbeKind Kind,
        ProbeKind? OptionalKind,
        int AttemptCount,
        long SequenceNumber,
        decimal Threshold,
        bool ForceRefresh,
        DateTime RequestedAtUtc,
        DateTime? DeadlineUtc,
        IReadOnlyList<Guid> FileIds) : IQueuedMessage;

    private sealed record SecondValidProbeMessage(Guid? TenantId, Guid ItemId) : IQueuedMessage;

    private sealed record TextProbeMessage(Guid? TenantId, string RawEmail) : IQueuedMessage;

    private sealed record StringListProbeMessage(Guid? TenantId, IReadOnlyList<string> Names) : IQueuedMessage;

    private sealed record DoubleProbeMessage(Guid? TenantId, double Amount) : IQueuedMessage;

    private sealed record NonUtcDateProbeMessage(Guid? TenantId, DateTime CreatedAt) : IQueuedMessage;

    private sealed class InlineContributor(params QueuedMessageDefinition[] definitions) : IQueuedMessageContributor
    {
        public IEnumerable<QueuedMessageDefinition> Messages => definitions;
    }

    private sealed class ValidProbeConsumer : IQueuedMessageConsumer<ValidProbeMessage>
    {
        public Task<Result> ConsumeAsync(ValidProbeMessage message, CancellationToken ct) =>
            Task.FromResult(Result.Success());
    }
}
