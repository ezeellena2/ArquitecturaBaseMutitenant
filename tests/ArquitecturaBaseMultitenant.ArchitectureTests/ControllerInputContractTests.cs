using System.Reflection;
using ArquitecturaBaseMultitenant.Api.Controllers.Auth;
using ArquitecturaBaseMultitenant.ArchitectureTests.Support;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace ArquitecturaBaseMultitenant.ArchitectureTests;

/// <summary>
/// Comprueba que los controllers reciban contratos HTTP y tipos simples admitidos. También protege el
/// formato de instantes y enums del contrato público.
/// </summary>
public sealed class ControllerInputContractTests
{
    private const string ContractsNamespace = "ArquitecturaBaseMultitenant.Api.Contracts";

    private static readonly Assembly ApiAssembly = Assembly.Load("ArquitecturaBaseMultitenant.Api");

    // Los valores sueltos que MVC arma desde un texto: un id, un número de página, un filtro o un enum.
    private static readonly Type[] SimpleValueTypes =
    [
        typeof(string), typeof(decimal), typeof(Guid), typeof(DateTime), typeof(DateOnly),
        typeof(TimeOnly), typeof(TimeSpan),
    ];

    [Fact]
    public void Controller_body_and_query_parameters_are_http_contracts()
    {
        // La entrada de una acción es un contrato de Api/Contracts, mapeado a mano al modelo de Application: así el
        // JSON que acepta la Api no cambia sin querer al tocar un modelo, y lo que MVC registra de los argumentos
        // (su ToString()) lo decide la Api, no Application.
        var controllers = ApiAssembly.GetTypes().Where(IsController).ToArray();
        var inputs = controllers.SelectMany(ActionInputs).ToArray();

        var offenders = inputs
            .Where(input => !IsAllowedInput(input.Parameter.ParameterType))
            .Select(input => $"{input.Action}({input.Parameter.ParameterType.FullName} {input.Parameter.Name})")
            .ToArray();

        Assert.True(
            offenders.Length == 0,
            $"Bind a type from {ContractsNamespace} and map it to the application model: "
            + string.Join(", ", offenders));
    }

    // La regla de arriba hoy pasa; esto comprueba que la detección de verdad encuentra un modelo de Application cuando
    // llega por el cuerpo (explícito o inferido por [ApiController]) o por la query, y que no mira la ruta.
    [Fact]
    public void Detection_finds_body_and_query_parameters_including_the_inferred_body()
    {
        var inputs = ActionInputs(typeof(ProbeController))
            .Where(input => !IsAllowedInput(input.Parameter.ParameterType))
            .Select(input => (input.Parameter.Name, input.Source))
            .ToArray();

        Assert.Equal(
            [
                ("explicitBody", BindingSource.Body),
                ("inferredBody", BindingSource.Body),
                ("query", BindingSource.Query),
            ],
            inputs);
    }

    [Fact]
    public void Detection_includes_invalid_inputs_in_inherited_controller_actions()
    {
        Assert.Equal(["request"], ActionInputs(typeof(InheritedProbeController))
            .Where(input => !IsAllowedInput(input.Parameter.ParameterType))
            .Select(input => input.Parameter.Name));
    }

    [Theory]
    [InlineData(typeof(string), true)]
    [InlineData(typeof(int?), true)]
    [InlineData(typeof(bool?), true)]
    [InlineData(typeof(Guid), true)]
    [InlineData(typeof(DateTimeOffset), false)]
    [InlineData(typeof(DateTimeOffset?), false)]
    [InlineData(typeof(CancellationToken), true)]
    [InlineData(typeof(ProbeInputModel), false)]
    [InlineData(typeof(Dictionary<string, string>), false)]
    public void Only_contracts_and_simple_values_are_allowed_as_input(Type type, bool expected) =>
        Assert.Equal(expected, IsAllowedInput(type));

