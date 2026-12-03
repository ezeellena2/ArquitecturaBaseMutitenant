using System.Reflection;
using ArquitecturaBaseMultitenant.Api.Authentication;
using ArquitecturaBaseMultitenant.Api.Controllers.Auth;
using ArquitecturaBaseMultitenant.Api.Controllers.Account;
using ArquitecturaBaseMultitenant.Api.OpenApi;
using ArquitecturaBaseMultitenant.Application.Interfaces.ReferenceData;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Options;
using ArquitecturaBaseMultitenant.Application.Configuration.Auth;
using NetArchTest.Rules;

namespace ArquitecturaBaseMultitenant.ArchitectureTests;

/// <summary>
/// Comprueba que los controllers deleguen en servicios y no accedan directamente a persistencia o
/// integraciones. Protege el recorrido entre las capas.
/// </summary>
public sealed class ControllerServiceRepositoryTests
{
    private const string DomainNamespace = "ArquitecturaBaseMultitenant.Domain";
    private const string ApplicationNamespace = "ArquitecturaBaseMultitenant.Application";
    private const string ApiNamespace = "ArquitecturaBaseMultitenant.Api";

    private static readonly Assembly DomainAssembly = Assembly.Load(DomainNamespace);
    private static readonly Assembly ApplicationAssembly = Assembly.Load(ApplicationNamespace);
    private static readonly Assembly ApiAssembly = Assembly.Load(ApiNamespace);

    [Fact]
    public void Domain_does_not_define_business_persistence_contracts()
    {
        var contracts = DomainAssembly.GetTypes()
            .Where(type => type.IsInterface)
            .Where(type => type.Name.EndsWith("Repository", StringComparison.Ordinal)
                || type.Name.EndsWith("Reader", StringComparison.Ordinal))
            .Select(type => type.FullName);

        Assert.Empty(contracts);
    }

    [Fact]
    public void Api_does_not_access_entity_framework_directly()
    {
        var result = Types.InAssembly(ApiAssembly)
            .ShouldNot()
            .HaveDependencyOn("Microsoft.EntityFrameworkCore")
            .GetResult();

        AssertSuccessful(result);
    }

    [Fact]
    public void Controllers_do_not_access_persistence_integrations_or_handlers_directly()
    {
        var result = Types.InAssembly(ApiAssembly)
            .That()
            .Inherit(typeof(ControllerBase))
            .ShouldNot()
            .HaveDependencyOnAny(ForbiddenControllerDependencies().ToArray())
            .GetResult();

        AssertSuccessful(result);
    }

    [Fact]
    public void Every_controller_injects_an_application_service_interface()
    {
        var violations = ControllerTypes(ApiAssembly)
            .SelectMany(controller => InvalidConstructorDependencies(controller)
                .Concat(InvalidActionDependencies(controller)));

        Assert.Empty(violations);
    }

    [Fact]
    public void Detector_rejects_reference_catalogs_in_controller_constructors()
    {
        Assert.Empty(InvalidConstructorDependencies(typeof(ValidController)));
        Assert.Contains(InvalidConstructorDependencies(typeof(InvalidController)),
            description => description.Contains(nameof(ICurrencyCatalog), StringComparison.Ordinal));
        Assert.Contains(InvalidConstructorDependencies(typeof(InvalidModuleController)),
            description => description.Contains("IControlReader", StringComparison.Ordinal));
    }

    [Fact]
    public void Detector_allows_parameterless_contract_controller_only_when_all_actions_declare_501()
    {
        Assert.Empty(InvalidConstructorDependencies(typeof(PendingContractProbeController)));
        Assert.Contains(InvalidConstructorDependencies(typeof(MixedParameterlessProbeController)),
            description => description.Contains("missing an application service", StringComparison.Ordinal));
        Assert.Contains(InvalidConstructorDependencies(typeof(EmptyParameterlessProbeController)),
            description => description.Contains("missing an application service", StringComparison.Ordinal));
    }

