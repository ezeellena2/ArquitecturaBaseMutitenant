using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Assistant;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Forms;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.WhatsApp;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Common;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Integrations;

/// <summary>Lo que puede salir mal alrededor de confirmar: rotar, vencer, perder el acceso o la respuesta, y apagar el módulo.</summary>
public sealed partial class McpActionViewTests
{
    [Fact]
    public async Task Rotating_the_secret_stops_confirming_until_the_program_is_verified_again()
    {
        var (owner, _) = await BusinessAsync("Rotar y verificar");
        using var client = owner;
        var (id, token) = await McpTestData.IssueWithIdAsync(owner, Permissions.Users.Invite);
        using var host = Host(Verified(id, token));
        using var mcp = McpTestData.Client(host);
        var review = await ReviewAsync(mcp, token, "users_invite_review_v1", new { email = "rita@dondomingo.example" });
        var receipt = await ReceiptAsync(mcp, token, review);

        var version = (await owner.GetFromJsonAsync<JsonElement>($"/api/organization/integrations/{id}", Ct)).GetProperty("version").GetUInt32();
        using var rotated = await AccountJourney.PostAsync(owner, $"/api/organization/integrations/{id}/rotate", new { expiresInDays = 90, version }, Ct);
        Assert.True(rotated.IsSuccessStatusCode, await rotated.Content.ReadAsStringAsync(Ct));
        var renewed = (await rotated.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("secret").GetString()!;

        Assert.DoesNotContain("action_confirm_v1", await ToolsAsync(mcp, renewed));
        Assert.True((await CallAsync(mcp, renewed, "action_confirm_v1", new { receipt })).TryGetProperty("error", out _));
        Assert.False((await ReviewAsync(mcp, renewed, "users_invite_review_v1", new { email = "rita@dondomingo.example" })).Meta.GetProperty("canConfirm").GetBoolean());
        Assert.DoesNotContain("rita@", await UsersAsync(owner), StringComparison.Ordinal);

        using var again = Host(Verified(id, renewed));
        using var verified = McpTestData.Client(again);
        Assert.Contains("action_confirm_v1", await ToolsAsync(verified, renewed));
    }

    [Theory]
    [InlineData("Integrations:Views:ConfirmingCredentials:0", "0f8fad5b-d9cb-469f-a165-70867728950e")]
    [InlineData("Integrations:Views:ConfirmingCredentials:0", "no-es-una-credencial")]
    [InlineData("Integrations:Views:ConfirmingCredentials", "0f8fad5b-d9cb-469f-a165-70867728950e:abcdefgh")]
    public void A_badly_written_verified_credential_is_reported_at_startup(string key, string value)
    {
        using var host = factory.WithWebHostBuilder(builder => builder.UseSetting(key, value));
        var error = Assert.Throws<OptionsValidationException>(() => host.CreateClient());
        Assert.Contains("ConfirmingCredentials", error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(value, error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_thirty_minutes_count_from_the_review_and_asking_for_the_receipt_does_not_renew_them()
    {
        var (owner, _) = await BusinessAsync("Vence desde la revisión");
        using var client = owner;
        var (id, token) = await McpTestData.IssueWithIdAsync(owner, Permissions.Users.Invite);
        var clock = new FakeTimeProvider(TimeProvider.System.GetUtcNow());
        using var host = Host(Verified(id, token), clock);
        using var mcp = McpTestData.Client(host);
        var review = await ReviewAsync(mcp, token, "users_invite_review_v1", new { email = "nora@dondomingo.example" });

        clock.Advance(TimeSpan.FromMinutes(20));
        var receipt = await ReceiptAsync(mcp, token, review);
        clock.Advance(TimeSpan.FromMinutes(11));
        Assert.Equal(RequestErrors.ConcurrencyConflict.Code, await RejectedAsync(mcp, token, "action_confirm_v1", new { receipt }));
        Assert.DoesNotContain("nora@", await UsersAsync(owner), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Losing_the_company_right_after_saving_says_it_was_saved_and_shows_no_data()
    {
        var (owner, _) = await BusinessAsync("Empresa perdida al guardar");
        using var client = owner;
        var company = await OrganizationJourney.CreateCompanyAsync(owner, "Norte", Ct);
        var (id, token) = await McpTestData.IssueWithIdAsync(owner, Permissions.Users.Invite, Permissions.Companies.Read);
        using var host = Host(Verified(id, token), afterWrite: () => DeactivateAsync(owner, company));
        using var mcp = McpTestData.Client(host);

        var review = await ReviewAsync(mcp, token, "users_invite_review_v1", new { email = "eva@dondomingo.example", companyId = "Norte" });
        Assert.Equal("ready", review.State);
        var confirmed = await ConfirmAsync(mcp, token, review);

        McpViewSchema.AssertValid(confirmed.View);
        Assert.Equal(("done", "Se guardó, pero ya no tenés acceso para ver el resultado."), (confirmed.State, confirmed.View.GetProperty("summary").GetString()));
        Assert.DoesNotContain("eva@", confirmed.Text, StringComparison.Ordinal);
        Assert.Contains("eva@", await UsersAsync(owner), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Losing_the_company_before_saving_removes_the_data_and_saves_nothing()
    {
        var (owner, _) = await BusinessAsync("Empresa perdida antes");
        using var client = owner;
        var company = await OrganizationJourney.CreateCompanyAsync(owner, "Norte", Ct);
        var (id, token) = await McpTestData.IssueWithIdAsync(owner, Permissions.Users.Invite, Permissions.Companies.Read);
        using var host = Host(Verified(id, token));
        using var mcp = McpTestData.Client(host);
        var review = await ReviewAsync(mcp, token, "users_invite_review_v1", new { email = "eva@dondomingo.example", companyId = "Norte" });
        var receipt = await ReceiptAsync(mcp, token, review);
        await DeactivateAsync(owner, company);

        foreach (var arguments in new object[] { new { draft = review.Draft }, new { receipt } })
        {
            var blocked = await ResultAsync(mcp, token, "action_confirm_v1", arguments);
            McpViewSchema.AssertValid(blocked.View);
            Assert.Equal(("blocked", "accessLost"), (blocked.State, blocked.View.GetProperty("reason").GetString()));
        }
        Assert.DoesNotContain("eva@", await UsersAsync(owner), StringComparison.Ordinal);
    }

    /// <summary>El programa cortó justo después del guardado: la vista no recibió nada y pregunta cómo quedó.</summary>
    [Fact]
    public async Task When_the_answer_is_lost_the_status_proves_a_receipt_and_otherwise_only_tells_how_things_are_now()
    {
        var (owner, _) = await BusinessAsync("Respuesta perdida");
        using var client = owner;
        var (id, token) = await McpTestData.IssueWithIdAsync(owner, Permissions.Users.Invite, Permissions.Roles.Manage, Permissions.Users.Read);
        await CreateRoleAsync(owner, "Ventas", Permissions.Users.Read);
        using var cut = new CancellationTokenSource();
        var drop = new Func<Task>[] { () => Task.CompletedTask };
        using var host = Host(Verified(id, token), afterWrite: () => drop[0]());
        using var mcp = McpTestData.Client(host);

        var invite = await ReviewAsync(mcp, token, "users_invite_review_v1", new { email = "ines@dondomingo.example" });
        var before = await ResultAsync(mcp, token, "action_status_v1", new { draft = invite.Draft });
        McpViewSchema.AssertValid(before.View);
        Assert.Equal(("unconfirmed", "Todavía no figura guardado. Puede seguir en curso."), (before.State, before.View.GetProperty("currentSummary").GetString()));

        var receipt = await ReceiptAsync(mcp, token, invite);
        drop[0] = cut.CancelAsync;
        await Assert.ThrowsAnyAsync<Exception>(() => SendConfirmAsync(mcp, token, receipt, cut.Token));
        drop[0] = () => Task.CompletedTask;
        var after = await ResultAsync(mcp, token, "action_status_v1", new { draft = invite.Draft });
        Assert.Equal(("done", "Invitar usuario: ines@dondomingo.example"), (after.State, after.View.GetProperty("summary").GetString()));
        Assert.Equal("done", (await ResultAsync(mcp, token, "action_confirm_v1", new { receipt })).State);
        Assert.Equal(1, await McpAuditAsync(owner));

        // Una edición no deja recibo: dice cómo está ahora, sin afirmar quién la hizo, y repetirla no guarda de nuevo.
        var edit = await ReviewAsync(mcp, token, "roles_edit_review_v1", new { target = "Ventas", name = "Ventas Norte" });
        var editReceipt = await ReceiptAsync(mcp, token, edit);
        using var cutEdit = new CancellationTokenSource();
        drop[0] = cutEdit.CancelAsync;
        await Assert.ThrowsAnyAsync<Exception>(() => SendConfirmAsync(mcp, token, editReceipt, cutEdit.Token));
        drop[0] = () => Task.CompletedTask;
        var now = await ResultAsync(mcp, token, "action_status_v1", new { draft = edit.Draft });
        McpViewSchema.AssertValid(now.View);
        Assert.Equal(("unconfirmed", "Ahora figura así: Ventas Norte · Nombre: Ventas Norte"), (now.State, now.View.GetProperty("currentSummary").GetString()));
        Assert.DoesNotContain("Ventas", now.Text, StringComparison.Ordinal);
        Assert.Equal(RequestErrors.ConcurrencyConflict.Code, await RejectedAsync(mcp, token, "action_confirm_v1", new { receipt = editReceipt }));
        Assert.Equal(2, await McpAuditAsync(owner));
    }

    [Fact]
    public async Task Creating_editing_and_removing_in_each_area_go_through_the_same_view()
    {
        var (owner, organization, _) = await FormsTestData.BusinessAsync(factory, "Confirmar por familia");
        using var client = owner;
        await McpTestData.EnableAsync(factory, organization);
        await WhatsAppAttentionJourney.EnableAsync(factory, organization, Ct);
        await AssistantTestData.EnableAsync(factory, organization);
        var (id, token) = await McpTestData.IssueWithIdAsync(owner, Permissions.Roles.Manage, Permissions.Users.Read, Permissions.Forms.Manage, Permissions.WhatsApp.Manage);
        using var host = Host(Verified(id, token));
        using var mcp = McpTestData.Client(host);

        foreach (var (tool, arguments) in new (string, object)[]
        {
            ("roles_create_review_v1", new { name = "Compras", scope = "Organization", permissions = new[] { Permissions.Users.Read } }),
            ("roles_edit_review_v1", new { target = "Compras", name = "Compras Norte" }),
            ("roles_remove_review_v1", new { target = "Compras Norte" }),
            ("formfolders_create_review_v1", new { name = "Viajes" }),
            ("formfolders_edit_review_v1", new { target = "Viajes", name = "Viajes 2027" }),
            ("formfolders_remove_review_v1", new { target = "Viajes 2027" }),
            ("assistants_create_review_v1", new { name = "Ventas" }),
            ("assistant_agent_edit_review_v2", new { target = "Ventas", name = "Comercial" }),
            ("assistants_remove_review_v1", new { target = "Comercial" }),
            ("whatsappattention_edit_review_v1", new { customersMode = "Assistant" }),
        })
        {
            var review = await ReviewAsync(mcp, token, tool, arguments);
            McpViewSchema.AssertValid(review.View);
            Assert.True(review.State == "ready", $"{tool}: {review.View.GetRawText()}");
            var confirmed = await ConfirmAsync(mcp, token, review);
            Assert.True(confirmed.State == "done", $"{tool}: {confirmed.View.GetRawText()}");
        }
        Assert.DoesNotContain("Compras", await owner.GetStringAsync("/api/roles/paged?pageSize=50", Ct), StringComparison.Ordinal);
        Assert.DoesNotContain("Viajes", await owner.GetStringAsync(FormFolderTestData.Folders + "/menu", Ct), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Turning_the_module_off_with_the_view_open_removes_the_data_and_saves_nothing()
    {
        var (owner, organization, _) = await FormsTestData.BusinessAsync(factory, "Módulo apagado");
        using var client = owner;
        await McpTestData.EnableAsync(factory, organization);
        var (id, token) = await McpTestData.IssueWithIdAsync(owner, Permissions.Forms.Manage, Permissions.Roles.Manage);
        using var host = Host(Verified(id, token));
        using var mcp = McpTestData.Client(host);
        var review = await ReviewAsync(mcp, token, "formfolders_create_review_v1", new { name = "Viajes" });
        var receipt = await ReceiptAsync(mcp, token, review);
        await WhatsAppAttentionJourney.DisableAsync(host, organization, "forms", Ct);

        foreach (var (tool, arguments) in new (string, object)[]
        {
            ("action_update_v1", new { draft = review.Draft }), ("action_options_v1", new { draft = review.Draft, field = "parentFolder" }),
            ("action_confirm_v1", new { draft = review.Draft }), ("action_confirm_v1", new { receipt }), ("action_status_v1", new { draft = review.Draft }),
        })
        {
            var blocked = await ResultAsync(mcp, token, tool, arguments);
            Assert.Equal(("blocked", "moduleOff"), (blocked.State, blocked.View.GetProperty("reason").GetString()));
            Assert.DoesNotContain("Viajes", blocked.View.GetRawText(), StringComparison.Ordinal);
        }
        await WhatsAppAttentionJourney.SetEnabledAsync(host, organization, "forms", true, Ct);
        Assert.Equal(0, await McpAuditAsync(owner));
    }

    /// <summary>
    /// La dirección técnica, palabra por palabra como la usan las integraciones de hoy: los esquemas de crear, editar y quitar, y la
    /// forma de un guardado, de un rechazo y de una herramienta que no existe.
    /// </summary>
    [Fact]
    public async Task The_technical_address_keeps_its_schemas_and_answers()
    {
        var (owner, _) = await BusinessAsync("Técnica igual");
        using var client = owner;
        var (id, token) = await McpTestData.IssueWithIdAsync(owner, Permissions.Users.Invite, Permissions.Users.Manage, Permissions.Roles.Manage);
        using var host = Host(Verified(id, token));
        using var mcp = McpTestData.Client(host);
        using var plain = McpTestData.Client(factory);

        var tools = (await McpTestData.RpcAsync(mcp, token, "tools/list", new { })).GetProperty("result");
        Assert.True(JsonElement.DeepEquals((await McpTestData.RpcAsync(plain, token, "tools/list", new { })).GetProperty("result"), tools));
        var byName = tools.GetProperty("tools").EnumerateArray().ToDictionary(tool => tool.GetProperty("name").GetString()!, StringComparer.Ordinal);
        Assert.All(byName.Values, tool => Assert.False(tool.TryGetProperty("_meta", out var meta) && meta.TryGetProperty("ui", out _)));
        foreach (var (name, required, fields) in new (string, string[], string[])[]
        {
            ("users_invite_v1", ["email", "idempotencyKey"], ["companyId", "companyRoles", "email", "idempotencyKey", "roles"]),
            ("roles_edit_v1", ["target", "version"], ["description", "name", "permissions", "target", "version"]),
            ("users_remove_v1", ["idempotencyKey", "target", "version"], ["idempotencyKey", "target", "version"]),
        })
        {
            var schema = byName[name].GetProperty("inputSchema");
            Assert.Equal(required, schema.GetProperty("required").EnumerateArray().Select(field => field.GetString()).Order(StringComparer.Ordinal));
            Assert.Equal(fields, schema.GetProperty("properties").EnumerateObject().Select(field => field.Name).Order(StringComparer.Ordinal));
            Assert.False(schema.GetProperty("additionalProperties").GetBoolean());
        }

        var invited = await McpTestData.CallAsync(mcp, token, "users_invite_v1", new { email = "pia@dondomingo.example", idempotencyKey = Guid.NewGuid() });
        using var text = JsonDocument.Parse(invited.GetProperty("result").GetProperty("content")[0].GetProperty("text").GetString()!);
        Assert.True(JsonElement.DeepEquals(invited.GetProperty("result").GetProperty("structuredContent"), text.RootElement));
        Assert.Equal(["invitationId"], Names(invited.GetProperty("result").GetProperty("structuredContent")));
        var rejected = await McpTestData.RejectedAsync(mcp, token, "roles_edit_v1", new { target = Guid.NewGuid(), version = 1, name = "Otro" }, RoleNotFound);
        Assert.Equal(["code", "detail", "traceId"], Names(rejected));
        var missing = await McpTestData.CallAsync(mcp, token, "users_invite_review_v1", new { });
        Assert.Equal(-32602, missing.GetProperty("error").GetProperty("code").GetInt32());
    }

    private const string RoleNotFound = RoleErrors.NotFoundCode;

    private static string[] Names(JsonElement value) => [.. value.EnumerateObject().Select(property => property.Name).Order(StringComparer.Ordinal)];

    private static async Task DeactivateAsync(HttpClient owner, Guid company)
    {
        var current = await owner.GetFromJsonAsync<JsonObject>($"/api/companies/{company}", Ct);
        using var changed = await owner.PutAsJsonAsync($"/api/companies/{company}/status", new { status = "Inactive", version = (uint)current!["version"]! }, Ct);
        Assert.True(changed.IsSuccessStatusCode, await changed.Content.ReadAsStringAsync(Ct));
    }

    private static async Task SendConfirmAsync(HttpClient client, string token, string receipt, CancellationToken cut)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, Path)
        {
            Content = JsonContent.Create(new { jsonrpc = "2.0", id = 1, method = "tools/call", @params = new { name = "action_confirm_v1", arguments = new { receipt } } }),
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        request.Headers.Accept.ParseAdd("application/json, text/event-stream");
        using var response = await client.SendAsync(request, cut);
        await response.Content.ReadAsStringAsync(cut);
    }
}