    [Fact]
    public void Http_contracts_and_controller_parameters_do_not_use_DateTimeOffset()
    {
        var types = ApiAssembly.GetTypes();
        var offenders = types
            .Where(type => IsInNamespace(type, ContractsNamespace))
            .SelectMany(OffsetPropertyViolations)
            .Concat(types.Where(IsController).SelectMany(OffsetParameterViolations))
            .ToArray();

        Assert.True(offenders.Length == 0,
            "Use DateTime with an Utc suffix for instants or DateOnly/TimeOnly for civil values: "
            + string.Join(", ", offenders));
    }

    [Fact]
    public void Offset_guard_detects_nullable_and_nested_contract_members_and_action_parameters()
    {
        Assert.Equal(
            ["ProbeOffsetHttpRequest.At", "ProbeOffsetHttpRequest.History"],
            OffsetPropertyViolations(typeof(ProbeOffsetHttpRequest)).ToArray());
        Assert.Equal(
            ["ProbeOffsetController.Read(at)"],
            OffsetParameterViolations(typeof(ProbeOffsetController)).ToArray());
    }

    [Fact]
    public void Http_contracts_and_controllers_do_not_validate_emails_build_errors_or_validate_antiforgery_manually()
    {
        var checkedOwners = ApiAssembly.GetTypes()
            .Where(type => IsController(type) || IsContractType(type))
            .Select(type => type.FullName!)
            .ToHashSet(StringComparer.Ordinal);

        var violations = FindValidationErrorAndAntiforgeryViolations(ApiAssembly, checkedOwners)
            .Concat(ApiAssembly.GetTypes().Where(IsController).SelectMany(InvalidAntiforgeryActionParameters))
            .ToArray();

        Assert.True(
            violations.Length == 0,
            "Move email/contact validation to Application validators, use domain Error definitions, and use [ValidateAntiforgeryProblem]: "
            + string.Join(", ", violations));
    }

    [Fact]
    public void Validation_error_and_antiforgery_guard_detects_forbidden_calls_and_action_parameters()
    {
        var probeAssembly = typeof(ControllerInputContractTests).Assembly;
        var probeOwners = new HashSet<string>(StringComparer.Ordinal)
        {
            typeof(ProbeValidatingHttpContract).FullName!,
            typeof(ProbeManualErrorController).FullName!,
        };

        var violations = FindValidationErrorAndAntiforgeryViolations(probeAssembly, probeOwners)
            .Concat(InvalidAntiforgeryActionParameters(typeof(ProbeManualErrorController)))
            .ToArray();

        Assert.Contains(violations, item => item.Contains(nameof(ProbeValidatingHttpContract), StringComparison.Ordinal)
            && item.Contains("Email.Create", StringComparison.Ordinal));
        Assert.Contains(violations, item => item.Contains(nameof(ProbeValidatingHttpContract), StringComparison.Ordinal)
            && item.Contains(nameof(ValidationError), StringComparison.Ordinal));
        Assert.Contains(violations, item => item.Contains(nameof(ProbeManualErrorController), StringComparison.Ordinal)
            && item.Contains("Error.Unauthorized", StringComparison.Ordinal));
        Assert.Contains(violations, item => item.Contains(nameof(ProbeManualErrorController), StringComparison.Ordinal)
            && item.Contains(nameof(IAntiforgery.IsRequestValidAsync), StringComparison.Ordinal));
        Assert.Contains(violations, item => item.Contains($"{nameof(ProbeManualErrorController)}.Submit", StringComparison.Ordinal)
            && item.Contains(nameof(IAntiforgery), StringComparison.Ordinal));
    }

    private static readonly HashSet<string> ErrorFactoryMethods =
        [.. typeof(Error).GetMethods(BindingFlags.Public | BindingFlags.Static)
            .Where(method => !method.IsSpecialName && method.ReturnType == typeof(Error))
            .Select(method => method.Name), ".ctor"];

