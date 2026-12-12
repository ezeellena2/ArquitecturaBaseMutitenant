using System.Reflection;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.ErrorHandling;
using ArquitecturaBaseMultitenant.Api.OpenApi;
using ArquitecturaBaseMultitenant.ArchitectureTests.Support;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Routing;
using Mono.Cecil;

namespace ArquitecturaBaseMultitenant.ArchitectureTests;

/// <summary>
/// ADR 0077 §5 y <c>docs/features/contrato-http.md</c> (KAN-450, KAN-459): ninguna ruta ya conectada a su servicio conserva
/// <c>[ProducesProblem(501)]</c>, y ninguna operación de una etapa cerrada en <see cref="HarnessStage.ClosedStages"/>
/// declara respuestas <c>501</c> ni en controllers ni en <c>docs/contracts/openapi.json</c>.
/// </summary>
public sealed class ClosedStageNo501ContractTests
{
    private static readonly string ContractErrorsType = typeof(ContractErrors).FullName!;

    // Rutas temporales publicadas en la K1 de una etapa abierta (clave: "VERBO /api/..." -> número de etapa).
    // Apenas la etapa entra en HarnessStage.ClosedStages (o apenas el método deja de devolver ContractErrors.NotImplemented),
    // este test falla automáticamente hasta retirar el 501 y regenerar openapi.json.
    private static readonly Dictionary<string, int> OpenStageTemporary501Routes = new(StringComparer.Ordinal)
    {
        ["GET /api/organization/forms/missing"] = 23,
        ["GET /api/organization/forms/missing/filter-counts"] = 23,
        ["POST /api/organization/forms/missing/{id}/dismiss"] = 23,
        ["POST /api/organization/forms/missing/{id}/review"] = 23,
        ["GET /api/organization/forms/{id}/suggestions"] = 23,
        ["PUT /api/organization/forms/{id}/suggestions"] = 23,
        ["GET /api/organization/forms/{id}/suggestions/revisions"] = 23,
        ["GET /api/organization/forms/{id}/suggestions/revisions/{revision}"] = 23,
        ["GET /api/organization/forms/{id}/suggestions/options/forms"] = 23,
        ["GET /api/organization/forms/{id}/suggestions/options/forms/{destinationId}/questions"] = 23,
        ["POST /api/organization/forms/{id}/rules/proposals"] = 23,
        ["GET /api/organization/whatsapp/assistant/agent"] = 23,
        ["GET /api/organization/whatsapp/assistant/agent/form-options"] = 23,
        ["PUT /api/organization/whatsapp/assistant/agent"] = 23,
        ["POST /api/organization/whatsapp/assistant/agent/test"] = 23,
        ["GET /api/organization/whatsapp/attention"] = 23,
        ["PUT /api/organization/whatsapp/attention"] = 23,
        ["GET /api/organization/whatsapp/unanswered-topics"] = 23,
        ["GET /api/organization/whatsapp/unanswered-topics/filter-counts"] = 23,
        ["POST /api/organization/whatsapp/unanswered-topics/{id}/dismiss"] = 23,
        ["POST /api/organization/whatsapp/unanswered-topics/{id}/review"] = 23,
        ["POST /api/organization/whatsapp/customers/conversations/{id}/assistant-mode"] = 23,
        ["POST /api/organization/whatsapp/customers/conversations/{id}/pin"] = 23,
        ["POST /api/organization/whatsapp/customers/conversations/{id}/resolve"] = 23,
        ["GET /api/organization/whatsapp/customers/conversations/{id}/actions/{actionId}"] = 23,
        ["POST /api/organization/whatsapp/customers/conversations/{id}/suggestions/{suggestionId}/send"] = 23,
        ["POST /api/organization/whatsapp/customers/conversations/{id}/suggestions/{suggestionId}/dismiss"] = 23,
        ["POST /api/organization/whatsapp/internal/conversations/{id}/assistant-mode"] = 23,
        ["POST /api/organization/whatsapp/internal/conversations/{id}/pin"] = 23,
        ["POST /api/organization/whatsapp/internal/conversations/{id}/resolve"] = 23,
        ["GET /api/organization/whatsapp/internal/conversations/{id}/actions/{actionId}"] = 23,
        ["POST /api/organization/whatsapp/internal/conversations/{id}/suggestions/{suggestionId}/send"] = 23,
        ["POST /api/organization/whatsapp/internal/conversations/{id}/suggestions/{suggestionId}/dismiss"] = 23,
    };

