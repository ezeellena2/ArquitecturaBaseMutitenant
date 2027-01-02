using System.Reflection;
using ArquitecturaBaseMultitenant.Api.Tenancy;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.ArchitectureTests;

/// <summary>E1b, B4. Compara cada acceso con el catálogo y, por separado, cada escritura Business con los adaptadores MCP.</summary>
public sealed class CapabilityCoverageTests
{
    private static readonly StringComparer Routes = StringComparer.OrdinalIgnoreCase;
    private static readonly string DirectoryPath = Path.Combine(SolutionRoot.FullPath, "tests",
        "ArquitecturaBaseMultitenant.ArchitectureTests", "CapabilityCoverage");

    [Theory]
    [InlineData(Access.Business, 283)]
    [InlineData(Access.Platform, 103)]
    public void Every_route_is_declared_explained_or_in_the_closed_backlog(Access access, int maximum)
    {
        var routes = CapabilityDeclarationTests.HttpRoutesFor(access).ToHashSet(Routes);
        var pending = Rows(Path.Combine(DirectoryPath, "pendientes.tsv")).Select(line => line.Split('\t')).ToArray();
        Assert.All(pending, row => Assert.True(row.Length == 2 && row[0] is "Business" or "Platform"));
        var baseline = pending.Where(row => row[0] == access.ToString()).Select(row => row[1]).ToArray();
        Assert.NotEmpty(routes);
        Assert.True(baseline.Length <= maximum, $"La lista de partida de {access} solo puede disminuir.");
        Assert.Distinct(baseline, Routes);
        var errors = Violations(routes, CapabilityDeclarationTests.DeclaredRoutesFor(access), Exceptions(), baseline);
        Assert.Empty(errors);
    }

    [Theory]
    [InlineData("GET api/organization/example")]
    [InlineData("GET api/platform/example")]
    [InlineData("PUT api/platform/example")]
    public void New_routes_need_coverage_and_resolved_debt_must_be_removed(string route)
    {
        var mcpOnly = new[] { new ExceptionRow(route, "mcp") };
        Assert.Single(Violations([route], [], mcpOnly, []));
        Assert.Single(Violations([route], [route], [], [route]));
        Assert.Single(Violations([], [], [], [route]));
        Assert.Empty(Violations([route], [], [new ExceptionRow(route, "todos")], []));
    }

    [Theory]
    [InlineData("GET api/platform/example\ttodos\t ")]
    [InlineData("GET api/platform/example\ttodos\tPendiente")]
    [InlineData("GET api/platform/example\ttodos\tFalta programarlo")]
    [InlineData("GET api/platform/example\tdesconocido\tmotivo")]
    [InlineData("GET api/platform/example\tmcp")]
    [InlineData("POST api/organization/example\tmcp\tKAN-334: pendiente")]
    public void An_invalid_exception_cannot_cover_a_route(string line) =>
        Assert.Throws<InvalidDataException>(() => ParseException(line, []));

    [Fact]
    public void Temporary_exclusions_require_a_real_placeholder_and_expire_when_connected()
    {
        const string route = "POST api/organization/example/{id}";
        const string line = route + "\ttodos\tK1 (501): No ofrece el alta hasta que guarde el pedido.";
        var placeholder = ParseException(line, [route]);
        Assert.Single(Violations([route], [], [], []));
        Assert.Empty(Violations([route], [], [placeholder], []));
        Assert.Empty(CountedMcpExemptions([placeholder]));
        Assert.Throws<InvalidDataException>(() => ParseException(line, []));
        Assert.Throws<InvalidDataException>(() => ParseException(line, ["GET api/organization/example/{id}"]));
    }

    [Theory]
    [InlineData("GET api/platform/example\ttodos\tK1 (501):")]
    [InlineData("GET api/platform/example\ttodos\tK1 (501): Pendiente")]
    [InlineData("GET api/platform/example\tmcp\tK1 (501): Requiere una persona.")]
    [InlineData("GET api/platform/example\twhatsapp\tK1 (501): Requiere una persona.")]
    public void A_placeholder_requires_an_all_channel_explanation(string line) =>
        Assert.Throws<InvalidDataException>(() => ParseException(line, ["GET api/platform/example"]));

