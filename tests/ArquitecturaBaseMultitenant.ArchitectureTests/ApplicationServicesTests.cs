using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using ArquitecturaBaseMultitenant.Application;
using ArquitecturaBaseMultitenant.Application.Modules.Control.Services;
using ArquitecturaBaseMultitenant.ArchitectureTests.Support;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.ArchitectureTests;

/// <summary>
/// Comprueba que cada servicio de Application implemente su interfaz de servicio y tenga la misma forma, y que cada helper
/// termine con un sufijo de la lista cerrada de <c>capas-y-flujo.md</c>. Mantiene explícito el contrato que consumen los controllers
/// y el vocabulario de las piezas de un área.
/// </summary>
public sealed partial class ApplicationServicesTests
{
    private const string SuffixesHeading = "**Sufijos de los helpers**";

    private static readonly Assembly ApplicationAssembly = Assembly.Load("ArquitecturaBaseMultitenant.Application");

    [Fact]
    public void Every_application_service_implements_a_service_interface()
    {
        // Los controllers inyectan la interfaz, nunca la clase: un *Service sin su contrato en Interfaces.Services no se
        // puede usar desde la Api sin romper ControllerServiceRepositoryTests. Las piezas internas de un área que no
        // terminan en Service (UserGuard, LoginCodeIssuer, PhoneNumberLinker) no entran en esta regla.
        var services = ConcreteServices();

        Assert.NotEmpty(services);

        var withoutContract = services
            .Where(service => !HasServiceContract(service))
            .Select(service => service.FullName);

        Assert.Empty(withoutContract);
    }

    [Fact]
    public void Detector_rejects_a_service_without_its_interface() =>
        Assert.False(HasServiceContract(typeof(UncontractedService)));

    [Fact]
    public void Services_are_internal_and_sealed()
    {
        // Un servicio se usa por su interfaz. Lo que comparten dos va en una clase base, declarada en BaseClasses.txt.
        var open = ConcreteServices()
            .Where(service => !service.IsNotPublic || !service.IsSealed)
            .Select(service => service.FullName);

        Assert.Empty(open);
    }

    [Fact]
    public void Services_receive_their_dependencies_in_the_primary_constructor()
    {
        var folder = Path.Combine(SolutionRoot.FullPath, "src", "ArquitecturaBaseMultitenant.Application");
        var declared = Directory.EnumerateFiles(folder, "*Service*.cs", SearchOption.AllDirectories)
            .SelectMany(file => DeclaredServiceConstructors(File.ReadAllText(file)));

        // El único que comprueba algo al crearse: que cada contribuyente diga su clase y que ninguna se repita.
        Assert.Equal(["DurableIdempotencyService"], declared);
    }

    [Fact]
    public void Detector_finds_a_service_that_declares_its_own_constructor()
    {
        const string Source = """
            internal sealed class OwnService { public OwnService(IClock clock) { } }
            internal sealed class PrimaryService(IClock clock) { public int Count() => 1; }
            internal sealed class OwnPolicy { public OwnPolicy(IClock clock) { } }
            """;

        Assert.Equal(["OwnService"], DeclaredServiceConstructors(Source));
    }

    [Fact]
    public void Services_do_not_call_other_service_classes()
    {
        // Los *Service son fachadas de caso de uso hacia los controllers, nunca bibliotecas estáticas para otros
        // servicios ni helpers: lo compartido vive en Common/, Domain/ o un *Builder/*Policy/*Resolver dedicado.
        var concreteServiceTypes = ConcreteServices().Select(type => type.FullName!).ToHashSet(StringComparer.Ordinal);

        Assert.NotEmpty(concreteServiceTypes);
        var violations = CrossServiceCallViolations(CallSites.Calls(ApplicationAssembly), concreteServiceTypes);
        Assert.True(violations.Length == 0, "Llamadas cruzadas hacia clases concretas *Service:" + Environment.NewLine
            + string.Join(Environment.NewLine, violations));
    }