    private static readonly Lazy<HashSet<string>> TemporaryPlaceholderKeys = new(() =>
    {
        var api = typeof(ControllerResultExtensions).Assembly;
        var actions = ControllerActions(api).Where(Declares501Response).ToArray();
        return TemporaryPlaceholderOperationKeys(api, actions, OpenStageTemporary501Routes, HarnessStage.ClosedStages.ToHashSet());
    });

    internal static bool IsTemporaryPlaceholder(MethodInfo action) =>
        Declares501Response(action) && TemporaryPlaceholderKeys.Value.Contains(FormatControllerOperationKey(action));

    internal static IEnumerable<string> TemporaryPlaceholdersWithoutLeadingSlash() =>
        TemporaryPlaceholderKeys.Value.Select(key => key.Replace(" /", " ", StringComparison.Ordinal));

    [Fact]
    public void Connected_controller_actions_never_declare_501_NotImplemented()
    {
        var apiAssembly = typeof(ControllerResultExtensions).Assembly;
        var actions = ControllerActions(apiAssembly);
        var reachesNotImplemented = ActionsReachingNotImplementedError(apiAssembly, actions);

        var violations = actions
            .Where(action => FindConnectedAction501Violation(action, reachesNotImplemented.Contains(action)) is not null)
            .Select(action => $"{action.DeclaringType?.FullName}.{action.Name}")
            .Order(StringComparer.Ordinal)
            .ToArray();

        Assert.Empty(violations);
    }

    [Fact]
    public void Closed_stages_have_zero_501_declarations_in_controllers_and_openapi_contract()
    {
        var closedStages = HarnessStage.ClosedStages.ToHashSet();

        var staleOpenEntries = OpenStageTemporary501Routes
            .Where(entry => closedStages.Contains(entry.Value))
            .Select(entry => $"{entry.Key} (stage E{entry.Value} is already closed)")
            .Order(StringComparer.Ordinal)
            .ToArray();
        Assert.Empty(staleOpenEntries);

        var apiAssembly = typeof(ControllerResultExtensions).Assembly;
        var actionsWith501 = ControllerActions(apiAssembly)
            .Where(Declares501Response)
            .Select(FormatControllerOperationKey)
            .ToArray();
        var blockedActions = actionsWith501
            .Where(operationKey => !IsPermittedOpenStage501(operationKey, OpenStageTemporary501Routes, closedStages))
            .Order(StringComparer.Ordinal)
            .ToArray();
        Assert.Empty(blockedActions);

        var openApiPath = Path.Combine(SolutionRoot.FullPath, "docs", "contracts", "openapi.json");
        var openApiJson = File.ReadAllText(openApiPath);
        var contractViolations = FindDisallowedOpenApi501Operations(openApiJson, OpenStageTemporary501Routes, closedStages);
        Assert.Empty(contractViolations);
    }

    [Fact]
    public void Detector_rejects_501_on_connected_actions_and_closed_stage_contracts()
    {
        var connectedWithResidual501 = typeof(FixtureController).GetMethod(nameof(FixtureController.ConnectedResidual501))!;
        var pendingPlaceholder501 = typeof(FixtureController).GetMethod(nameof(FixtureController.PendingPlaceholder501))!;
        var connectedClean = typeof(FixtureController).GetMethod(nameof(FixtureController.ConnectedClean))!;

        var reachesNotImplemented = ActionsReachingNotImplementedError(
            typeof(ClosedStageNo501ContractTests).Assembly,
            [connectedWithResidual501, pendingPlaceholder501, connectedClean]);

        Assert.NotNull(FindConnectedAction501Violation(connectedWithResidual501, reachesNotImplemented.Contains(connectedWithResidual501)));
        Assert.Null(FindConnectedAction501Violation(pendingPlaceholder501, reachesNotImplemented.Contains(pendingPlaceholder501)));
        Assert.Null(FindConnectedAction501Violation(connectedClean, reachesNotImplemented.Contains(connectedClean)));

        const string sampleOpenApi = """
            {
              "paths": {
                "/api/organization/whatsapp/conversations/{id}/forms": {
                  "get": {
                    "responses": {
                      "200": { "description": "OK" },
                      "501": { "description": "Not Implemented" }
                    }
                  }
                },
                "/api/organization/future/items": {
                  "post": {
                    "responses": {
                      "201": { "description": "Created" },
                      "501": { "description": "Not Implemented" }
                    }
                  }
                }
              }
            }
            """;

        var temporaryMap = new Dictionary<string, int>(StringComparer.Ordinal)
        {
            ["GET /api/organization/whatsapp/conversations/{id}/forms"] = 17,
            ["POST /api/organization/future/items"] = 99,
        };
        HashSet<int> closed = [17];

        var violations = FindDisallowedOpenApi501Operations(sampleOpenApi, temporaryMap, closed);
        Assert.Equal(["GET /api/organization/whatsapp/conversations/{id}/forms"], violations);
    }