    private static IEnumerable<string> FindValidationErrorAndAntiforgeryViolations(
        Assembly assembly,
        HashSet<string> checkedOwners)
    {
        var emailType = typeof(Email).FullName!;
        var errorType = typeof(Error).FullName!;
        var validationErrorType = typeof(ValidationError).FullName!;
        var antiforgeryType = typeof(IAntiforgery).FullName!;

        var callViolations = CallSites.Calls(assembly)
            .Where(call => checkedOwners.Contains(call.Owner))
            .Where(call =>
                (call.DeclaringType == emailType && call.Method == nameof(Email.Create))
                || (call.DeclaringType == errorType && ErrorFactoryMethods.Contains(call.Method))
                || (call.DeclaringType == antiforgeryType
                    && call.Method is nameof(IAntiforgery.IsRequestValidAsync) or nameof(IAntiforgery.ValidateRequestAsync)))
            .Select(call => $"{call.Owner} -> {ShortName(call.DeclaringType)}.{call.Method}");

        var validationErrorUses = CallSites.TypeUses(assembly)
            .Where(use => checkedOwners.Contains(use.Owner) && use.Type == validationErrorType)
            .Select(use => $"{use.Owner} -> {nameof(ValidationError)}");

        return callViolations.Concat(validationErrorUses).Distinct(StringComparer.Ordinal);
    }

    private static IEnumerable<string> InvalidAntiforgeryActionParameters(Type controller) =>
        controller.GetMethods(BindingFlags.Public | BindingFlags.Instance)
            .Where(method => method.DeclaringType != typeof(object) && !method.IsSpecialName
                && !method.IsDefined(typeof(NonActionAttribute), inherit: true))
            // GoogleSignupAntiforgery (GET) solo emite el token antiforgery; validar tokens usa [ValidateAntiforgeryProblem].
            .Where(method => !(controller == typeof(ExternalLoginController)
                && method.Name == nameof(ExternalLoginController.GoogleSignupAntiforgery)))
            .SelectMany(method => method.GetParameters()
                .Where(parameter => parameter.ParameterType == typeof(IAntiforgery))
                .Select(parameter => $"{controller.Name}.{method.Name}({parameter.ParameterType.Name} {parameter.Name})"));

    private static bool IsContractType(Type type) =>
        type.Assembly == ApiAssembly
        && (IsInNamespace(type, ContractsNamespace)
            || System.Text.RegularExpressions.Regex.IsMatch(type.Namespace ?? "",
                @"^ArquitecturaBaseMultitenant\.Api\.Modules\.[A-Za-z][A-Za-z0-9]*\.Contracts(?:\.|$)"));

    private static string ShortName(string fullName)
    {
        var lastDot = fullName.LastIndexOf('.');
        return lastDot >= 0 ? fullName[(lastDot + 1)..] : fullName;
    }

    private static IEnumerable<string> OffsetPropertyViolations(Type type) =>
        type.GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Where(property => ContainsDateTimeOffset(property.PropertyType))
            .Select(property => $"{type.Name}.{property.Name}");

    private static IEnumerable<string> OffsetParameterViolations(Type controller) =>
        controller.GetMethods(BindingFlags.Public | BindingFlags.Instance)
            .Where(method => method.DeclaringType != typeof(object) && !method.IsSpecialName && !method.IsDefined(typeof(NonActionAttribute), inherit: true))
            .SelectMany(method => method.GetParameters()
                .Where(parameter => ContainsDateTimeOffset(parameter.ParameterType))
                .Select(parameter => $"{controller.Name}.{method.Name}({parameter.Name})"));

    private static bool ContainsDateTimeOffset(Type type) =>
        type == typeof(DateTimeOffset)
        || (type.HasElementType && type.GetElementType() is { } elementType && ContainsDateTimeOffset(elementType))
        || type.GetGenericArguments().Any(ContainsDateTimeOffset);

    private static bool IsController(Type type) =>
        type is { IsClass: true, IsAbstract: false } && typeof(ControllerBase).IsAssignableFrom(type);

    private static IEnumerable<ActionInput> ActionInputs(Type controller)
    {
        var actions = controller
            .GetMethods(BindingFlags.Public | BindingFlags.Instance)
            .Where(method => method.DeclaringType != typeof(object) && !method.IsSpecialName && !method.IsDefined(typeof(NonActionAttribute), inherit: true));

        foreach (var action in actions)
        {
            foreach (var parameter in action.GetParameters())
            {
                if (InputSource(parameter) is { } source)
                {
                    yield return new ActionInput($"{controller.FullName}.{action.Name}", parameter, source);
                }
            }
        }
    }