    [Fact]
    public void Detector_rejects_cross_service_calls()
    {
        HashSet<string> concreteServiceTypes = [typeof(ProbeTargetService).FullName!];
        var violations = CrossServiceCallViolations(CallSites.Calls(typeof(ApplicationServicesTests).Assembly),
            concreteServiceTypes);

        string[] expected =
        [
            $"{typeof(ProbeCallerHelper).FullName} -> {typeof(ProbeTargetService).FullName}.{nameof(ProbeTargetService.Helper)}",
            $"{typeof(ProbeCallerService).FullName} -> {typeof(ProbeTargetService).FullName}.{nameof(ProbeTargetService.Helper)}",
        ];
        Assert.Equal(expected.Order(StringComparer.Ordinal), violations);
    }

    [Fact]
    public void Builders_do_not_take_locks()
    {
        // capas-y-flujo: un Builder arma un modelo con varias fuentes; tomar el lock, releer y devolver el error es de un Guard.
        var builders = Helpers()
            .Where(helper => helper.Name.EndsWith("Builder", StringComparison.Ordinal))
            .Select(helper => helper.FullName!)
            .ToHashSet(StringComparer.Ordinal);

        Assert.NotEmpty(builders);
        Assert.Empty(LockCallViolations(CallSites.Calls(ApplicationAssembly), builders));
    }

    [Fact]
    public void Detector_rejects_a_builder_that_takes_a_lock() =>
        Assert.Equal(
            [$"{typeof(ProbeLockingBuilder).FullName} -> {typeof(ProbeLockingBuilder).FullName}.{nameof(ProbeLockingBuilder.LockAsync)}"],
            LockCallViolations(CallSites.Calls(typeof(ApplicationServicesTests).Assembly), [typeof(ProbeLockingBuilder).FullName!]));

    [Fact]
    public void Every_helper_ends_with_a_suffix_of_the_closed_list()
    {
        var suffixes = ClosedHelperSuffixes();
        Assert.NotEmpty(suffixes);

        var outside = Helpers()
            .Where(helper => !HasClosedSuffix(helper, suffixes))
            .Select(helper => helper.Name);

        Assert.Empty(outside);
    }

    [Fact]
    public void Every_suffix_of_the_closed_list_is_in_use()
    {
        // La lista es la de los helpers que existen: un sufijo que ya nadie usa sale de la tabla.
        var helpers = Helpers();

        var unused = ClosedHelperSuffixes()
            .Where(suffix => !helpers.Any(helper => HasClosedSuffix(helper, [suffix])));

        Assert.Empty(unused);
    }

    [Fact]
    public void Detector_rejects_a_helper_whose_suffix_is_not_in_the_list() =>
        Assert.False(HasClosedSuffix(typeof(PaymentCoordinator), ["Guard", "Policy"]));

    [Fact]
    public void Generic_arity_is_not_part_of_the_helper_suffix() =>
        Assert.True(HasClosedSuffix(typeof(GenericPolicy<>), ["Policy"]));

    [Fact]
    public void Detector_inspects_helpers_registered_with_factory_or_instance()
    {
        var suffixes = ClosedHelperSuffixes();
        var registrations = new ServiceCollection();
        registrations.AddScoped<object>(_ => new FactoryPaymentCoordinator());
        registrations.AddSingleton<object>(new InstancePaymentCoordinator());
#pragma warning disable CA2263 // La sonda necesita el typeof adentro de la lambda: es lo que tiene que leer el detector.
        registrations.AddScoped<object>(provider => ActivatorUtilities.CreateInstance(provider, typeof(TypeofPaymentCoordinator)));
#pragma warning restore CA2263

        var detected = HelpersFrom(registrations);

        Assert.Contains(typeof(FactoryPaymentCoordinator), detected);
        Assert.Contains(typeof(InstancePaymentCoordinator), detected);
        Assert.Contains(typeof(TypeofPaymentCoordinator), detected);
        Assert.Equal(
            [nameof(FactoryPaymentCoordinator), nameof(InstancePaymentCoordinator), nameof(TypeofPaymentCoordinator)],
            detected.Where(helper => !HasClosedSuffix(helper, suffixes)).Select(helper => helper.Name).Order(StringComparer.Ordinal));
    }

