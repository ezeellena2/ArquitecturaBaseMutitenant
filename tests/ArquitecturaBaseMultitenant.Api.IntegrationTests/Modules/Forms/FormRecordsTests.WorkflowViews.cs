using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Forms;

public sealed partial class FormRecordsTests
{
    [Fact]
    public async Task Workflow_views_count_only_current_records_and_mark_each_unresolved_record_once()
    {
        var world = await SeedAsync("Vigentes");
        var corrected = FormRecord.CreateMember(world.FormId, world.VersionIds[3], 4, $"web:{Guid.NewGuid():D}",
            FormRecord.WebChannel, world.OwnerId, [], StartUtc.AddHours(3), StartUtc.AddHours(5));
        corrected.RecordCorrection(world.Id(4), "Actualicé los datos", world.OwnerId, StartUtc.AddHours(5));
        corrected.RequestApproval();
        await WriteAsync(world, async (services, ct) =>
        {
            var db = services.GetRequiredService<ApplicationDbContext>();
            var original = await db.Set<FormRecord>().SingleAsync(record => record.Id == world.Id(4), ct);
            original.Supersede(StartUtc.AddHours(5));
            var voided = await db.Set<FormRecord>().SingleAsync(record => record.Id == world.Id(5), ct);
            voided.Void(world.OwnerId, "Carga duplicada", StartUtc.AddHours(5));
            var rules = FormRuleSet.Seal(world.FormId, 1,
                [new FormRule(FormRuleEvent.Received, [], [new FormRuleAction(FormRuleActionKind.NotifySubmitter),
                    new FormRuleAction(FormRuleActionKind.BuildPdf)])], world.OwnerId, StartUtc);
            db.Add(rules);
            corrected.SealRules(rules.Id);
            db.Add(corrected);
            var rule = Assert.Single(rules.ReadRules());
            short position = 0;
            foreach (var action in rule.Actions)
            {
                var execution = FormActionExecution.Create(world.FormId, corrected.Id, rules.Id, rule, action, position++, StartUtc, null);
                execution.Fail("Demo.Failed");
                db.Add(execution);
            }
        });

        var (status, sheet) = await SearchAsync(world, new { sort = "state" });
        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Equal(4, sheet.GetProperty("totalCount").GetInt32());
        var last = sheet.GetProperty("items")[3];
        Assert.Equal(corrected.Id, last.GetProperty("id").GetGuid());
        Assert.Equal("PendingApproval", last.GetProperty("state").GetString());
        Assert.True(last.GetProperty("corrected").GetBoolean());
        Assert.True(last.GetProperty("hasUnresolvedActions").GetBoolean());

        var (_, voidedPage) = await SearchAsync(world, new { filters = new { state = new[] { "Voided" } } });
        Assert.Equal(world.Id(5), Assert.Single(voidedPage.GetProperty("items").EnumerateArray()).GetProperty("id").GetGuid());
        var (_, unresolved) = await SearchAsync(world, new { sort = "-unresolvedActions", filters = new { unresolvedActions = true } });
        Assert.Equal(corrected.Id, Assert.Single(unresolved.GetProperty("items").EnumerateArray()).GetProperty("id").GetGuid());

        var path = $"{FormsTestData.Forms}/{world.FormId}/records";
        var columns = await world.Client.GetFromJsonAsync<JsonElement>($"{path}/columns", Ct);
        Assert.Equal(1, columns.GetProperty("unresolvedActionCount").GetInt32());
        var originalDetail = await world.Client.GetFromJsonAsync<JsonElement>($"{path}/{world.Id(4)}", Ct);
        Assert.Equal("Superseded", originalDetail.GetProperty("state").GetString());
        Assert.Equal(corrected.Id, originalDetail.GetProperty("supersededBy").GetGuid());
        using var dashboard = await world.Client.PostAsJsonAsync($"{path}/dashboard", new { }, Ct);
        Assert.True(dashboard.IsSuccessStatusCode, await dashboard.Content.ReadAsStringAsync(Ct));
        using var data = JsonDocument.Parse(await dashboard.Content.ReadAsStringAsync(Ct));
        Assert.Equal(4, data.RootElement.GetProperty("states").EnumerateArray().Sum(state => state.GetProperty("count").GetInt32()));

        var forms = await world.Client.GetFromJsonAsync<JsonElement>(FormsTestData.Forms, Ct);
        var form = Assert.Single(forms.GetProperty("items").EnumerateArray());
        Assert.Equal(4, form.GetProperty("recordCount").GetInt32());
        Assert.Equal(corrected.Id, form.GetProperty("lastRecord").GetProperty("id").GetGuid());
        var entries = await world.Client.GetFromJsonAsync<JsonElement>($"{FormsTestData.Forms}/entry", Ct);
        var entry = Assert.Single(entries.GetProperty("items").EnumerateArray());
        Assert.Equal(4, entry.GetProperty("ownCount").GetInt32());
        Assert.Equal(corrected.Id, entry.GetProperty("lastOwn").GetProperty("id").GetGuid());
    }
}
