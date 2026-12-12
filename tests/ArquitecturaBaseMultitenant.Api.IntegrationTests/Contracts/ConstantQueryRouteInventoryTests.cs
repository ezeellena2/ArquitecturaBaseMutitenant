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
    private const int BaselineCeiling = 88;

    private const string Pending = "Pendiente: sin prueba de consultas constantes.";

    /// <summary>
    /// Las rutas paginadas sin prueba el 2026-12-12, con su motivo. Solo baja. Una de un módulo retirado deja de contar.
    /// </summary>
    private static readonly Dictionary<string, string> Baseline = new(StringComparer.Ordinal)
    {
        ["GET /api/companies/{companyId}/candidates/paged"] = Pending,
        ["GET /api/companies/{companyId}/roles/paged"] = Pending,
        ["GET /api/directory"] = Pending,
        ["GET /api/me/assistant/conversations"] = Pending,
        ["GET /api/me/whatsapp/chats"] = Pending,
        ["GET /api/me/whatsapp/conversations"] = Pending,
        ["GET /api/organization/assistant/conversations"] = Pending,
        ["GET /api/organization/forms/catalogs/sample-contacts"] = Pending,
        ["GET /api/organization/forms/catalogs/sample-members"] = Pending,
        ["GET /api/organization/forms/catalogs/sources/contacts/tags"] = Pending,
        ["GET /api/organization/forms/catalogs/sources/members/companies"] = Pending,
        ["GET /api/organization/forms/catalogs/sources/members/roles"] = Pending,
        ["GET /api/organization/forms/catalogs/{id}/items"] = Pending,
        ["GET /api/organization/forms/catalogs/{id}/used-by"] = Pending,
        ["GET /api/organization/forms/entry"] = Pending,
        ["GET /api/organization/forms/missing"] = Pending,
        ["GET /api/organization/forms/overview"] = Pending,
        ["GET /api/organization/forms/pending"] = Pending,
        ["GET /api/organization/forms/person-data"] = Pending,
        ["GET /api/organization/forms/person-data/catalogs"] = Pending,
        ["GET /api/organization/forms/person-data/options"] = Pending,
        ["GET /api/organization/forms/person-data/values"] = Pending,
        ["GET /api/organization/forms/person-data/{id}/options"] = Pending,
        ["GET /api/organization/forms/template-categories"] = Pending,
        ["GET /api/organization/forms/templates"] = Pending,
        ["GET /api/organization/forms/{id}/approvals"] = Pending,
        ["GET /api/organization/forms/{id}/entry/questions/{fieldId}/options"] = Pending,
        ["GET /api/organization/forms/{id}/own-records/{recordId}/correction/questions/{fieldId}/options"] = Pending,
        ["GET /api/organization/forms/{id}/own-records/{recordId}/history"] = Pending,
        ["GET /api/organization/forms/{id}/reading/examples"] = Pending,
        ["GET /api/organization/forms/{id}/records/{recordId}/correction/questions/{fieldId}/options"] = Pending,
        ["GET /api/organization/forms/{id}/records/{recordId}/history"] = Pending,
        ["GET /api/organization/forms/{id}/rules/options/members"] = Pending,
        ["GET /api/organization/forms/{id}/rules/options/roles"] = Pending,
        ["GET /api/organization/forms/{id}/rules/options/templates"] = Pending,
        ["GET /api/organization/forms/{id}/rules/questions/{fieldId}/options"] = Pending,
        ["GET /api/organization/forms/{id}/rules/revisions"] = Pending,
        ["GET /api/organization/forms/{id}/suggestions/options/forms"] = Pending,
        ["GET /api/organization/forms/{id}/suggestions/options/questions/{fieldId}/options"] = Pending,
        ["GET /api/organization/forms/{id}/suggestions/revisions"] = Pending,
        ["GET /api/organization/integrations"] = Pending,
        ["GET /api/organization/integrations/companies"] = Pending,
        ["GET /api/organization/integrations/roles"] = Pending,
        ["GET /api/organization/integrations/{id}/feedback"] = Pending,
        ["GET /api/organization/settings/domains/paged"] = Pending,
        ["GET /api/organization/whatsapp/assistant/agent/form-options"] = Pending,
        ["GET /api/organization/whatsapp/assistant/agents"] = Pending,
        ["GET /api/organization/whatsapp/broadcasts/tags"] = Pending,
        ["GET /api/organization/whatsapp/broadcasts/template-options"] = Pending,
        ["GET /api/organization/whatsapp/contacts/tags"] = Pending,
        ["GET /api/organization/whatsapp/contacts/{id}/broadcasts"] = Pending,
        ["GET /api/organization/whatsapp/contacts/{id}/conversations"] = Pending,
        ["GET /api/organization/whatsapp/customers/conversations/{id}/template-options"] = Pending,
        ["GET /api/organization/whatsapp/customers/conversations/{id}/transfer-options/people"] = Pending,
        ["GET /api/organization/whatsapp/customers/conversations/{id}/transfer-options/teams"] = Pending,
        ["GET /api/organization/whatsapp/customers/inbox-teams"] = Pending,
        ["GET /api/organization/whatsapp/internal/conversations/{id}/template-options"] = Pending,
        ["GET /api/organization/whatsapp/internal/conversations/{id}/transfer-options/people"] = Pending,
        ["GET /api/organization/whatsapp/internal/conversations/{id}/transfer-options/teams"] = Pending,
        ["GET /api/organization/whatsapp/internal/inbox-teams"] = Pending,
        ["GET /api/organization/whatsapp/numbers/company-options"] = Pending,
        ["GET /api/organization/whatsapp/teams"] = Pending,
        ["GET /api/organization/whatsapp/teams/member-options"] = Pending,
        ["GET /api/organization/whatsapp/unanswered-topics"] = Pending,
        ["GET /api/platform/assistant/conversations"] = Pending,
        ["GET /api/platform/assistant/models"] = Pending,
        ["GET /api/platform/audit"] = Pending,
        ["GET /api/platform/audit/organizations/paged"] = Pending,
        ["GET /api/platform/forms/template-categories"] = Pending,
        ["GET /api/platform/forms/templates"] = Pending,
        ["GET /api/platform/forms/templates/{id}/versions"] = Pending,
        ["GET /api/platform/recoveries/paged"] = Pending,
        ["GET /api/platform/tenants/{id}/domains/paged"] = Pending,
        ["GET /api/platform/tenants/{id}/history"] = Pending,
        ["GET /api/platform/tenants/{tenantId}/integrations"] = Pending,
        ["GET /api/platform/tenants/{tenantId}/integrations/companies"] = Pending,
        ["GET /api/platform/tenants/{tenantId}/integrations/roles"] = Pending,
        ["GET /api/platform/whatsapp/conversations/{id}/template-options"] = Pending,
        ["GET /api/platform/whatsapp/conversations/{id}/transfer-options/people"] = Pending,
        ["GET /api/platform/whatsapp/conversations/{id}/transfer-options/teams"] = Pending,
        ["GET /api/platform/whatsapp/inbox-teams"] = Pending,
        ["GET /api/platform/whatsapp/teams"] = Pending,
        ["GET /api/platform/whatsapp/teams/member-options"] = Pending,
        ["POST /api/organization/forms/documents/options/senders"] = Pending,
        ["POST /api/organization/forms/documents/search"] = Pending,
        ["POST /api/organization/forms/{id}/own-records/facet-options"] = Pending,
        ["POST /api/organization/forms/{id}/own-records/search"] = Pending,
        ["POST /api/organization/forms/{id}/records/facet-options"] = Pending,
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
              "/e":{"get":{"responses":{"200":{"content":{"application/json":{"schema":{"$ref":"#/components/schemas/Row"}}}}}}}
            },"components":{"schemas":{
              "PagedResultOfRow":{"properties":{"items":{"type":"array"},"totalCount":{"type":"integer"}}},
              "Feed":{"properties":{"items":{"type":"array"},"nextCursor":{"type":["null","string"]},"hasMore":{"type":"boolean"}}},
              "Row":{"properties":{"items":{"type":"array"},"name":{"type":"string"}}}
            }}}
            """);

        Assert.Equal(["GET /a", "GET /b", "POST /c/search"], PagedRoutes(contract.RootElement).Order(StringComparer.Ordinal));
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
        return name is not null && schemas.GetProperty(name).TryGetProperty("properties", out var properties)
            && properties.TryGetProperty("items", out _)
            && new[] { "totalCount", "hasNext", "nextCursor", "hasMore" }.Any(key => properties.TryGetProperty(key, out _));
    }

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