    [Fact]
    public void A_temporary_row_does_not_discount_other_MCP_exemptions_for_the_same_write()
    {
        const string route = "POST api/organization/example";
        var temporary = ParseException(route + "\ttodos\tK1 (501): Requiere el alta habilitada.", [route]);
        var mcp = ParseException(route + "\tmcp\tLa firma requiere a la persona en pantalla.", [route]);
        var permanent = ParseException(route + "\ttodos\tLa firma requiere a la persona en pantalla.", [route]);
        Assert.Equal(route, Assert.Single(CountedMcpExemptions([temporary, mcp])));
        Assert.Equal(route, Assert.Single(CountedMcpExemptions([permanent])));
    }

    [Fact]
    public void Exclusions_apply_to_existing_routes_and_cannot_hide_declarations()
    {
        var entries = Exceptions();
        Assert.Distinct(entries.Select(row => $"{row.Route}\t{row.Channel}"), Routes);
        var excluded = entries.Where(row => row.Channel == "todos").Select(row => row.Route).ToArray();
        var accesses = new[] { Access.Business, Access.Platform };
        Assert.Empty(excluded.Except(accesses.SelectMany(CapabilityDeclarationTests.HttpRoutesFor), Routes));
        Assert.Empty(excluded.Intersect(accesses.SelectMany(CapabilityDeclarationTests.DeclaredRoutesFor), Routes));
    }

    [Fact]
    public void Every_business_write_has_a_mcp_writer_or_a_specific_reason_on_the_closed_list()
    {
        var business = AssistantActionDeclarationTests.BusinessWrites().ToHashSet(Routes);
        var actions = AssistantActionDeclarationTests.BusinessActionRoutes().ToHashSet(Routes);
        var covered = McpWriters();
        var entries = Exceptions();
        Assert.True(entries.Count(row => row.Channel == "pendiente-mcp") <= 59,
            "Los adaptadores MCP pendientes solo pueden disminuir.");
        var mcpRows = entries.Where(row => row.Channel != "whatsapp" && !row.Route.Contains(" api/platform/", StringComparison.OrdinalIgnoreCase)
                && (row.Channel != "todos" || business.Contains(row.Route)))
            .ToArray();
        var exemptions = mcpRows.Select(row => row.Route).ToHashSet(Routes);

        Assert.NotEmpty(covered);
        var httpOnlyRoutes = WhatsAppAttachmentRoutes().Concat(FormEntryRoutes()).Concat(FormWorkflowRoutes())
            .Concat(FormDocumentReviewRoutes()).Concat(AssistantChannelRoutes()).Concat(HelpdeskPersonalWrites())
            .Append("POST api/organization/modules/{key}/requests")
            .Append("DELETE api/organization/modules/requests/{id}")
            // E2: cada persona decide con su sesión sobre su WhatsApp, y una credencial no decide por ella.
            .Append("PUT api/me/whatsapp/assistant")
            .Append("DELETE api/organization/whatsapp/members/{memberid}/assistant")
            .Append("POST api/me/data-export")
            // Marca, entrega 2: el logo y el ícono se cambian mirando cómo quedan.
            .Append("PUT api/organization/brand/images/{kind}")
            .Append("DELETE api/organization/brand/images/{kind}")
            .Append("POST api/organization/brand/images/{kind}/previous")
            .Append("DELETE api/organization/brand/images/{kind}/previous")
            .Append("DELETE api/organization/forms/catalogs/{id}/deletion")
            .Append("POST api/organization/whatsapp/broadcasts/{id}/reschedule").ToHashSet(Routes);
        Assert.All(httpOnlyRoutes, route => Assert.Contains(route, exemptions));
        Assert.True(CountedMcpExemptions(mcpRows).Except(httpOnlyRoutes, Routes).Count() <= 105,
            "The historical MCP exception list may only shrink.");
        Assert.All(covered, route =>
        {
            Assert.Contains(route, business);
            Assert.Contains(route, actions);
        });
        Assert.Empty(exemptions.Intersect(covered, Routes));
        Assert.Empty(exemptions.Except(business, Routes));
        var gaps = business.Except(covered, Routes).Except(exemptions, Routes)
            .Except(ClosedStageNo501ContractTests.TemporaryPlaceholdersWithoutLeadingSlash(), Routes)
            .Order(Routes).ToArray();
        Assert.True(gaps.Length == 0, string.Join(Environment.NewLine, gaps));
    }

    // Se descuenta la fila temporal antes de agrupar por ruta. Una excepción MCP propia sigue contando.
    private static IEnumerable<string> CountedMcpExemptions(IEnumerable<ExceptionRow> rows) =>
        rows.Where(row => !row.Temporary).Select(row => row.Route).Distinct(Routes);