    // Body o Query si el parámetro lo declara; sin atributo, [ApiController] infiere el cuerpo para un tipo complejo.
    // Ruta, header, form o servicios no cuentan: no son el cuerpo ni la query de la petición.
    private static BindingSource? InputSource(ParameterInfo parameter)
    {
        var declared = parameter.GetCustomAttributes(inherit: true)
            .OfType<IBindingSourceMetadata>()
            .Select(metadata => metadata.BindingSource)
            .FirstOrDefault(source => source is not null);

        if (declared is not null)
        {
            return declared == BindingSource.Body || declared == BindingSource.Query ? declared : null;
        }

        var type = parameter.ParameterType;
        return type == typeof(CancellationToken) || type.IsInterface || IsSimpleValue(type) ? null : BindingSource.Body;
    }

    private static bool IsAllowedInput(Type type) =>
        type == typeof(CancellationToken)
        || IsSimpleValue(type)
        || (type.Assembly == ApiAssembly && (IsInNamespace(type, ContractsNamespace)
            || System.Text.RegularExpressions.Regex.IsMatch(type.Namespace ?? "",
                @"^ArquitecturaBaseMultitenant\.Api\.Modules\.[A-Za-z][A-Za-z0-9]*\.Contracts(?:\.|$)")));

    private static bool IsSimpleValue(Type type)
    {
        var value = Nullable.GetUnderlyingType(type) ?? type;
        return value.IsPrimitive || value.IsEnum || SimpleValueTypes.Contains(value);
    }

    private static bool IsInNamespace(Type type, string @namespace) =>
        type.Namespace == @namespace
        || type.Namespace?.StartsWith(@namespace + ".", StringComparison.Ordinal) == true;

    private sealed record ActionInput(string Action, ParameterInfo Parameter, BindingSource Source);

    private sealed record ProbeInputModel(string Value);

    private abstract class ProbeControllerBase : ControllerBase
    {
        [HttpPost]
        public OkResult Write([FromBody] ProbeInputModel request) => Ok();
    }

    private sealed class InheritedProbeController : ProbeControllerBase;

    private sealed record ProbeOffsetHttpRequest(DateTimeOffset? At, IReadOnlyList<DateTimeOffset> History);

    private sealed class ProbeOffsetController : ControllerBase
    {
        [HttpGet("probe-offset/{at}")]
        public OkResult Read([FromRoute] DateTimeOffset at) => Ok();
    }

    [ApiController]
    [Route("probe")]
    private sealed class ProbeController : ControllerBase
    {
        [HttpPost("{id:guid}")]
        public OkObjectResult Explicit([FromRoute] Guid id, [FromBody] ProbeInputModel explicitBody) =>
            Ok(new { id, explicitBody });

        [HttpPut]
        public OkObjectResult Inferred(ProbeInputModel inferredBody, CancellationToken cancellationToken) =>
            Ok(new { inferredBody, cancellationToken });

        [HttpGet("{phone}")]
        public OkObjectResult Query(
            [FromQuery] ProbeInputModel query,
            [FromQuery] int? page,
            [FromRoute] ProbeInputModel phone,
            [FromHeader] string? header) =>
            Ok(new { query, page, phone, header });
    }
}

#pragma warning disable CA1812 // IL-inspection probes for ControllerInputContractTests.
internal sealed class ProbeValidatingHttpContract
{
    public static Result<Email> Parse(string? raw)
    {
        var email = Email.Create(raw);
        return email.IsSuccess
            ? email
            : new ValidationError(new Dictionary<string, string[]> { ["email"] = ["invalid"] });
    }
}

internal sealed class ProbeManualErrorController : ControllerBase
{
    [HttpPost]
    public async Task<IActionResult> Submit([FromServices] IAntiforgery antiforgery)
    {
        if (!await antiforgery.IsRequestValidAsync(HttpContext))
            return BadRequest(Error.Unauthorized("Probe.Manual.Unauthorized", "Manual error."));
        return Ok();
    }
}
#pragma warning restore CA1812
