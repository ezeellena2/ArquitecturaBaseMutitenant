using System.Collections.Concurrent;
using System.Globalization;
using System.Text.Json;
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
    [InlineData("en-US", "ENG", "How many unread notices do I have?", "Pending approval in Privado ENG — 1", "sign-in methods")]
    [InlineData("es-AR", "ESP", "¿Cuántos avisos sin leer tengo?", "1 por aprobar en Privado ESP", "los métodos de ingreso")]
    public async Task Notices_match_the_account_bell_during_the_turn_and_each_recheck(
        string language, string prefix, string question, string expected, string missing)
    {
        using var asker = await AskerAsync(language);
        var (role, _) = await stage.GrantAsync(asker.MemberId, Permissions.Forms.ApprovalsDecide, null);
        await GrantAsync(asker, Permissions.Users.Read);
        await PendingAsync(prefix, role);
        var bell = await asker.BellAsync();
        Assert.Equal(2, bell.Unread);
        Assert.Equal(expected, bell.Items[0].Text);
        Assert.Equal(missing, Assert.Single(bell.Missing));

        var cultures = new ConcurrentQueue<string>();
        stage.Notices.Observe = _ => cultures.Enqueue(CultureInfo.CurrentUICulture.Name);
        try
        {
            Ask("my_notices", []);
            Provider.ToolResults.Clear();
            var answer = await asker.AskAsync(await asker.ConversationAsync(), question: question);
            Assert.Equal("done", answer.Terminal.Event);
            using var payload = JsonDocument.Parse(Assert.Single(Provider.ToolResults));
            var data = payload.RootElement.GetProperty("data");
            Assert.Equal(bell.Unread, data.GetProperty("unread").GetInt32());
            Assert.Equal(bell.Items.Count, data.GetProperty("totalCount").GetInt32());
            Assert.True(cultures.Count > 1, "La lectura debe volver a comprobarse antes de entregar.");
            Assert.All(cultures, culture => Assert.Equal(language, culture));
            Assert.Equal(bell.Items.Select(item => (item.Text, item.OccurredAtUtc, item.Read, item.Group)),
                data.GetProperty("items").EnumerateArray().Select(item => (item.GetProperty("text").GetString()!,
                    item.GetProperty("occurredAtUtc").GetDateTime(), item.GetProperty("read").GetBoolean(), item.GetProperty("group").GetString()!)));
            Assert.Equal(bell.Missing, data.GetProperty("missing").EnumerateArray().Select(item => item.GetString()));
        }
        finally { stage.Notices.Observe = null; }
    }

    [Fact]
    public async Task Concurrent_notice_turns_keep_each_owners_language_and_do_not_change_the_host_default()
    {
        using var first = await AskerAsync("en-US");
        using var second = await AskerAsync("es-AR");
        await GrantAsync(first, Permissions.Users.Read);
        await GrantAsync(second, Permissions.Users.Read);
        var english = await first.ConversationAsync();
        var spanish = await second.ConversationAsync();
        var initial = CultureInfo.DefaultThreadCurrentUICulture;
        var reads = new ConcurrentQueue<(Guid User, string Culture)>();
        stage.Notices.Observe = user => reads.Enqueue((user, CultureInfo.CurrentUICulture.Name));
        try
        {
            Ask("my_notices", []);
            Provider.ToolResults.Clear();
            var answers = await Task.WhenAll(first.AskAsync(english, question: "How many unread notices do I have?"),
                second.AskAsync(spanish, question: "¿Cuántos avisos sin leer tengo?"));
            Assert.All(answers, answer => Assert.Equal("done", answer.Terminal.Event));
            Assert.Contains(reads, read => read.User == first.UserId);
            Assert.Contains(reads, read => read.User == second.UserId);
            Assert.All(reads, read => Assert.Equal(read.User == first.UserId ? (first.UserId, "en-US") : (second.UserId, "es-AR"), read));
            Assert.Equal(initial, CultureInfo.DefaultThreadCurrentUICulture);
        }
        finally { stage.Notices.Observe = null; }
    }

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

    [Theory]
    [InlineData("es-AR", "los métodos de ingreso")]
    [InlineData("en-US", "sign-in methods")]
    public async Task Notices_recheck_the_name_of_a_missing_source_even_when_rows_are_unchanged(string language, string missing)
    {
        using var asker = await AskerAsync(language);
        var revoke = await GrantAsync(asker, Permissions.Users.Read);
        Ask("my_notices", []);
        var answer = await asker.AskAsync(await asker.ConversationAsync(), Moment.BeforeText, revoke);

        var partial = Session.LastToolResult();
        Assert.Contains("\"partial\":true", partial, StringComparison.Ordinal);
        Assert.Contains(missing, partial, StringComparison.Ordinal);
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
        internal Action<Guid>? Observe { get; set; }

        public async Task<IReadOnlyList<NotificationItem>> ListAsync(NotificationContext context, CancellationToken cancellationToken)
        {
            Observe?.Invoke(context.UserId);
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
