using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Modules.Integrations.Models;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Common;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;
using Microsoft.Extensions.Time.Testing;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Integrations;

/// <summary>
/// La dirección de vistas como la usan una IA y la vista que muestra su programa, con la base y los permisos reales: revisar no guarda,
/// solo una conexión verificada confirma, y se guarda una sola vez exactamente lo que se vio.
/// </summary>
[Collection(ApiTestGroup.Name)]
public sealed partial class McpActionViewTests(ApiFactory factory) : IDisposable
{
    private const string Path = "/mcp/vistas";
    private readonly string _file = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"vista-{Guid.NewGuid():N}.html");

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose() => File.Delete(_file);

    [Fact]
    public async Task The_views_address_offers_reviewing_instead_of_saving_and_the_technical_one_stays_the_same()
    {
        var (owner, _) = await BusinessAsync("Vistas y técnica");
        using var client = owner;
        var (id, token) = await McpTestData.IssueWithIdAsync(owner, Permissions.Users.Invite, Permissions.Users.Manage, Permissions.Roles.Manage, Permissions.Settings.Manage);
        using var host = Host();
        using var mcp = McpTestData.Client(host);

        var technical = await McpTestData.ToolsAsync(mcp, token);
        Assert.Contains("users_invite_v1", technical);
        Assert.DoesNotContain(technical, name => name.Contains("_review_v", StringComparison.Ordinal) || name.StartsWith("action_", StringComparison.Ordinal));

        var tools = (await RpcAsync(mcp, token, "tools/list", new { })).GetProperty("result").GetProperty("tools").EnumerateArray()
            .ToDictionary(tool => tool.GetProperty("name").GetString()!, StringComparer.Ordinal);
        Assert.DoesNotContain("users_invite_v1", tools.Keys);
        // Lo que no tiene vista sigue como en la dirección técnica.
        Assert.Contains("brand_edit_v1", tools.Keys);
        Assert.Equal(["model", "app"], Visibility(tools["users_invite_review_v1"]));
        Assert.Equal("ui://portal/accion", tools["users_invite_review_v1"].GetProperty("_meta").GetProperty("ui").GetProperty("resourceUri").GetString());
        Assert.Equal(["app"], Visibility(tools["action_update_v1"]));
        Assert.Equal(["app"], Visibility(tools["action_options_v1"]));
        Assert.DoesNotContain("action_confirm_v1", tools.Keys);

        // Ni ocultar ni adivinar alcanza: por su nombre tampoco guardan.
        foreach (var name in new[] { "users_invite_v1", "users_remove_v1", "action_confirm_v1", "action_status_v1" })
            Assert.True((await CallAsync(mcp, token, name, new { })).TryGetProperty("error", out _), name);
        Assert.True((await McpTestData.CallAsync(mcp, token, "users_invite_review_v1", new { })).TryGetProperty("error", out _));

        var view = await RpcAsync(mcp, token, "resources/read", new { uri = "ui://portal/accion" });
        var content = view.GetProperty("result").GetProperty("contents")[0];
        Assert.Equal(("<html>vista</html>", "text/html;profile=mcp-app"), (content.GetProperty("text").GetString(), content.GetProperty("mimeType").GetString()));
        Assert.True((await McpTestData.RpcAsync(mcp, token, "resources/read", new { uri = "ui://portal/accion" })).TryGetProperty("error", out _));

        // La lista de cada conexión que ve la organización no cambia.
        using var verified = Host(Verified(id, token));
        using var verifiedClient = McpTestData.Client(verified);
        Assert.Superset(new HashSet<string> { "action_confirm_v1", "action_status_v1" }, (await ToolsAsync(verifiedClient, token)).ToHashSet(StringComparer.Ordinal));
        Assert.Equal(technical, await McpTestData.ToolsAsync(verifiedClient, token));
    }

    [Fact]
    public async Task Reviewing_resolves_names_keeps_what_is_valid_and_says_what_is_missing_without_saving()
    {
        var (owner, _) = await BusinessAsync("Revisar sin guardar");
        using var client = owner;
        await OrganizationJourney.CreateCompanyAsync(owner, "Norte", Ct);
        var token = await McpTestData.IssueAsync(owner, Permissions.Users.Invite, Permissions.Users.Read, Permissions.Roles.Read, Permissions.Companies.Read);
        await CreateRoleAsync(owner, "Lectura", Permissions.Users.Read);
        using var host = Host();
        using var mcp = McpTestData.Client(host);

        var ready = await ReviewAsync(mcp, token, "users_invite_review_v1", new { email = "martin@dondomingo.example", roles = new[] { "lectura" }, companyId = "norte" });
        McpViewSchema.AssertValid(ready.View);
        Assert.Equal("ready", ready.State);
        Assert.Equal(["Lectura"], LabelsOf(ready, "roles"));
        Assert.Equal(["Norte"], LabelsOf(ready, "company"));
        Assert.Contains("Ver usuarios", ready.Proposal.GetProperty("details").EnumerateArray().Select(detail => detail.GetString()));
        Assert.False(ready.Meta.GetProperty("canConfirm").GetBoolean());
        Assert.EndsWith("/org/usuarios", ready.Meta.GetProperty("openUrl").GetString(), StringComparison.Ordinal);
        Assert.Contains("Todavía no se guardó", ready.Text, StringComparison.Ordinal);
        Assert.DoesNotContain(ready.Meta.GetProperty("draft").GetString()!, ready.Text, StringComparison.Ordinal);

        // Sin correo y con un rol que no puede dar: queda vacío con su motivo y lo demás se conserva.
        var pending = await ReviewAsync(mcp, token, "users_invite_review_v1", new { roles = new[] { "Dueño" }, companyId = "Norte" });
        McpViewSchema.AssertValid(pending.View);
        Assert.Equal("review", pending.State);
        Assert.Equal(["Norte"], LabelsOf(pending, "company"));
        Assert.Empty(LabelsOf(pending, "roles"));
        Assert.Equal(["email", "roles"], pending.View.GetProperty("issues").EnumerateArray().Select(issue => issue.GetProperty("field").GetString()).Order(StringComparer.Ordinal));
        Assert.All(pending.View.GetProperty("issues").EnumerateArray(), issue => Assert.DoesNotContain("MemberErrors", issue.GetProperty("message").GetString()!, StringComparison.Ordinal));

        // Corregir uno no olvida el motivo del otro, y volver a mirar sin tocar nada tampoco.
        var same = await UpdateAsync(mcp, token, pending);
        Assert.Equal(["email", "roles"], same.View.GetProperty("issues").EnumerateArray().Select(issue => issue.GetProperty("field").GetString()).Order(StringComparer.Ordinal));
        var role = Assert.Single((await OptionsAsync(mcp, token, same, "roles", search: "lect")).EnumerateArray());
        var fixedUp = await UpdateAsync(mcp, token, same,
            new { field = "email", value = (object)"martin@dondomingo.example" },
            new { field = "roles", value = (object)new[] { new { op = "add", value = role.GetProperty("value").GetString() } } });
        Assert.Equal("ready", fixedUp.State);
        Assert.Equal(["Lectura"], LabelsOf(fixedUp, "roles"));

        Assert.DoesNotContain("martin@", await UsersAsync(owner), StringComparison.Ordinal);
        Assert.Equal(0, await McpAuditAsync(owner));
    }

    [Fact]
    public async Task A_verified_connection_saves_once_exactly_what_was_seen_and_a_second_touch_returns_the_same()
    {
        var (owner, _) = await BusinessAsync("Confirmar una vez");
        using var client = owner;
        var (id, token) = await McpTestData.IssueWithIdAsync(owner, Permissions.Users.Invite, Permissions.Users.Manage, Permissions.Users.Read, Permissions.Roles.Read);
        await CreateRoleAsync(owner, "Lectura", Permissions.Users.Read);
        using var logs = new FakeLoggerProvider();
        using var first = Host(Verified(id, token), logs: logs);
        using var second = Host(Verified(id, token));
        using var mcp = McpTestData.Client(first);
        using var copy = McpTestData.Client(second);

        var review = await ReviewAsync(mcp, token, "users_invite_review_v1", new { email = "julia@dondomingo.example", roles = new[] { "Lectura" } });
        Assert.True(review.Meta.GetProperty("canConfirm").GetBoolean());
        // El borrador que pudo ver la IA no sirve de comprobante.
        Assert.Equal(RequestErrors.ConcurrencyConflict.Code, await RejectedAsync(mcp, token, "action_confirm_v1", new { receipt = review.Draft }));
        var receipt = await ReceiptAsync(mcp, token, review);
        Assert.DoesNotContain("julia@", await UsersAsync(owner), StringComparison.Ordinal);

        // Dos toques a la vez en dos copias, y otro después: una sola invitación.
        var taps = await Task.WhenAll(CallAsync(mcp, token, "action_confirm_v1", new { receipt }), CallAsync(copy, token, "action_confirm_v1", new { receipt }));
        Assert.Contains(taps, tap => StateOf(tap) == "done");
        var again = await ResultAsync(copy, token, "action_confirm_v1", new { draft = review.Draft });
        McpViewSchema.AssertValid(again.View);
        Assert.Equal(("done", "Invitar usuario: julia@dondomingo.example"), (again.State, again.View.GetProperty("summary").GetString()));
        Assert.Equal(1, await McpAuditAsync(owner));
        // Los registros no guardan el correo, el borrador ni el comprobante.
        var logged = string.Join('\n', logs.Collector.GetSnapshot().Select(entry => $"{entry.Message} {entry.Exception}"));
        Assert.NotEmpty(logged);
        Assert.All(new[] { "julia@", review.Draft, receipt }, secret => Assert.DoesNotContain(secret, logged, StringComparison.Ordinal));

        // Quitar va por el mismo camino, sin código de la vista para esta acción.
        var member = (await owner.GetFromJsonAsync<JsonElement>("/api/users/paged?search=julia", Ct)).GetProperty("items")[0].GetProperty("memberId").GetGuid();
        var removal = await ReviewAsync(mcp, token, "users_remove_review_v1", new { target = "julia@dondomingo.example" });
        McpViewSchema.AssertValid(removal.View);
        Assert.True(removal.Meta.GetProperty("destructive").GetBoolean());
        Assert.EndsWith(member.ToString("D"), removal.Meta.GetProperty("openUrl").GetString(), StringComparison.Ordinal);
        Assert.Equal("done", (await ConfirmAsync(mcp, token, removal)).State);
        Assert.DoesNotContain("julia@", await UsersAsync(owner), StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_edit_without_a_receipt_is_protected_by_the_version_that_was_seen()
    {
        var (owner, _) = await BusinessAsync("Editar con versión");
        using var client = owner;
        var (id, token) = await McpTestData.IssueWithIdAsync(owner, Permissions.Roles.Manage, Permissions.Users.Read);
        var role = await CreateRoleAsync(owner, "Ventas", Permissions.Users.Read);
        using var host = Host(Verified(id, token));
        using var mcp = McpTestData.Client(host);

        var untouched = await ReviewAsync(mcp, token, "roles_edit_review_v1", new { target = "Ventas" });
        Assert.Equal("review", untouched.State);
        Assert.Equal("Ventas", untouched.Meta.GetProperty("controls").GetProperty("name").GetProperty("current").GetString());
        var review = await UpdateAsync(mcp, token, untouched, new { field = "name", value = (object)"Ventas Norte" });
        Assert.Equal(("ready", "Ventas"), (review.State, review.Proposal.GetProperty("values")[0].GetProperty("before").GetString()));
        var late = await UpdateAsync(mcp, token, untouched, new { field = "name", value = (object)"Ventas Sur" });
        var lateReceipt = await ReceiptAsync(mcp, token, late);

        Assert.Equal("done", (await ConfirmAsync(mcp, token, review)).State);
        // La otra revisión vio un rol que ya cambió: no se guarda y hay que volver a mirarla.
        Assert.Equal(RequestErrors.ConcurrencyConflict.Code, await RejectedAsync(mcp, token, "action_confirm_v1", new { receipt = lateReceipt }));
        Assert.Equal("Ventas Norte", (await owner.GetFromJsonAsync<JsonElement>($"/api/roles/{role}", Ct)).GetProperty("name").GetString());
        Assert.Equal(1, await McpAuditAsync(owner));
    }

    [Fact]
    public async Task Changing_what_was_seen_losing_access_or_waiting_too_long_invalidates_the_receipt()
    {
        var (owner, _) = await BusinessAsync("Comprobante que ya no vale");
        using var client = owner;
        var (id, token) = await McpTestData.IssueWithIdAsync(owner, Permissions.Users.Invite, Permissions.Users.Manage, Permissions.Users.Read, Permissions.Roles.Read);
        var role = await CreateRoleAsync(owner, "Lectura", Permissions.Users.Invite);
        var clock = new FakeTimeProvider(TimeProvider.System.GetUtcNow());
        using var host = Host(Verified(id, token), clock);
        using var mcp = McpTestData.Client(host);
        Task<Reviewed> InviteAsync() => ReviewAsync(mcp, token, "users_invite_review_v1", new { email = "ana@dondomingo.example", roles = new[] { "Lectura" } });

        // Al rol le suman un permiso sin cambiarle el nombre: lo que se vio ya no es lo que se daría.
        var receipt = await ReceiptAsync(mcp, token, await InviteAsync());
        var current = await owner.GetFromJsonAsync<JsonObject>($"/api/roles/{role}", Ct);
        using (var changed = await owner.PutAsJsonAsync($"/api/roles/{role}", new
        {
            name = "Lectura",
            description = (string?)null,
            scope = "Organization",
            companyId = (Guid?)null,
            permissions = new[] { Permissions.Users.Invite, Permissions.Users.Read },
            version = (uint)current!["version"]!,
        }, Ct)) Assert.True(changed.IsSuccessStatusCode, await changed.Content.ReadAsStringAsync(Ct));
        Assert.Equal(RequestErrors.ConcurrencyConflict.Code, await RejectedAsync(mcp, token, "action_confirm_v1", new { receipt }));

        // Otra credencial de la misma organización no usa el comprobante de esta.
        receipt = await ReceiptAsync(mcp, token, await InviteAsync());
        var (otherId, other) = await McpTestData.IssueWithIdAsync(owner, Permissions.Users.Invite, Permissions.Users.Manage, Permissions.Roles.Read);
        using var otherHost = Host(Verified(otherId, other));
        using var otherMcp = McpTestData.Client(otherHost);
        Assert.Equal(RequestErrors.ConcurrencyConflict.Code, await RejectedAsync(otherMcp, other, "action_confirm_v1", new { receipt }));

        clock.Advance(TimeSpan.FromMinutes(31));
        Assert.Equal(RequestErrors.ConcurrencyConflict.Code, await RejectedAsync(mcp, token, "action_confirm_v1", new { receipt }));
        Assert.DoesNotContain("ana@", await UsersAsync(owner), StringComparison.Ordinal);
        Assert.Equal(0, await McpAuditAsync(owner));
    }

    [Fact]
    public async Task Losing_the_permission_with_the_view_open_removes_the_data_and_saves_nothing()
    {
        var (owner, _) = await BusinessAsync("Permiso retirado con la vista");
        using var client = owner;
        var (id, token) = await McpTestData.IssueWithIdAsync(owner, Permissions.Users.Invite);
        using var host = Host(Verified(id, token));
        using var mcp = McpTestData.Client(host);
        var review = await ReviewAsync(mcp, token, "users_invite_review_v1", new { email = "leo@dondomingo.example" });
        var receipt = await ReceiptAsync(mcp, token, review);
        var credential = await owner.GetFromJsonAsync<JsonElement>($"/api/organization/integrations/{id}", Ct);
        var role = credential.GetProperty("roles")[0].GetProperty("roleId").GetGuid();
        var current = await owner.GetFromJsonAsync<JsonObject>($"/api/roles/{role}", Ct);
        using (var changed = await owner.PutAsJsonAsync($"/api/roles/{role}", new
        {
            name = (string)current!["name"]!,
            description = (string?)null,
            scope = "Organization",
            companyId = (Guid?)null,
            permissions = new[] { Permissions.Users.Read },
            version = (uint)current["version"]!,
        }, Ct)) Assert.True(changed.IsSuccessStatusCode, await changed.Content.ReadAsStringAsync(Ct));

        foreach (var (tool, arguments) in new (string, object)[]
        {
            ("action_update_v1", new { draft = review.Draft }), ("action_options_v1", new { draft = review.Draft, field = "roles" }),
            ("action_confirm_v1", new { draft = review.Draft }), ("action_confirm_v1", new { receipt }),
        })
        {
            // Sin ninguna otra acción con vista, la credencial puede perder también las herramientas: en los dos casos no hay datos.
            var response = await CallAsync(mcp, token, tool, arguments);
            Assert.DoesNotContain("leo@", response.GetRawText(), StringComparison.Ordinal);
            Assert.Equal("blocked", StateOf(response));
        }
        Assert.DoesNotContain("leo@", await UsersAsync(owner), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Names_and_identifiers_of_another_organization_never_resolve_nor_appear()
    {
        var (owner, _) = await BusinessAsync("Propia");
        using var client = owner;
        var (stranger, _) = await BusinessAsync("Ajena");
        using var strangerClient = stranger;
        await OrganizationJourney.CreateCompanyAsync(owner, "Norte", Ct);
        var foreignCompany = await OrganizationJourney.CreateCompanyAsync(stranger, "Norte ajena", Ct);
        var foreignRole = await CreateRoleAsync(stranger, "Lectura ajena", Permissions.Users.Read);
        var token = await McpTestData.IssueAsync(owner, Permissions.Users.Invite, Permissions.Roles.Manage, Permissions.Companies.Read);
        var foreignToken = await McpTestData.IssueAsync(stranger, Permissions.Users.Invite);
        using var host = Host();
        using var mcp = McpTestData.Client(host);

        var byId = await ReviewAsync(mcp, token, "users_invite_review_v1", new { email = "a@dondomingo.example", companyId = foreignCompany, roles = new[] { foreignRole.ToString("D") } });
        Assert.Equal("review", byId.State);
        Assert.Empty(LabelsOf(byId, "company"));
        Assert.Empty(LabelsOf(byId, "roles"));
        var byName = await ReviewAsync(mcp, token, "users_invite_review_v1", new { email = "a@dondomingo.example", companyId = "Norte ajena" });
        Assert.Empty(LabelsOf(byName, "company"));
        Assert.True((await CallAsync(mcp, token, "roles_edit_review_v1", new { target = foreignRole })).GetProperty("result").GetProperty("isError").GetBoolean());
        Assert.Equal(["Norte"], (await OptionsAsync(mcp, token, byId, "company")).EnumerateArray().Select(row => row.GetProperty("label").GetString()));
        Assert.DoesNotContain("ajena", (await OptionsAsync(mcp, token, byId, "roles")).GetRawText(), StringComparison.Ordinal);
        // Un borrador de otra organización es como si no existiera.
        Assert.Equal(RequestErrors.ConcurrencyConflict.Code, await RejectedAsync(mcp, foreignToken, "action_update_v1", new { draft = byId.Draft }));
    }

    [Fact]
    public async Task Without_the_view_file_it_answers_with_text_and_a_link_and_the_technical_address_keeps_working()
    {
        var (owner, _) = await BusinessAsync("Sin archivo");
        using var client = owner;
        var (id, token) = await McpTestData.IssueWithIdAsync(owner, Permissions.Users.Invite);
        using var host = Host(Verified(id, token), file: false);
        using var mcp = McpTestData.Client(host);

        var tools = await ToolsAsync(mcp, token);
        Assert.Contains("users_invite_review_v1", tools);
        Assert.DoesNotContain(tools, name => name.StartsWith("action_", StringComparison.Ordinal) || name == "users_invite_v1");
        var review = await ReviewAsync(mcp, token, "users_invite_review_v1", new { email = "sol@dondomingo.example" });
        Assert.Contains("Correo: sol@dondomingo.example", review.Text, StringComparison.Ordinal);
        Assert.Contains("/org/usuarios", review.Text, StringComparison.Ordinal);
        Assert.True((await CallAsync(mcp, token, "action_confirm_v1", new { draft = review.Draft })).TryGetProperty("error", out _));
        Assert.Contains("users_invite_v1", await McpTestData.ToolsAsync(mcp, token));
        Assert.DoesNotContain("sol@", await UsersAsync(owner), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Options_are_filtered_before_paging_so_a_page_is_never_empty_while_there_are_more()
    {
        var (owner, _) = await BusinessAsync("Opciones por página");
        using var client = owner;
        // Los primeros por orden alfabético piden algo que la credencial no tiene.
        for (var index = 0; index < 22; index++) await CreateRoleAsync(owner, $"A {index:00}", Permissions.Audit.Read);
        for (var index = 0; index < 21; index++) await CreateRoleAsync(owner, $"B {index:00}", Permissions.Users.Read);
        var token = await McpTestData.IssueAsync(owner, Permissions.Users.Invite, Permissions.Users.Read, Permissions.Roles.Read);
        using var host = Host();
        using var mcp = McpTestData.Client(host);
        var review = await ReviewAsync(mcp, token, "users_invite_review_v1", new { email = "x@dondomingo.example" });

        var first = await ResultAsync(mcp, token, "action_options_v1", new { draft = review.Draft, field = "roles" });
        Assert.Equal(20, first.View.GetProperty("items").GetArrayLength());
        Assert.True(first.View.GetProperty("hasMore").GetBoolean());
        Assert.DoesNotContain("\"A ", first.View.GetRawText(), StringComparison.Ordinal);
        var second = await ResultAsync(mcp, token, "action_options_v1", new { draft = review.Draft, field = "roles", page = 2 });
        Assert.NotEmpty(second.View.GetProperty("items").EnumerateArray());
        Assert.False(second.View.GetProperty("hasMore").GetBoolean());
        // Sin empresa elegida no hay roles de empresa para ofrecer.
        var dependent = await ResultAsync(mcp, token, "action_options_v1", new { draft = review.Draft, field = "companyRoles" });
        Assert.Empty(dependent.View.GetProperty("items").EnumerateArray());
    }

    /// <summary>Cómo se escribe en la configuración una conexión ya verificada con ese secreto.</summary>
    private static string Verified(Guid id, string token)
    {
        Assert.True(IntegrationCredentialToken.TryReadPrefix(token, out var prefix));
        return $"{id:D}:{prefix}";
    }

    [Fact]
    public async Task The_agent_can_comment_on_the_reviewing_tool_it_sees_only_where_it_is_offered()
    {
        var (owner, _) = await BusinessAsync("Comentar una revisión");
        using var client = owner;
        var token = await McpTestData.IssueAsync(owner, Permissions.Users.Invite);
        using var host = Host();
        using var mcp = McpTestData.Client(host);
        var comment = new { kind = "unclear", tool = "users_invite_review_v1", detail = "No entendí un dato." };

        var received = (await CallAsync(mcp, token, "submit_feedback_v1", comment)).GetProperty("result");
        Assert.True(received.GetProperty("structuredContent").GetProperty("received").GetBoolean(), received.GetRawText());
        Assert.NotNull(await RejectedAsync(mcp, token, "submit_feedback_v1", comment with { tool = "roles_create_review_v1" }));
        Assert.True((await McpTestData.CallAsync(mcp, token, "submit_feedback_v1", comment)).GetProperty("result").GetProperty("isError").GetBoolean());
    }

    private WebApplicationFactory<Program> Host(string? confirming = null, TimeProvider? clock = null, bool file = true, Func<Task>? afterWrite = null,
        ILoggerProvider? logs = null)
    {
        if (file) File.WriteAllText(_file, "<html>vista</html>");
        return factory.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("Integrations:Views:FilePath", file ? _file : _file + ".falta");
            if (confirming is not null) builder.UseSetting("Integrations:Views:ConfirmingCredentials:0", confirming);
            if (afterWrite is not null) builder.ConfigureTestServices(services => HeldActionWriters.Wrap(services, () => Task.CompletedTask, afterWrite));
            if (logs is not null) builder.ConfigureTestServices(services => services.AddSingleton(logs));
            if (clock is not null) builder.ConfigureTestServices(services => services.AddSingleton(clock));
        });
    }

    private async Task<(HttpClient Owner, Guid Organization)> BusinessAsync(string name)
    {
        var owner = McpTestData.Client(factory);
        var person = await AccountJourney.RegisterAsync(factory, owner, Ct);
        var organization = await OrganizationJourney.StageAsync(factory, person, name, Ct);
        await McpTestData.EnableAsync(factory, organization);
        await AccountJourney.AuthorizeAsync(owner, "business", Ct, organization);
        return (owner, organization);
    }

    private static async Task<Guid> CreateRoleAsync(HttpClient owner, string name, params string[] permissions)
    {
        using var role = await AccountJourney.PostAsync(owner, "/api/roles",
            new { name, description = (string?)null, scope = "Organization", companyId = (Guid?)null, permissions }, Ct);
        Assert.True(role.IsSuccessStatusCode, await role.Content.ReadAsStringAsync(Ct));
        return await role.Content.ReadFromJsonAsync<Guid>(Ct);
    }

    private sealed record Reviewed(JsonElement View, JsonElement Meta, string Text)
    {
        internal string? State => View.TryGetProperty("state", out var state) ? state.GetString() : null;
        internal JsonElement Proposal => View.GetProperty("proposal");
        internal string Draft => Meta.GetProperty("draft").GetString()!;
    }

    private static Task<JsonElement> RpcAsync(HttpClient client, string token, string method, object arguments) =>
        McpTestData.RpcAsync(client, token, method, arguments, Path);

    private static async Task<string[]> ToolsAsync(HttpClient client, string token) =>
        [.. (await RpcAsync(client, token, "tools/list", new { })).GetProperty("result").GetProperty("tools").EnumerateArray().Select(tool => tool.GetProperty("name").GetString()!)];

    private static Task<JsonElement> CallAsync(HttpClient client, string token, string tool, object arguments) =>
        RpcAsync(client, token, "tools/call", new { name = tool, arguments });

    private static async Task<Reviewed> ResultAsync(HttpClient client, string token, string tool, object arguments)
    {
        var response = await CallAsync(client, token, tool, arguments);
        Assert.True(response.TryGetProperty("result", out var result) && !(result.TryGetProperty("isError", out var failed) && failed.GetBoolean()), $"{tool}: {response.GetRawText()}");
        var meta = result.TryGetProperty("_meta", out var all) && all.TryGetProperty("portal/view", out var own) ? own : default;
        return new Reviewed(result.GetProperty("structuredContent"), meta, result.GetProperty("content")[0].GetProperty("text").GetString()!);
    }

    private static Task<Reviewed> ReviewAsync(HttpClient client, string token, string tool, object arguments) => ResultAsync(client, token, tool, arguments);

    private static Task<Reviewed> UpdateAsync(HttpClient client, string token, Reviewed review, params object[] changes) =>
        ResultAsync(client, token, "action_update_v1", new { draft = review.Draft, changes });

    private static async Task<string> ReceiptAsync(HttpClient client, string token, Reviewed review) =>
        (await ResultAsync(client, token, "action_confirm_v1", new { draft = review.Draft })).Meta.GetProperty("receipt").GetString()!;

    private static async Task<Reviewed> ConfirmAsync(HttpClient client, string token, Reviewed review) =>
        await ResultAsync(client, token, "action_confirm_v1", new { receipt = await ReceiptAsync(client, token, review) });

    private static async Task<JsonElement> OptionsAsync(HttpClient client, string token, Reviewed review, string field, string? search = null) =>
        (await ResultAsync(client, token, "action_options_v1", new { draft = review.Draft, field, search })).View.GetProperty("items");

    private static async Task<string?> RejectedAsync(HttpClient client, string token, string tool, object arguments)
    {
        var response = await CallAsync(client, token, tool, arguments);
        Assert.True(response.GetProperty("result").GetProperty("isError").GetBoolean(), response.GetRawText());
        return response.GetProperty("result").GetProperty("structuredContent").GetProperty("code").GetString();
    }

    private static string? StateOf(JsonElement response) => response.TryGetProperty("result", out var result)
        && result.GetProperty("structuredContent").TryGetProperty("state", out var state) ? state.GetString() : response.GetRawText();

    private static string[] Visibility(JsonElement tool) =>
        [.. tool.GetProperty("_meta").GetProperty("ui").GetProperty("visibility").EnumerateArray().Select(value => value.GetString()!)];

    private static string?[] LabelsOf(Reviewed review, string field) =>
        [.. review.Proposal.GetProperty("values").EnumerateArray().Where(value => value.GetProperty("field").GetString() == field).Select(value => value.GetProperty("label").GetString())];

    private static async Task<string> UsersAsync(HttpClient owner) => await owner.GetStringAsync("/api/users/paged?pageSize=50", Ct);

    private static async Task<int> McpAuditAsync(HttpClient owner) =>
        (await owner.GetFromJsonAsync<JsonElement>("/api/organization/audit?period=all&channel=Mcp&limit=50", Ct)).GetProperty("items").EnumerateArray()
            .Select(row => row.GetProperty("id").GetRawText()).Distinct().Count();
}
