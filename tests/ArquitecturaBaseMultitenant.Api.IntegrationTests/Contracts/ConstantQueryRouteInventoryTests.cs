using System.Reflection;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Contracts;

/// <summary>
/// Toda ruta que devuelve una colección paginada (<c>PagedResult</c>, <c>CursorResult</c> o un sobre igual) tiene su prueba
/// de consultas constantes (<c>docs/rules/rendimiento.md</c>, punto 2): un test con <see cref="ConstantQueryRouteAttribute"/>
/// que la mide con <see cref="ConstantQueryCount"/>. Las que no la tenían al nacer este inventario están en
/// <see cref="Baseline"/>, que solo baja: una ruta nueva sin prueba rompe, y una que sale de la línea base no vuelve.
/// Las rutas salen de <c>docs/contracts/openapi.json</c>, que <c>OpenApiContractTests</c> compara con la Api.
/// </summary>
public sealed class ConstantQueryRouteInventoryTests
{
    /// <summary>El techo de <see cref="Baseline"/>: baja a su cantidad nueva en el mismo commit que saca una ruta.</summary>
    private const int BaselineCeiling = 0;

    private const string Pending = "Pendiente: sin prueba de consultas constantes.";

    /// <summary>
    /// Las rutas paginadas sin prueba el 2026-12-12, con su motivo. Solo baja. Una de un módulo retirado deja de contar.
    /// </summary>
    private static readonly Dictionary<string, string> Baseline = new(StringComparer.Ordinal)
    {
    };

    [Fact]
    public void Every_paged_route_measures_its_query_count_or_is_in_the_shrinking_baseline()
    {
        var routes = PagedRoutes(Contract());
        var covered = CoveredRoutes();

        // Que el detector vea los sobres de hoy: si deja de verlos, el test pasaría callado.
        Assert.Contains("GET /api/users/paged", routes);
        Assert.Contains("GET /api/organization/audit", routes);
        Assert.Contains("GET /api/platform/audit", routes);

        var failures = new List<string>();
        failures.AddRange(routes.Where(route => !covered.ContainsKey(route) && !Baseline.ContainsKey(route))
            .Select(route => $"{route} pagina y no mide sus consultas: sumá un test con [ConstantQueryRoute(\"{route}\")] "
                + "que use ConstantQueryCount. La línea base no se agranda."));
        failures.AddRange(covered.Where(entry => !routes.Contains(entry.Key))
            .Select(entry => $"{entry.Value} declara {entry.Key}, que no es una ruta paginada del contrato."));
        failures.AddRange(Baseline.Keys.Where(covered.ContainsKey)
            .Select(route => $"{route} ya mide sus consultas en {covered[route]}: sacala de la línea base y bajá BaselineCeiling."));
        failures.AddRange(Baseline.Where(entry => string.IsNullOrWhiteSpace(entry.Value))
            .Select(entry => $"{entry.Key} está en la línea base sin motivo."));
        if (Baseline.Count > BaselineCeiling)
            failures.Add($"La línea base tiene {Baseline.Count} rutas y el techo es {BaselineCeiling}: solo baja.");
        else if (Baseline.Count < BaselineCeiling)
            failures.Add($"La línea base bajó a {Baseline.Count}: dejá BaselineCeiling en {Baseline.Count}.");

        Assert.True(failures.Count == 0, string.Join(Environment.NewLine, failures));
    }