    internal static HashSet<string> McpWriters()
    {
        var api = typeof(AccessAttribute).Assembly;
        var writer = api.GetType("ArquitecturaBaseMultitenant.Api.Mcp.IMcpActionWriter", throwOnError: true)!;
        var routes = writer.GetProperty("SaveRoutes")!;
        return api.GetTypes().Where(type => !type.IsAbstract && writer.IsAssignableFrom(type))
            .SelectMany(type =>
            {
                var ctor = type.GetConstructors(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance).Single();
                var value = ctor.Invoke(new object?[ctor.GetParameters().Length]);
                return (IReadOnlyList<string>)routes.GetValue(value)!;
            }).ToHashSet(Routes);
    }

    // S2, S2b y S4. La participación, los avisos y las decisiones sobre el pedido son personales.
    private static IReadOnlyList<string> HelpdeskPersonalWrites() =>
    [
        "POST api/organization/helpdesk/requests/similar/search",
        "POST api/organization/helpdesk/videos",
        "PUT api/organization/helpdesk/videos/{grantid}/blocks/{n}",
        "POST api/organization/helpdesk/videos/{grantid}/complete",
        "POST api/organization/helpdesk/requests/{id}/captures/{fileid}/playback",
        "POST api/organization/helpdesk/requests/{id}/joins",
        "POST api/organization/helpdesk/requests/{id}/replies",
        "POST api/organization/helpdesk/requests/{id}/confirmation",
        "PUT api/organization/helpdesk/requests/{id}/seen",
        "PUT api/organization/helpdesk/notice-preferences",
        "PUT api/organization/helpdesk/requests/{id}/mute",
        "POST api/organization/helpdesk/requests/{id}/refresh",
        "DELETE api/organization/helpdesk/requests/{id}",
    ];

    private static HashSet<string> WhatsAppAttachmentRoutes()
    {
        var action = typeof(ArquitecturaBaseMultitenant.Api.Modules.WhatsApp.Controllers.WhatsAppConversationsControllerBase)
            .GetMethod("SendAttachment")!;
        Assert.Contains(action.GetParameters(), parameter => parameter.GetCustomAttribute<Microsoft.AspNetCore.Mvc.FromFormAttribute>() is not null);
        Assert.Equal("multipart/form-data", Assert.Single(action.GetCustomAttribute<Microsoft.AspNetCore.Mvc.ConsumesAttribute>()!.ContentTypes));
        return new(Routes)
        {
            "POST api/organization/whatsapp/customers/conversations/{id}/attachments",
            "POST api/organization/whatsapp/internal/conversations/{id}/attachments",
        };
    }

    // E20: la carga multipart es interactiva y las consultas propias se identifican con el usuario de la sesión.
    private static IReadOnlyList<string> FormEntryRoutes() =>
    [
        "POST api/organization/forms/{id}/records",
        "POST api/organization/forms/{id}/own-records/search",
        "POST api/organization/forms/{id}/own-records/facets",
        "POST api/organization/forms/{id}/own-records/facet-options",
        "POST api/organization/forms/{id}/own-records/{recordid}/navigation",
    ];

    // E21: las definiciones son estructuras completas y el flujo de respuestas conserva a la persona que toma la decisión.
    private static IReadOnlyList<string> FormWorkflowRoutes() =>
    [
        "PUT api/organization/forms/{id}/rules",
        "PUT api/organization/forms/{id}/pdf-design",
        "POST api/organization/forms/{id}/pdf-design/preview",
        "POST api/organization/forms/{id}/records/{recordid}/decision",
        "POST api/organization/forms/{id}/records/{recordid}/corrections",
        "POST api/organization/forms/{id}/records/{recordid}/void",
        "POST api/organization/forms/{id}/own-records/{recordid}/corrections",
        "POST api/organization/forms/{id}/own-records/{recordid}/void",
        "POST api/organization/forms/{id}/records/{recordid}/executions/{executionid}/retry",
        "POST api/organization/forms/{id}/records/{recordid}/executions/{executionid}/recipients/{recipientid}/retry",
        "POST api/organization/forms/templates/{id}/use",
        "POST api/organization/forms/catalogs/{id}/approval",
    ];

