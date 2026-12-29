using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.AI;
using Moment = ArquitecturaBaseMultitenant.Api.IntegrationTests.TestFeatures.AssistantTurns.AssistantTurnTestProvider.Moment;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Assistant;

/// <summary>El segundo pedido al modelo conserva solo lo vigente dentro de la oferta inicial.</summary>
public sealed partial class AssistantTurnRevocationTests
{
    [Theory]
    [InlineData("es-AR", "Invitaciones vencidas", "invitaciones", "Usuarios e invitaciones", "Roles y permisos")]
    [InlineData("en-US", "Expired invitations", "invitations", "Users and invitations", "Roles and permissions")]
    public async Task Selection_discovers_only_the_help_titles_still_allowed(string language, string question, string search,
        string allowed, string denied)
    {
        using var asker = await AskerAsync(language);
        await GrantAsync(asker, Permissions.Users.Read);
        var revoke = await GrantAsync(asker, Permissions.Roles.Read);
        Provider.Requests.Clear();
        Ask("assistant_catalog", new() { ["search"] = search, ["page"] = 1, ["pageSize"] = 10 });
        var answer = await asker.AskAsync(await asker.ConversationAsync(), Moment.BeforeTools, revoke, question: question);
        Assert.True(answer.Terminal.Event == "done", answer.Terminal.Data.ToString());
        Assert.Equal(2, Provider.Requests.Count);
        Assert.DoesNotContain(Provider.Requests.First().Tools, tool => tool.Name == "help_article");
        var (messages, tools) = Provider.Requests.Last();
        using var sent = await AssistantTurnRoomTests.SendAsync(messages, tools);
        Assert.Contains(allowed, sent.RootElement.GetProperty("tools").GetRawText(), StringComparison.Ordinal);
        Assert.DoesNotContain(denied, sent.RootElement.GetRawText(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("es-AR", "Ayuda para crear un informe de roles", "Roles y permisos")]
    [InlineData("en-US", "Help me create a report on roles", "Roles and permissions")]
    public async Task Selection_refreshes_existing_offers_without_adding_new_permissions(string language, string question, string denied)
    {
        using var asker = await AskerAsync(language);
        await stage.SwitchAsync("forms", true);
        await GrantAsync(asker, Permissions.Forms.CatalogsRead);
        await GrantAsync(asker, Permissions.Users.Read);
        await GrantAsync(asker, Permissions.Users.Invite);
        var revokeRead = await GrantAsync(asker, Permissions.Roles.Read);
        var revokeAction = await GrantAsync(asker, Permissions.Roles.Manage);
        Provider.Requests.Clear();
        Ask("assistant_catalog", new() { ["search"] = "audit", ["page"] = 1, ["pageSize"] = 20 });
        var answer = await asker.AskAsync(await asker.ConversationAsync(), Moment.BeforeTools, async () =>
        {
            await revokeRead();
            await revokeAction();
            await stage.SwitchAsync("forms", false);
            await GrantAsync(asker, Permissions.Audit.Read);
            await GrantAsync(asker, Permissions.Users.Manage);
        }, question: question);
        Assert.True(answer.Terminal.Event == "done", answer.Terminal.Data.ToString());
        Assert.Equal(2, Provider.Requests.Count);
        var first = Provider.Requests.First();
        using var before = await AssistantTurnRoomTests.SendAsync(first.Messages, first.Tools);
        var (messages, tools) = Provider.Requests.Last();
        using var sent = await AssistantTurnRoomTests.SendAsync(messages, tools);
        var next = sent.RootElement.GetRawText();
        foreach (var removed in new[] { denied, "org_roles", "roles.create@1", "form_catalogs@1" })
        {
            Assert.Contains(removed, before.RootElement.GetRawText(), StringComparison.Ordinal);
            Assert.DoesNotContain(removed, next, StringComparison.Ordinal);
        }
        var data = sent.RootElement.GetProperty("messages").GetRawText();
        Assert.Contains("members@1", data, StringComparison.Ordinal);
        Assert.Contains("users.invite@1", data, StringComparison.Ordinal);
        Assert.DoesNotContain("org_audit", next, StringComparison.Ordinal);
        Assert.DoesNotContain("audit_entries", next, StringComparison.Ordinal);
        Assert.DoesNotContain("users.edit@1", next, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("es-AR", "invitaciones", "Roles y permisos", true)]
    [InlineData("en-US", "invitations", "Roles and permissions", true)]
    [InlineData("es-AR", "invitaciones", "Roles y permisos", false)]
    public async Task Selection_drops_the_screen_preload_when_its_permission_is_revoked(string language, string search, string title,
        bool lost)
    {
        using var asker = await AskerAsync(language);
        await GrantAsync(asker, Permissions.Users.Read);
        var revoke = await GrantAsync(asker, Permissions.Roles.Read);
        Provider.Requests.Clear();
        Ask("assistant_catalog", new() { ["search"] = search, ["page"] = 1, ["pageSize"] = 10 });
        var answer = await asker.AskAsync(await asker.ConversationAsync(), Moment.BeforeTools, lost ? revoke : () => Task.CompletedTask,
            new { screen = "business.roles" }, search);
        Assert.True(answer.Terminal.Event == "done", answer.Terminal.Data.ToString());
        Assert.Equal(2, Provider.Requests.Count);
        var first = Provider.Requests.First();
        using var before = await AssistantTurnRoomTests.SendAsync(first.Messages, first.Tools);
        Assert.Contains(title, before.RootElement.GetProperty("messages").GetRawText(), StringComparison.Ordinal);
        var (messages, tools) = Provider.Requests.Last();
        using var sent = await AssistantTurnRoomTests.SendAsync(messages, tools);
        var next = sent.RootElement.GetProperty("messages").GetRawText();
        if (lost)
        {
            Assert.DoesNotContain(title, next, StringComparison.Ordinal);
            Assert.DoesNotContain("business.roles", next, StringComparison.Ordinal);
        }
        else
        {
            Assert.Contains(title, next, StringComparison.Ordinal);
            Assert.Contains("business.roles", next, StringComparison.Ordinal);
        }
        Assert.Contains("org_invitations", sent.RootElement.GetRawText(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("assistant_actions", true)]
    [InlineData("read_action", true)]
    [InlineData("read_action", false)]
    public async Task Selection_rechecks_the_actions_already_read_before_sending_another_request(string tool, bool lost)
    {
        using var asker = await AskerAsync();
        await GrantAsync(asker, Permissions.Users.Read);
        var removeRoles = await GrantAsync(asker, Permissions.Roles.Manage);
        var removeInvitations = await GrantAsync(asker, Permissions.Users.Invite);
        Provider.Requests.Clear();
        Ask(tool, [], 2, step => step == 2 ? new() { ["page"] = 1, ["pageSize"] = 10 }
            : tool == "assistant_actions" ? [] : new() { ["action"] = "roles.create@1" });
        Provider.ToolKeyAt = step => step == 1 ? tool : "org_users";
        try
        {
            var answer = await asker.AskAsync(await asker.ConversationAsync(), Moment.BeforeNextTools,
                lost ? removeRoles : removeInvitations, question: "Crear un rol y consultar usuarios");
            Assert.InRange(Provider.Requests.Count, 2, 3);
            var second = Provider.Requests.ElementAt(1);
            var read = Assert.Single(second.Messages.SelectMany(row => row.Contents).OfType<FunctionResultContent>(),
                item => item.CallId == "isolated-turn-tool");
            Assert.Contains("roles.create@1", Assert.IsType<string>(read.Result), StringComparison.Ordinal);
            using var sent = await AssistantTurnRoomTests.SendAsync(second.Messages, second.Tools);
            Assert.Contains("roles.create@1", sent.RootElement.GetProperty("messages").GetRawText(), StringComparison.Ordinal);
            if (lost)
            {
                Assert.Equal(2, Provider.Requests.Count);
                Assert.Equal("error", answer.Terminal.Event);
                Assert.Equal(AssistantErrors.TurnAccessRevokedCode, answer.Terminal.Data.GetProperty("code").GetString());
            }
            else
            {
                Assert.Equal("done", answer.Terminal.Event);
                Assert.Equal(3, Provider.Requests.Count);
            }
        }
        finally
        {
            Provider.ToolKeyAt = null;
        }
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(true, true)]
    [InlineData(false, false)]
    [InlineData(false, true)]
    public async Task Selection_uses_the_associated_reply_only_while_its_operation_remains_available(bool report, bool revoked)
    {
        using var asker = await AskerAsync();
        var chat = await asker.ConversationAsync();
        var revoke = await GrantAsync(asker, report ? Permissions.Users.Read : Permissions.Roles.Manage);
        // Otra opción queda vigente, para que la existencia de la herramienta común no alcance.
        await GrantAsync(asker, report ? Permissions.Audit.Read : Permissions.Users.Invite);
        if (report)
        {
            Ask("report", new() { ["dataset"] = "members@1", ["query"] = new { metrics = new[] { new { key = "count" } } } });
            var answer = await asker.AskAsync(chat, question: "Informe de usuarios");
            Assert.Equal("done", answer.Terminal.Event);
        }
        else
        {
            await stage.SaveAsync((services, db, _) =>
            {
                var now = services.GetRequiredService<TimeProvider>();
                db.Add(AssistantMessage.Create(chat.Id, "User", "Complete", "Prepará el rol", now.GetUtcNow().UtcDateTime.AddMinutes(-1)));
                return Task.CompletedTask;
            });
            await AssistantTestData.ProposalAsync(Session.Factory, TenantId, chat.Id, asker.UserId, "roles.create", 1,
                new AssistantProposalValues(null, [AssistantTestData.Written("name", "Ventas")]));
        }
        if (revoked) await revoke();
        Ask(null, []);
        var history = await asker.HistoryAsync(chat.Id);
        var reply = Assert.Single(history.Messages.Items, row => row.Role == AssistantMessageRole.Assistant);
        Assert.True(report ? reply.Report is not null : reply.Proposal is not null);
        var following = await asker.AskAsync(history.Conversation, question: "¿Y por empresa?");
        Assert.True(following.Terminal.Event == "done", following.Terminal.Data.ToString());
        Assert.Equal(!revoked, Provider.Requests.Last().Tools.Any(tool => tool.Name == (report ? "report" : "propose_action")));
    }
}