    [Fact]
    public void Detector_finds_paged_and_cursor_envelopes_in_reads_and_skips_plain_lists()
    {
        using var contract = JsonDocument.Parse("""
            {"paths":{
              "/a":{"get":{"responses":{"200":{"content":{"application/json":{"schema":{"$ref":"#/components/schemas/PagedResultOfRow"}}}}}}},
              "/b":{"get":{"responses":{"200":{"content":{"application/json":{"schema":{"$ref":"#/components/schemas/Feed"}}}}}}},
              "/c/search":{"post":{"responses":{"200":{"content":{"application/json":{"schema":{"anyOf":[{"$ref":"#/components/schemas/PagedResultOfRow"}]}}}}}}},
              "/d":{"get":{"responses":{"200":{"content":{"application/json":{"schema":{"type":"array","items":{"$ref":"#/components/schemas/Row"}}}}}}}},
              "/f":{"get":{"responses":{"200":{"content":{"application/json":{"schema":{"$ref":"#/components/schemas/Inbox"}}}}}}},
              "/e":{"get":{"responses":{"200":{"content":{"application/json":{"schema":{"$ref":"#/components/schemas/Row"}}}}}}}
            },"components":{"schemas":{
              "PagedResultOfRow":{"properties":{"items":{"type":"array"},"totalCount":{"type":"integer"}}},
              "Feed":{"properties":{"items":{"type":"array"},"nextCursor":{"type":["null","string"]},"hasMore":{"type":"boolean"}}},
              "Inbox":{"properties":{"requests":{"$ref":"#/components/schemas/Feed"},"openCount":{"type":"integer"}}},
              "Row":{"properties":{"items":{"type":"array"},"name":{"type":"string"}}}
            }}}
            """);

        Assert.Equal(["GET /a", "GET /b", "GET /f", "POST /c/search"], PagedRoutes(contract.RootElement).Order(StringComparer.Ordinal));
    }

    private static HashSet<string> PagedRoutes(JsonElement contract)
    {
        var schemas = contract.GetProperty("components").GetProperty("schemas");
        var routes = new HashSet<string>(StringComparer.Ordinal);
        foreach (var path in contract.GetProperty("paths").EnumerateObject())
            foreach (var operation in path.Value.EnumerateObject())
                if (operation.Value.TryGetProperty("responses", out var responses)
                    && responses.EnumerateObject().Any(response => response.Name.StartsWith('2') && IsPagedEnvelope(response.Value, schemas)))
                    routes.Add($"{operation.Name.ToUpperInvariant()} {path.Name}");
        return routes;
    }

    // Un sobre de página: sus filas en «items» y cómo seguir (total, página siguiente o cursor).
    private static bool IsPagedEnvelope(JsonElement response, JsonElement schemas)
    {
        if (!response.TryGetProperty("content", out var content) || !content.TryGetProperty("application/json", out var json)) return false;
        var name = Reference(json.GetProperty("schema"));
        if (name is null || !schemas.GetProperty(name).TryGetProperty("properties", out var properties)) return false;
        // La bandeja entrega los totales por fuera de la página de pedidos.
        if (properties.TryGetProperty("requests", out var requests) && Reference(requests) is { } page
            && schemas.GetProperty(page).TryGetProperty("properties", out var nested) && IsPage(nested)) return true;
        return IsPage(properties);
    }

    private static bool IsPage(JsonElement properties) =>
        properties.TryGetProperty("items", out _)
            && new[] { "totalCount", "hasNext", "nextCursor", "hasMore" }.Any(key => properties.TryGetProperty(key, out _));

    private static string? Reference(JsonElement schema)
    {
        if (schema.TryGetProperty("$ref", out var reference)) return reference.GetString()!.Split('/')[^1];
        foreach (var composition in new[] { "anyOf", "oneOf", "allOf" })
            if (schema.TryGetProperty(composition, out var variants))
                foreach (var variant in variants.EnumerateArray())
                    if (Reference(variant) is { } name) return name;
        return null;
    }

    private static Dictionary<string, string> CoveredRoutes() => typeof(ConstantQueryRouteInventoryTests).Assembly.GetTypes()
        .SelectMany(type => type.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly))
        .SelectMany(method => method.GetCustomAttributes<ConstantQueryRouteAttribute>()
            .Select(attribute => (attribute.Route, Test: $"{method.DeclaringType!.Name}.{method.Name}")))
        .GroupBy(item => item.Route, StringComparer.Ordinal)
        .ToDictionary(group => group.Key, group => string.Join(", ", group.Select(item => item.Test)), StringComparer.Ordinal);

    private static JsonElement Contract()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "ArquitecturaBaseMultitenant.slnx")))
            directory = directory.Parent;
        Assert.NotNull(directory);
        using var document = JsonDocument.Parse(File.ReadAllText(Path.Combine(directory.FullName, "docs", "contracts", "openapi.json")));
        return document.RootElement.Clone();
    }
}