    [Fact]
    public void Only_real_stubs_on_the_open_stage_list_are_temporarily_exempt()
    {
        var connected = typeof(FixtureController).GetMethod(nameof(FixtureController.ConnectedResidual501))!;
        var stub = typeof(FixtureController).GetMethod(nameof(FixtureController.PendingPlaceholder501))!;
        var inheritedStub = typeof(InheritedFixtureController).GetMethod(nameof(InheritedFixtureController.Get))!;
        var entries = new Dictionary<string, int>(StringComparer.Ordinal)
        {
            ["GET /api/fixtures/connected-residual"] = 99,
            ["GET /api/fixtures/pending"] = 99,
            ["GET /api/fixtures/inherited/{id}"] = 99,
        };

        var actual = TemporaryPlaceholderOperationKeys(typeof(FixtureController).Assembly, [connected, stub, inheritedStub], entries, new HashSet<int>());
        Assert.Equal(["GET /api/fixtures/inherited/{id}", "GET /api/fixtures/pending"], actual.Order(StringComparer.Ordinal));
        Assert.Empty(TemporaryPlaceholderOperationKeys(typeof(FixtureController).Assembly, [stub, inheritedStub], entries, new HashSet<int> { 99 }));
    }

    private static MethodInfo[] ControllerActions(Assembly apiAssembly) =>
        apiAssembly.GetTypes()
            .Where(type => type is { IsAbstract: false } && type.IsSubclassOf(typeof(ControllerBase)))
            .SelectMany(type => type.GetMethods(BindingFlags.Instance | BindingFlags.Public))
            .Where(method => method.GetCustomAttributes<HttpMethodAttribute>(inherit: true).Any())
            .ToArray();

    private static HashSet<string> TemporaryPlaceholderOperationKeys(Assembly assembly, MethodInfo[] actions,
        IReadOnlyDictionary<string, int> temporaryByOperation, IReadOnlySet<int> closedStages) =>
        ActionsReachingNotImplementedError(assembly, actions)
            .Where(Declares501Response)
            .Select(FormatControllerOperationKey)
            .Where(key => IsPermittedOpenStage501(key, temporaryByOperation, closedStages))
            .ToHashSet(StringComparer.Ordinal);

    private static HashSet<MethodInfo> ActionsReachingNotImplementedError(
        Assembly assembly,
        IEnumerable<MethodInfo> actions)
    {
        using var resolver = CallSites.CreateResolver(assembly);
        using var module = ModuleDefinition.ReadModule(assembly.Location, new ReaderParameters { AssemblyResolver = resolver });

        var reached = new HashSet<MethodInfo>();
        foreach (var action in actions)
        {
            if (module.LookupToken(action.MetadataToken) is MethodDefinition definition
                && ReachesNotImplementedField(module, definition, []))
            {
                reached.Add(action);
            }
        }

        return reached;
    }

    private static bool ReachesNotImplementedField(
        ModuleDefinition module,
        MethodDefinition method,
        HashSet<MethodDefinition> visited)
    {
        var bodyMethod = CallSites.StateMachineMoveNext(method) ?? method;
        if (!visited.Add(bodyMethod) || !bodyMethod.HasBody)
        {
            return false;
        }

        foreach (var instruction in bodyMethod.Body.Instructions)
        {
            if (instruction.Operand is FieldReference field
                && field.DeclaringType.FullName == ContractErrorsType
                && field.Name == nameof(ContractErrors.NotImplemented))
            {
                return true;
            }

            if (instruction.Operand is MethodReference called
                && called.DeclaringType.Scope == module
                && called.Resolve() is { } callee
                && !callee.DeclaringType.IsInterface
                && ReachesNotImplementedField(module, callee, visited))
            {
                return true;
            }
        }

        return false;
    }

