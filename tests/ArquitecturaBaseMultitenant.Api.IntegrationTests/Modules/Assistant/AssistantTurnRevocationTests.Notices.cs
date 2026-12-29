using ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Forms;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Notifications;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Forms;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Moment = ArquitecturaBaseMultitenant.Api.IntegrationTests.TestFeatures.AssistantTurns.AssistantTurnTestProvider.Moment;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Assistant;

/// <summary>Interrumpe la campana y las aprobaciones con otra sesión, antes del modelo o del primer texto.</summary>
public sealed partial class AssistantTurnRevocationTests
{
    [Theory]
    [InlineData("PER", false)]
    [InlineData("MOD", true)]
    public async Task Notices_cut_the_answer_but_keep_an_independent_unread_source(string prefix, bool module)
    {
        using var asker = await AskerAsync();
        var (role, revoke) = await stage.GrantAsync(asker.MemberId, Permissions.Forms.ApprovalsDecide, null);
        var (form, _) = await PendingAsync(prefix, role);
        Ask("my_notices", []);
        var answer = await asker.AskAsync(await asker.ConversationAsync(), Moment.BeforeText,
            module ? () => stage.SwitchAsync("forms", false) : revoke);

        var read = Session.LastToolResult();
        Assert.Contains($"Privado {prefix}", read, StringComparison.Ordinal);
        Assert.Contains("\"totalCount\":2", read, StringComparison.Ordinal);
        Assert.DoesNotContain(form.ToString("D"), read, StringComparison.Ordinal);
        await AssertCutAsync(asker, answer, string.Empty);
        await AssertRemainingNoticeAsync(asker, prefix);
    }

    [Fact]
    public async Task Notices_revoke_after_the_area_read_before_the_next_provider_call()
    {
        using var asker = await AskerAsync();
        var (role, revoke) = await stage.GrantAsync(asker.MemberId, Permissions.Forms.ApprovalsDecide, null);
        await PendingAsync("PRE", role);
        Ask("my_notices", []);
        Provider.ToolResults.Clear();
        stage.Notices.AfterRead = revoke;
        var answer = await asker.AskAsync(await asker.ConversationAsync());

        Assert.Null(stage.Notices.AfterRead);
        Assert.Empty(Provider.ToolResults);
        await AssertCutAsync(asker, answer, string.Empty);
        await AssertRemainingNoticeAsync(asker, "PRE");
    }

    [Fact]
    public async Task Notices_recheck_the_name_of_a_missing_source_even_when_rows_are_unchanged()
    {
        using var asker = await AskerAsync();
        var revoke = await GrantAsync(asker, Permissions.Users.Read);
        Ask("my_notices", []);
        var answer = await asker.AskAsync(await asker.ConversationAsync(), Moment.BeforeText, revoke);

        var partial = Session.LastToolResult();
        Assert.Contains("\"partial\":true", partial, StringComparison.Ordinal);
        Assert.True(partial.Contains("los métodos de ingreso", StringComparison.Ordinal)
            || partial.Contains("sign-in methods", StringComparison.Ordinal), partial);
        await AssertCutAsync(asker, answer, string.Empty);
        await AssertRemainingNoticeAsync(asker, "missing");
    }