    // E25: las consultas llevan filtros privados y las decisiones conservan a la persona de la bandeja o del chat.
    private static IReadOnlyList<string> FormDocumentReviewRoutes() =>
    [
        "POST api/organization/assistant/audio",
        "POST api/organization/forms/assistant-proposals",
        "POST api/organization/forms/catalogs/assistant-proposals",
        "POST api/organization/forms/documents/search",
        "POST api/organization/forms/documents/facets",
        "POST api/organization/forms/documents/options/senders",
        "PUT api/organization/forms/documents/{id}",
        "POST api/organization/forms/documents/{id}/reading",
        "POST api/organization/forms/documents/{id}/discard",
        "POST api/organization/forms/documents/{id}/reopen",
        "POST api/organization/forms/documents/{id}/record",
        "POST api/organization/forms/documents/{id}/form-proposal",
        "POST api/organization/forms/documents/{id}/form-drafts",
    ];

    private static IEnumerable<string> AssistantChannelRoutes()
    {
        yield return "POST api/organization/whatsapp/assistant/agents/{id}/test";
        yield return "POST api/organization/whatsapp/assistant/agents/{id}/reactivation";
        yield return "POST api/organization/whatsapp/unanswered-topics/{id}/review";
        yield return "POST api/organization/forms/missing/{id}/review";
        yield return "POST api/organization/forms/{id}/rules/proposals";
        yield return "PUT api/organization/forms/{id}/suggestions";
        foreach (var inbox in new[] { "customers", "internal" })
        {
            var conversation = $"POST api/organization/whatsapp/{inbox}/conversations/{{id}}";
            yield return conversation + "/assistant-mode";
            yield return conversation + "/pin";
            yield return conversation + "/resolve";
            yield return conversation + "/suggestions/{suggestionid}/send";
            yield return conversation + "/suggestions/{suggestionid}/dismiss";
        }
    }

    private static IEnumerable<string> Violations(IEnumerable<string> routes, IEnumerable<string> declared,
        IEnumerable<ExceptionRow> entries, IReadOnlyCollection<string> baseline)
    {
        var excluded = entries.Where(row => row.Channel == "todos").Select(row => row.Route);
        var missing = routes.Except(declared, Routes).Except(excluded, Routes).ToHashSet(Routes);
        return missing.Except(baseline, Routes).Select(route => $"Falta declarar o justificar {route}")
            .Concat(baseline.Except(missing, Routes).Select(route => $"Retirar de pendientes.tsv {route}"));
    }

    private static IEnumerable<string> Rows(string path) =>
        File.ReadLines(path).Where(line => !string.IsNullOrWhiteSpace(line) && !line.StartsWith('#'));

    // jobs.tsv cruza las lecturas de trabajos con sus canales en CapabilityDeclarationTests.Jobs.
    private static ExceptionRow[] Exceptions()
    {
        var placeholders = ClosedStageNo501ContractTests.TemporaryPlaceholdersWithoutLeadingSlash().ToHashSet(Routes);
        return Directory.EnumerateFiles(DirectoryPath, "*.tsv")
            .Where(path => Path.GetFileName(path) is not ("jobs.tsv" or "pendientes.tsv"))
            .SelectMany(Rows).Select(line => ParseException(line, placeholders)).ToArray();
    }

    private static ExceptionRow ParseException(string line, IEnumerable<string> placeholders)
    {
        const string marker = "K1 (501):";
        var fields = line.Split('\t', StringSplitOptions.TrimEntries);
        if (fields.Length != 3 || fields[0].Length == 0 || fields[1] is not ("mcp" or "whatsapp" or "todos" or "pendiente-mcp"))
            throw new InvalidDataException($"Se requieren ruta, canal y motivo en {line}");
        var temporary = fields[2].StartsWith(marker, StringComparison.Ordinal);
        if (temporary && (fields[1] != "todos" || !placeholders.Contains(fields[0], Routes)))
            throw new InvalidDataException($"La exclusión temporal exige una ruta K1 con 501 vigente y canal todos: {line}");
        var reason = temporary ? fields[2][marker.Length..].Trim() : fields[2];
        if (reason.ToLowerInvariant() is "" or "-" or "pendiente" or "falta programarlo" or "todo")
            throw new InvalidDataException($"Se requieren ruta, canal y motivo en {line}");
        var historical = reason.StartsWith("KAN-334:", StringComparison.Ordinal)
            || reason.StartsWith("ADR 0074:", StringComparison.Ordinal);
        if (historical != (fields[1] == "pendiente-mcp"))
            throw new InvalidDataException($"No se puede confundir una deuda con una exclusión en {line}");
        return new(fields[0], fields[1], temporary);
    }

    private sealed record ExceptionRow(string Route, string Channel, bool Temporary = false);
}