    private static bool Declares501Response(MethodInfo method) =>
        method.GetCustomAttributes<ProducesResponseTypeAttribute>(inherit: true)
            .Any(attribute => attribute.StatusCode == StatusCodes.Status501NotImplemented);

    private static string? FindConnectedAction501Violation(MethodInfo action, bool reachesNotImplemented) =>
        Declares501Response(action) && !reachesNotImplemented
            ? $"{action.DeclaringType?.FullName}.{action.Name}"
            : null;

    private static bool IsPermittedOpenStage501(
        string operationKey,
        IReadOnlyDictionary<string, int> temporaryByOperation,
        IReadOnlySet<int> closedStages) =>
        temporaryByOperation.TryGetValue(operationKey, out var stage) && !closedStages.Contains(stage);

    private static string FormatControllerOperationKey(MethodInfo action)
    {
        var httpAttribute = action.GetCustomAttributes<HttpMethodAttribute>(inherit: true).First();
        var verb = httpAttribute.HttpMethods.First().ToUpperInvariant();
        var controllerRoute = action.ReflectedType?
            .GetCustomAttributes<RouteAttribute>(inherit: true)
            .FirstOrDefault()?.Template?.Trim('/') ?? string.Empty;
        var actionRoute = httpAttribute.Template?.Trim('/') ?? string.Empty;
        var combined = string.Join(
            '/',
            new[] { controllerRoute, actionRoute }.Where(segment => !string.IsNullOrEmpty(segment)));
        var normalized = "/" + RemoveRouteConstraints(combined);
        return $"{verb} {normalized}";
    }

    private static string RemoveRouteConstraints(string routeTemplate)
    {
        // Convierte {id:guid} -> {id} para coincidir con las rutas exportadas en openapi.json.
        var builder = new System.Text.StringBuilder(routeTemplate.Length);
        var insideParameter = false;
        var skippingConstraint = false;
        foreach (var ch in routeTemplate)
        {
            if (ch == '{')
            {
                insideParameter = true;
                skippingConstraint = false;
                builder.Append(ch);
            }
            else if (ch == '}')
            {
                insideParameter = false;
                skippingConstraint = false;
                builder.Append(ch);
            }
            else if (insideParameter && ch == ':')
            {
                skippingConstraint = true;
            }
            else if (!skippingConstraint)
            {
                builder.Append(ch);
            }
        }

        return builder.ToString();
    }

    private static string[] FindDisallowedOpenApi501Operations(
        string openApiJson,
        IReadOnlyDictionary<string, int> temporaryByOperation,
        IReadOnlySet<int> closedStages)
    {
        using var document = JsonDocument.Parse(openApiJson);
        if (!document.RootElement.TryGetProperty("paths", out var paths))
        {
            return [];
        }

        var violations = new List<string>();
        foreach (var pathEntry in paths.EnumerateObject())
        {
            foreach (var operationEntry in pathEntry.Value.EnumerateObject())
            {
                if (operationEntry.Value.ValueKind != JsonValueKind.Object
                    || !operationEntry.Value.TryGetProperty("responses", out var responses)
                    || !responses.TryGetProperty("501", out _))
                {
                    continue;
                }

                var key = $"{operationEntry.Name.ToUpperInvariant()} {pathEntry.Name}";
                if (!IsPermittedOpenStage501(key, temporaryByOperation, closedStages))
                {
                    violations.Add(key);
                }
            }
        }

        return [.. violations.Order(StringComparer.Ordinal)];
    }

    [Route("api/fixtures")]
    private sealed class FixtureController : ControllerBase
    {
        [HttpGet("connected-residual")]
        [ProducesProblem(StatusCodes.Status501NotImplemented)]
        public OkResult ConnectedResidual501() => Ok();

        [HttpGet("pending")]
        [ProducesProblem(StatusCodes.Status501NotImplemented)]
        public IActionResult PendingPlaceholder501() =>
            Result.Failure(ContractErrors.NotImplemented).ToActionResult(this);

        [HttpGet("connected-clean")]
        [ProducesResponseType(StatusCodes.Status200OK)]
        public OkResult ConnectedClean() => Ok();
    }

    private abstract class FixtureControllerBase : ControllerBase
    {
        [HttpGet("{id:guid}")]
        [ProducesProblem(StatusCodes.Status501NotImplemented)]
        public IActionResult Get() => Result.Failure(ContractErrors.NotImplemented).ToActionResult(this);
    }

    [Route("api/fixtures/inherited")]
    private sealed class InheritedFixtureController : FixtureControllerBase;
}