    [Fact]
    public void Detector_rejects_a_registration_factory_without_readable_IL()
    {
        // Un método dinámico (como el de una expresión compilada) no tiene IL que leer: la regla no puede saber qué arma.
        var dynamicFactory = new DynamicMethod("DynamicFactory", typeof(object), [typeof(IServiceProvider)]);
        var il = dynamicFactory.GetILGenerator();
        il.Emit(OpCodes.Newobj, typeof(object).GetConstructor(Type.EmptyTypes)!);
        il.Emit(OpCodes.Ret);
        var registrations = new ServiceCollection();
        registrations.AddScoped(dynamicFactory.CreateDelegate<Func<IServiceProvider, object>>());

        var error = Assert.Throws<InvalidOperationException>(() => HelpersFrom(registrations));
        Assert.Contains("no readable IL", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Neutral_integration_implementations_are_adapters_and_helpers_are_not()
    {
        Assert.True(ApplicationNamespaceShape.IsIntegrationAdapter(typeof(ControlPhoneObserver)));
        Assert.False(ApplicationNamespaceShape.IsIntegrationAdapter(typeof(InvalidHelperGuard)));
    }

    /// <summary>
    /// Un helper es una clase de Services que arma el contenedor y no termina en Service. Así no entran los modelos
    /// internos (<c>IssuedLoginCode</c>), los records, las clases estáticas ni los <c>*Registration</c>.
    /// </summary>
    static partial void AddAssistantServices(IServiceCollection services);
    static partial void AddWhatsAppServices(IServiceCollection services);
    static partial void AddFormsServices(IServiceCollection services);

    private static Type[] Helpers()
    {
        var registrations = new ServiceCollection();
        registrations.AddApplication();
        AddAssistantServices(registrations);
        AddWhatsAppServices(registrations);
        AddFormsServices(registrations);
        return HelpersFrom(registrations);
    }

    private static Type[] HelpersFrom(IServiceCollection registrations) =>
    [
        .. registrations
            .SelectMany(DescriptorImplementationTypes)
            .Where(type => ApplicationNamespaceShape.IsServices(type)
                && !type.Name.EndsWith("Service", StringComparison.Ordinal)
                && !ApplicationNamespaceShape.IsIntegrationAdapter(type))
            .Distinct(),
    ];

    private static IEnumerable<Type> DescriptorImplementationTypes(ServiceDescriptor descriptor)
    {
        var implementationType = descriptor.IsKeyedService
            ? descriptor.KeyedImplementationType
            : descriptor.ImplementationType;
        if (implementationType is not null)
        {
            yield return implementationType;
        }

        var instance = descriptor.IsKeyedService
            ? descriptor.KeyedImplementationInstance
            : descriptor.ImplementationInstance;
        if (instance is not null)
        {
            yield return instance.GetType();
        }

        if (descriptor.ServiceType is { IsClass: true, IsAbstract: false } serviceClass && serviceClass != typeof(object))
        {
            yield return serviceClass;
        }

        var factoryMethod = descriptor.IsKeyedService
            ? descriptor.KeyedImplementationFactory?.Method
            : descriptor.ImplementationFactory?.Method;
        if (factoryMethod is not null)
        {
            foreach (var target in CallSites.FactoryTargetTypes(
                factoryMethod,
                ApplicationAssembly,
                typeof(ApplicationServicesTests).Assembly))
            {
                yield return target;
            }
        }
    }

    /// <summary>La tabla de capas-y-flujo.md que sigue a «Sufijos de los helpers»: una fila por sufijo.</summary>
    private static string[] ClosedHelperSuffixes()
    {
        var lines = File.ReadAllLines(Path.Combine(SolutionRoot.FullPath, "docs", "rules", "capas-y-flujo.md"));
        var start = Array.FindIndex(lines, line => line.StartsWith(SuffixesHeading, StringComparison.Ordinal));
        Assert.True(start >= 0, $"capas-y-flujo.md no tiene la lista {SuffixesHeading}.");

        return
        [
            .. lines.Skip(start + 1)
                .SkipWhile(line => !line.StartsWith('|'))
                .TakeWhile(line => line.StartsWith('|'))
                .Select(line => SuffixRow().Match(line))
                .Where(match => match.Success)
                .Select(match => match.Groups["suffix"].Value),
        ];
    }

    private static string[] CrossServiceCallViolations(IEnumerable<CallSites.Call> calls,
        HashSet<string> concreteServiceTypes) =>
        [.. calls
            .Where(call => concreteServiceTypes.Contains(call.DeclaringType)
                && call.Owner != call.DeclaringType)
            .Select(call => $"{call.Owner} -> {call.DeclaringType}.{call.Method}")
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal)];

    private static string[] LockCallViolations(IEnumerable<CallSites.Call> calls, HashSet<string> builders) =>
        [.. calls
            .Where(call => builders.Contains(call.Owner) && call.Method.StartsWith("Lock", StringComparison.Ordinal))
            .Select(call => $"{call.Owner} -> {call.DeclaringType}.{call.Method}")
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal)];