    private async Task AssertRemainingNoticeAsync(Asker asker, string removed)
    {
        Ask("my_notices", []);
        var answer = await asker.AskAsync(await asker.ConversationAsync());
        Assert.Equal("done", answer.Terminal.Event);
        var read = Session.LastToolResult();
        Assert.DoesNotContain($"Privado {removed}", read, StringComparison.Ordinal);
        Assert.DoesNotContain("keep:1", read, StringComparison.Ordinal);
        Assert.Contains("\"totalCount\":1", read, StringComparison.Ordinal);
        Assert.Contains("\"unread\":1", read, StringComparison.Ordinal);
        Assert.Contains("\"missing\":[]", read, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("ROL", false)]
    [InlineData("COR", true)]
    public async Task Notices_recheck_the_oldest_approval_even_when_another_task_in_that_form_remains(string prefix, bool correction)
    {
        using var asker = await AskerAsync();
        var (first, revoke) = await stage.GrantAsync(asker.MemberId, Permissions.Forms.ApprovalsDecide, null);
        var (second, _) = await stage.GrantAsync(asker.MemberId, Permissions.Forms.ApprovalsDecide, null);
        var (form, oldest) = await PendingAsync(prefix, first, second);

        void AskApprovals() => Ask("my_approvals", new() { ["page"] = 1, ["pageSize"] = 10 });
        AskApprovals();
        var answer = await asker.AskAsync(await asker.ConversationAsync(), Moment.BeforeText,
            correction ? () => CorrectAsync(asker, oldest, first) : revoke);
        var read = Session.LastToolResult();
        Assert.Contains(prefix + "-000001", read, StringComparison.Ordinal);
        Assert.Contains("\"pending\":2", read, StringComparison.Ordinal);
        Assert.DoesNotContain(form.ToString("D"), read, StringComparison.Ordinal);
        Assert.DoesNotContain(oldest.ToString("D"), read, StringComparison.Ordinal);
        await AssertCutAsync(asker, answer, string.Empty);

        AskApprovals();
        var current = await asker.AskAsync(await asker.ConversationAsync());
        Assert.Equal("done", current.Terminal.Event);
        var fresh = Session.LastToolResult();
        Assert.Contains(prefix + "-000002", fresh, StringComparison.Ordinal);
        Assert.DoesNotContain(prefix + "-000001", fresh, StringComparison.Ordinal);
        Assert.Contains("\"pending\":1", fresh, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Notices_own_submissions_keep_only_the_authorized_state_and_account()
    {
        using var asker = await AskerAsync();
        await stage.SwitchAsync("forms", true);
        await GrantAsync(asker, Permissions.Forms.RecordsCreate);
        var (role, _) = await stage.GrantAsync(asker.MemberId, Permissions.Forms.ApprovalsDecide, null);
        var now = Session.Host.Services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
        var (form, _, ids) = await FormsTestData.SeedPublishedFormAsync(Session.Factory, TenantId, asker.UserId,
            "Propia", "OWN", 1, now.AddHours(-1));
        Ask("my_submissions", new() { ["page"] = 1, ["pageSize"] = 10 });
        var answer = await asker.AskAsync(await asker.ConversationAsync(), Moment.BeforeText, () => stage.SaveAsync(async (_, db, ct) =>
        {
            var row = await db.Set<FormRecord>().SingleAsync(record => record.Id == ids[0], ct);
            row.RequestApproval();
            db.Add(FormApprovalTask.Create(form, row.Id, role, now, false, true));
        }));
        Assert.Contains("Received", Session.LastToolResult(), StringComparison.Ordinal);
        await AssertCutAsync(asker, answer, string.Empty);
        Ask("my_submissions", new() { ["page"] = 1, ["pageSize"] = 10 });
        Assert.Equal("done", (await asker.AskAsync(await asker.ConversationAsync())).Terminal.Event);
        Assert.Contains("PendingApproval", Session.LastToolResult(), StringComparison.Ordinal);
        Assert.Contains("\"totalCount\":1", Session.LastToolResult(), StringComparison.Ordinal);
    }

    private async Task<(Guid Form, Guid Oldest)> PendingAsync(string prefix, params Guid[] roles)
    {
        await stage.SwitchAsync("forms", true);
        var now = Session.Host.Services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
        var (form, _, ids) = await FormsTestData.SeedPublishedFormAsync(Session.Factory, TenantId, Session.Account.UserId,
            $"Privado {prefix}", prefix, roles.Length, now.AddHours(-1));
        await stage.SaveAsync(async (_, db, ct) =>
        {
            var rows = await db.Set<FormRecord>().Where(row => ids.Contains(row.Id)).OrderBy(row => row.Number).ToListAsync(ct);
            foreach (var row in rows)
            {
                row.RequestApproval();
                db.Add(FormApprovalTask.Create(form, row.Id, roles[row.Number - 1], now.AddMinutes(row.Number - 5), false, true));
            }
        });
        return (form, ids[0]);
    }

    private Task CorrectAsync(Asker asker, Guid id, Guid role) => stage.SaveAsync(async (services, db, ct) =>
    {
        var now = services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
        var old = await db.Set<FormRecord>().SingleAsync(row => row.Id == id, ct);
        old.Supersede(now);
        (await db.Set<FormApprovalTask>().SingleAsync(task => task.RecordId == id, ct)).Close();
        var replacement = old.CreateCorrection(old.VersionId, $"web:{Guid.CreateVersion7():D}", "Corrección", asker.UserId, now);
        replacement.RequestApproval();
        db.AddRange(replacement, FormApprovalTask.Create(old.DefinitionId, replacement.Id, role, now, false, true));
    });

    public sealed partial class Stage
    {
        internal RemainingNotice Notices { get; } = new();

        private void RegisterNotices(IServiceCollection services)
        {
            services.AddSingleton<INotificationSource>(Notices);
            services.AddSingleton<INotificationSource, MissingNotice>();
        }
    }

    /// <summary>Fuente independiente de Formularios. Permite interrumpir luego de leer las anteriores.</summary>
    internal sealed class RemainingNotice : INotificationSource
    {
        internal Func<Task>? AfterRead { get; set; }

        public async Task<IReadOnlyList<NotificationItem>> ListAsync(NotificationContext context, CancellationToken cancellationToken)
        {
            if (AfterRead is { } change)
            {
                AfterRead = null;
                await Asker.OutsideAsync(change);
            }
            return [new NotificationItem("keep:1", "keep", new Dictionary<string, string>(), DateTime.UnixEpoch, "/", false)];
        }
    }

    /// <summary>La identificación de un área que falla exige conservar el permiso que permitió conocerla.</summary>
    private sealed class MissingNotice : INotificationSource
    {
        public string Area => "personalLoginMethod";

        public Task<IReadOnlyList<NotificationItem>> ListAsync(NotificationContext context, CancellationToken cancellationToken)
        {
            if (!context.Can(Permissions.Users.Read)) return Task.FromResult<IReadOnlyList<NotificationItem>>([]);
            context.ConfirmAccess();
            throw new InvalidOperationException("Área no disponible");
        }
    }
}