    [Fact]
    public void Old_endpoint_and_handler_pipeline_types_are_absent()
    {
        Assert.DoesNotContain(ApiAssembly.GetTypes(), type =>
            type.Namespace?.StartsWith(ApiNamespace + ".Endpoints", StringComparison.Ordinal) == true
            || type.Name is "IEndpoint" or "EndpointExtensions");
        Assert.DoesNotContain(ApplicationAssembly.GetTypes(), type =>
            type.Namespace?.StartsWith(ApplicationNamespace + ".Features", StringComparison.Ordinal) == true
            || type.Namespace?.StartsWith(ApplicationNamespace + ".Abstractions", StringComparison.Ordinal) == true
            || type.Name.StartsWith("ICommandHandler", StringComparison.Ordinal)
            || type.Name.StartsWith("IQueryHandler", StringComparison.Ordinal));
    }

    private static void AssertSuccessful(NetArchTest.Rules.TestResult result) =>
        Assert.True(result.IsSuccessful, "Types breaking the rule: " + string.Join(", ", result.FailingTypeNames ?? []));

    private static IEnumerable<string> InvalidConstructorDependencies(Type controller)
    {
        var constructors = controller.GetConstructors(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        if (constructors.Length != 1)
        {
            return [$"{controller.FullName}: expected one constructor, found {constructors.Length}"];
        }

        var parameters = constructors[0].GetParameters();
        if (parameters.Length == 0 && IsPendingContractController(controller))
        {
            return [];
        }

        string[] missingService = parameters.Any(parameter => IsApplicationService(parameter.ParameterType))
            ? [] : new[] { $"{controller.FullName}: missing an application service" };

        return missingService.Concat(parameters
            .Where(parameter => !IsApplicationService(parameter.ParameterType)
                && !IsApprovedProtocolDependency(controller, parameter.ParameterType))
            .Select(parameter => $"{controller.FullName}: {parameter.ParameterType.FullName}"));
    }

    private static bool IsPendingContractController(Type controller)
    {
        var declaredActions = controller.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
            .Where(IsControllerAction)
            .ToArray();

        return declaredActions.Length > 0
            && controller.GetMethods(BindingFlags.Public | BindingFlags.Instance)
                .Where(method => method.DeclaringType != typeof(object)
                    && method.DeclaringType?.Assembly != typeof(ControllerBase).Assembly
                    && IsControllerAction(method))
                .All(DeclaresNotImplementedProblem);
    }

    private static bool IsControllerAction(MethodInfo method) =>
        !method.IsSpecialName && !method.IsDefined(typeof(NonActionAttribute), inherit: true);

    private static bool DeclaresNotImplementedProblem(MethodInfo action) =>
        action.GetCustomAttributes<ProducesResponseTypeAttribute>(inherit: true)
            .Any(response => response.StatusCode == StatusCodes.Status501NotImplemented
                && response.Type == typeof(ProblemDetails));

    private static bool IsApplicationService(Type type) => ApplicationNamespaceShape.IsServiceContract(type);

    private static bool IsApprovedProtocolDependency(Type controller, Type dependency) =>
        controller == typeof(ConnectController) && dependency == typeof(OpenIdPrincipalFactory)
        || controller == typeof(ConnectController) && dependency == typeof(IOptions<WebClientOptions>)
        || controller == typeof(ExternalLoginController) && dependency == typeof(IAuthenticationSchemeProvider)
        || controller == typeof(ExternalLoginController) && dependency == typeof(PendingDeletionCookie)
        || controller == typeof(AccountDeletionCancelController) && dependency == typeof(PendingDeletionCookie)
        || controller == typeof(AccountGoogleController) && dependency == typeof(IAuthenticationSchemeProvider);

    [Fact]
    public void Detector_recognizes_controllerbase_subclasses_without_controller_suffix()
    {
        Assert.Contains(ControllerTypes(typeof(ControllerServiceRepositoryTests).Assembly),
            type => type == typeof(UnconventionallyNamedEndpoint));
    }

    [Fact]
    public void Detector_rejects_reference_catalogs_in_action_parameters()
    {
        Assert.Contains(InvalidActionDependencies(typeof(UnconventionallyNamedEndpoint)),
            description => description.Contains(nameof(ICurrencyCatalog), StringComparison.Ordinal));
    }

    [Fact]
    public void Detector_rejects_persistence_in_an_inherited_action()
    {
        Assert.Contains(InvalidActionDependencies(typeof(InheritedEndpoint)),
            description => description.Contains("IControlReader", StringComparison.Ordinal));
    }

    [Fact]
    public void Detector_rejects_reference_catalog_dependencies()
    {
        Assert.Contains(ForbiddenControllerDependencies(),
            dependency => dependency == ApplicationNamespace + ".Interfaces.ReferenceData");
    }

    private static IEnumerable<Type> ControllerTypes(Assembly assembly) =>
        assembly.GetTypes().Where(type => type is { IsAbstract: false, IsClass: true }
            && type.IsSubclassOf(typeof(ControllerBase)));

    private static IEnumerable<string> InvalidActionDependencies(Type controller) =>
        controller.GetMethods(BindingFlags.Instance | BindingFlags.Public)
            .SelectMany(method => method.GetParameters()
                .Where(parameter => IsForbiddenActionParameter(parameter.ParameterType))
                .Select(parameter => $"{controller.FullName}.{method.Name}: {parameter.ParameterType.FullName}"));

    private static bool IsForbiddenActionParameter(Type type) =>
        ApplicationNamespaceShape.IsInterface(type)
        || type.Namespace?.StartsWith("ArquitecturaBaseMultitenant.Infrastructure", StringComparison.Ordinal) == true
        || type.Namespace?.StartsWith("Microsoft.EntityFrameworkCore", StringComparison.Ordinal) == true;

    private static IEnumerable<string> ForbiddenControllerDependencies() =>
    [
        ApplicationNamespace + ".Interfaces.Persistence",
        ApplicationNamespace + ".Interfaces.Integrations",
        ApplicationNamespace + ".Interfaces.ReferenceData",
        ApplicationNamespace + ".Abstractions.Messaging",
        ApplicationNamespace + ".Features",
        "ArquitecturaBaseMultitenant.Infrastructure",
        "Microsoft.EntityFrameworkCore",
    ];

#pragma warning disable CA1812, CS9113 // Signature-only test probes.
    private sealed class ValidController(IReferenceDataService service);

    private sealed class InvalidController(ICurrencyCatalog catalog);

    private sealed class InvalidModuleController(
        ArquitecturaBaseMultitenant.Application.Modules.Control.Interfaces.Persistence.IControlReader reader);

    private sealed class UnconventionallyNamedEndpoint(IReferenceDataService service) : ControllerBase
    {
        [HttpGet]
        public OkObjectResult Get(ICurrencyCatalog catalog) => Ok(catalog);
    }

    private abstract class InheritedEndpointBase : ControllerBase
    {
        [HttpGet]
        public OkResult Read(ArquitecturaBaseMultitenant.Application.Modules.Control.Interfaces.Persistence.IControlReader reader) => Ok();
    }

    private sealed class InheritedEndpoint : InheritedEndpointBase;

    private sealed class PendingContractProbeController : ControllerBase
    {
        [HttpGet]
        [ProducesProblem(StatusCodes.Status501NotImplemented)]
        public StatusCodeResult List() => StatusCode(StatusCodes.Status501NotImplemented);
    }

    private sealed class MixedParameterlessProbeController : ControllerBase
    {
        [HttpGet]
        [ProducesProblem(StatusCodes.Status501NotImplemented)]
        public StatusCodeResult Pending() => StatusCode(StatusCodes.Status501NotImplemented);

        [HttpPost]
        public OkResult Active() => Ok();
    }

    private sealed class EmptyParameterlessProbeController : ControllerBase;
#pragma warning restore CA1812, CS9113
}
