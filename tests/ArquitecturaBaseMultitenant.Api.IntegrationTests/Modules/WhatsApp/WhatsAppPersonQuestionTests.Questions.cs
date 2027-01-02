using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using Microsoft.EntityFrameworkCore;
using static ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.WhatsApp.WhatsAppEmployeeJourney;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.WhatsApp;

/// <summary>Las diez preguntas del plan por WhatsApp, con y sin el permiso. La de Plataforma llega con E5, así que acá no se ofrece.</summary>
public sealed partial class WhatsAppPersonQuestionTests
{
    [Theory]
    [InlineData(1, "¿Quiénes son Vendedores?", "org_role_members", Permissions.Users.Read, Permissions.Roles.Read)]
    [InlineData(3, "¿Qué invitaciones se vencieron?", "org_invitations", Permissions.Users.Read, null)]
    [InlineData(4, "¿Qué puede hacer Bruno?", "org_find_person", Permissions.Users.Read, null)]
    [InlineData(4, "¿Qué permite el rol de Bruno?", "org_roles", Permissions.Roles.Read, Permissions.Users.Read)]
    [InlineData(5, "Contame las altas de personas por mes, este año", "report", Permissions.Users.Read, null)]
    [InlineData(9, "¿Quién cambió los roles esta semana?", "org_audit", Permissions.Audit.Read, null)]
    public async Task Each_question_reads_with_its_permission_and_without_it_the_tool_does_not_exist(int number, string text, string tool,
        string permission, string? alsoNeeds)
    {
        await using var scene = await Scene.StartAsync(factory);
        var (ana, bruno) = (await scene.Journey.EmployeeAsync([Permissions.Assistant.Use, permission, .. alsoNeeds is null ? Array.Empty<string>() : [alsoNeeds]]),
            await scene.Journey.EmployeeAsync([Permissions.Assistant.Use, .. alsoNeeds is null ? Array.Empty<string>() : [alsoNeeds]]));
        await scene.AllowAsync(ana);
        await scene.AllowAsync(bruno);
        var reply = $"Respuesta {number}.";
        Read(scene, tool, reply, await ArgumentsAsync(scene, tool));

        await scene.WriteAsync(ana, text);
        await scene.AnswerAsync();
        Assert.Contains(scene.Model.OfferedTools, tools => tools.Contains(tool));
        Assert.DoesNotContain("\"error\"", Assert.Single(scene.Model.ToolResults), StringComparison.OrdinalIgnoreCase);
        Assert.Contains(reply, Assert.Single(scene.Received(ana)), StringComparison.Ordinal);

        scene.Model.OfferedTools.Clear();
        scene.Model.ToolKey = null;
        scene.Model.ReplyText = "Te falta un permiso para ver eso.";
        await scene.WriteAsync(bruno, text);
        await scene.AnswerAsync();
        Assert.NotEmpty(scene.Model.OfferedTools);
        if (tool != "report") Assert.All(scene.Model.OfferedTools, tools => Assert.DoesNotContain(tool, tools));
        Assert.All(scene.Model.Contexts.Skip(1), context => Assert.DoesNotContain(reply, context, StringComparison.Ordinal));
        Assert.Contains("Te falta un permiso", Assert.Single(scene.Received(bruno)), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(2, "¿Cómo invito a alguien?")]
    [InlineData(7, "Invitá a ana@ejemplo.com como Vendedora")]
    [InlineData(8, "Quitá a Bruno de la organización")]
    [InlineData(11, "¿En qué organizaciones estoy?")]
    public async Task On_this_channel_it_explains_but_never_offers_a_change_nor_what_belongs_to_the_personal_account(int number, string text)
    {
        await using var scene = await Scene.StartAsync(factory);
        var ana = await scene.Journey.EmployeeAsync([Permissions.Assistant.Use, Permissions.Users.Read, Permissions.Users.Invite, Permissions.Users.Manage]);
        await scene.AllowAsync(ana);
        Read(scene, "help_article", $"Respuesta {number}.", new() { ["search"] = "invitar" });
        await scene.WriteAsync(ana, text);
        await scene.AnswerAsync();
        Assert.All(scene.Model.OfferedTools, tools =>
        {
            Assert.Contains("help_article", tools);
            Assert.DoesNotContain("propose_action", tools);
            Assert.DoesNotContain("my_organizations", tools);
            Assert.DoesNotContain("my_account", tools);
        });
        Assert.Contains(scene.Model.Contexts, context => context.Contains("La pregunta llegó por WhatsApp", StringComparison.Ordinal));
        Assert.Contains($"Respuesta {number}.", Assert.Single(scene.Received(ana)), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("1")]
    [InlineData("delta norte")]
    public async Task Asking_for_a_company_offers_only_the_visible_ones_and_the_choice_goes_to_the_same_chat(string chosen)
    {
        await using var scene = await Scene.StartAsync(factory);
        var ana = await scene.Journey.EmployeeAsync([Permissions.Assistant.Use]);
        var hidden = await CompanyAsync(scene, "Gamma Oculta");
        foreach (var name in new[] { "Delta Norte", "Delta Sur" }) await ReadMembersAsync(scene, ana, await CompanyAsync(scene, name));
        await scene.AllowAsync(ana);
        Read(scene, "org_company_members", "¿De cuál empresa?", new() { ["page"] = 1, ["pageSize"] = 10 });
        await scene.WriteAsync(ana, "¿Cuánta gente hay en mi empresa?");
        await scene.AnswerAsync();
        var offered = Assert.Single(scene.Received(ana));
        Assert.Contains("Delta Norte", offered, StringComparison.Ordinal);
        Assert.Contains("Delta Sur", offered, StringComparison.Ordinal);
        Assert.DoesNotContain("Gamma", offered, StringComparison.Ordinal);
        Assert.DoesNotContain(await scene.ChatTextsAsync(ana), line => line.Contains("Delta", StringComparison.Ordinal));
        Assert.NotEqual(Guid.Empty, hidden);

        // Elegir no gasta otra clasificación.
        var seen = scene.Intent.Seen.Count;
        Read(scene, "org_companies", "En Delta Norte hay 1 persona.");
        scene.Model.ToolKey = null;
        await scene.WriteAsync(ana, chosen);
        await scene.AnswerAsync();
        Assert.Equal(seen, scene.Intent.Seen.Count);
        Assert.Contains("En Delta Norte hay 1 persona.", scene.Received(ana)[^1], StringComparison.Ordinal);
    }

    /// <summary>
    /// Un Dueño puede usar casi todo: cada llamada lleva solo lo que parece hacer falta, y el resto se alcanza buscándolo en el catálogo.
    /// </summary>
    [Fact]
    public async Task Each_call_carries_a_short_selection_and_the_rest_is_found_in_a_second_step()
    {
        await using var scene = await Scene.StartAsync(factory);
        var owner = await scene.Journey.EmployeeAsync([.. Permissions.All]);
        await scene.AllowAsync(owner);
        Read(scene, "assistant_catalog", "Listo.", new() { ["search"] = "empresas", ["page"] = 1, ["pageSize"] = 10 });
        scene.Model.ToolCycles = 2;
        scene.Model.ToolKeyAt = call => call == 1 ? "assistant_catalog" : "org_companies";
        scene.Model.ToolArgumentsAt = call => call == 1 ? scene.Model.ToolArguments : new() { ["page"] = 1, ["pageSize"] = 10 };
        await scene.WriteAsync(owner, "¿Qué invitaciones se vencieron?");
        await scene.AnswerAsync();
        var calls = scene.Model.Requests.ToArray();
        var first = calls[0].Tools.Select(tool => tool.Name).ToArray();
        TestContext.Current.TestOutputHelper?.WriteLine($"Herramientas: {first.Length}; caracteres: {Size(calls[0])}; tokens aproximados: {Size(calls[0]) / 4}");
        Assert.Contains("Listo.", Assert.Single(scene.Received(owner)), StringComparison.Ordinal);
        Assert.InRange(first.Length, 2, 10);
        Assert.Contains("org_invitations", first);
        Assert.DoesNotContain("org_companies", first);
        Assert.Contains("org_companies", calls[1].Tools.Select(tool => tool.Name));

        static int Size((IReadOnlyList<Microsoft.Extensions.AI.ChatMessage> Messages, IReadOnlyList<Microsoft.Extensions.AI.AITool> Tools) call) =>
            call.Tools.OfType<Microsoft.Extensions.AI.AIFunctionDeclaration>().Sum(tool => tool.Name.Length + tool.Description.Length + tool.JsonSchema.GetRawText().Length)
            + call.Messages.SelectMany(message => message.Contents).OfType<Microsoft.Extensions.AI.FunctionResultContent>().Sum(result => result.Result?.ToString()?.Length ?? 0);
    }

    private static async Task<Dictionary<string, object?>> ArgumentsAsync(Scene scene, string tool)
    {
        if (tool == "org_role_members")
        {
            var role = Guid.Empty;
            await scene.Journey.InTenantAsync(async db => role = await db.Set<Role>().AsNoTracking().Select(row => row.Id).FirstAsync(Ct));
            return new() { ["roleId"] = role.ToString("D"), ["page"] = 1, ["pageSize"] = 10 };
        }
        return tool switch
        {
            "org_invitations" => Invitations(),
            "org_find_person" => new() { ["search"] = "Bruno", ["page"] = 1, ["pageSize"] = 10 },
            "report" => new() { ["dataset"] = "members@1", ["query"] = new { metrics = new[] { new { key = "count" } } } },
            _ => new() { ["page"] = 1, ["pageSize"] = 10 },
        };
    }

    private static Dictionary<string, object?> Invitations() => new() { ["status"] = "Expired", ["page"] = 1, ["pageSize"] = 10 };

    private static Task<Guid> CompanyAsync(Scene scene, string name) => OrganizationJourney.CreateCompanyAsync(scene.Journey.Owner, name, Ct);

    private static Task ReadMembersAsync(Scene scene, Employee employee, Guid companyId) => scene.Journey.InTenantAsync(db =>
    {
        var role = Role.Create("Rol " + Guid.NewGuid().ToString("N")[..8], null, RoleScope.SpecificCompany, companyId, [Permissions.Company.Members.Read]).Value;
        db.AddRange(role, RoleAssignment.Assign(employee.MemberId, role.Id, role.Scope, companyId, companyId).Value,
            CompanyMembership.Create(companyId, employee.MemberId).Value);
        return Task.CompletedTask;
    });
}