    private static bool HasClosedSuffix(Type helper, IEnumerable<string> suffixes)
    {
        var name = helper.Name;
        var arity = name.IndexOf('`', StringComparison.Ordinal);
        if (arity >= 0) name = name[..arity];
        return suffixes.Any(suffix => name.EndsWith(suffix, StringComparison.Ordinal));
    }

    private static Type[] ConcreteServices() => ApplicationAssembly.GetTypes()
        .Where(type => type is { IsClass: true, IsAbstract: false }
            && ApplicationNamespaceShape.IsServices(type)
            && type.Name.EndsWith("Service", StringComparison.Ordinal)
            && !type.IsDefined(typeof(CompilerGeneratedAttribute), inherit: false))
        .ToArray();

    private static IEnumerable<string> DeclaredServiceConstructors(string source) =>
        CSharpSyntaxTree.ParseText(source).GetRoot().DescendantNodes().OfType<ConstructorDeclarationSyntax>()
            .Select(constructor => constructor.Identifier.Text)
            .Where(name => name.EndsWith("Service", StringComparison.Ordinal));

    private static bool HasServiceContract(Type service) =>
        service.GetInterfaces().Any(ApplicationNamespaceShape.IsServiceContract);

    [GeneratedRegex(@"^\|\s*`(?<suffix>[A-Za-z]+)`\s*\|", RegexOptions.CultureInvariant)]
    private static partial Regex SuffixRow();

#pragma warning disable CA1812 // Signature-only test probes.
    private sealed class UncontractedService;

    private sealed class PaymentCoordinator;
    private sealed class GenericPolicy<T>;
#pragma warning restore CA1812
}

#pragma warning disable CA1812 // Sondas de IL usadas por Detector_rejects_cross_service_calls y Detector_rejects_a_builder_that_takes_a_lock.
file sealed class ProbeTargetService
{
    internal static string Helper() => "probe";
    internal static string Self() => Helper();
}

file sealed class ProbeCallerService
{
    internal static string Call() => ProbeTargetService.Helper();
}

file sealed class ProbeCallerHelper
{
    internal static string Call() => ProbeTargetService.Helper();
}

file sealed class ProbeLockingBuilder
{
    internal static Task LockAsync() => Task.CompletedTask;
    internal static Task BuildAsync() => LockAsync();
}
#pragma warning restore CA1812
