using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Capabilities;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Tools;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Platform;
using ArquitecturaBaseMultitenant.Domain.Users;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Assistant;

/// <summary>Preguntas 1 a 11 por escrito en Plataforma, con autorización vigente y revocada.</summary>
public sealed partial class AssistantToolsExecutionTests
{
    private const string Cleanup = "rate-limit.counter-cleanup";
    private static readonly string[] JobKeys = ["platform_jobs", "platform_job", "platform_job_preview", "platform_stuck_work", "platform_queues"];

    [Fact]
    public async Task Job_questions_use_real_panel_data_and_disappear_even_by_key_after_revocation()
    {
        var ct = AssistantTestData.Ct;
        using var client = AssistantTestData.Client(factory);
        var account = await AccountJourney.RegisterAsync(factory, client, ct);
        await PlatformOperators.GrantAsync(factory.Services, account.UserId,
            [PlatformPermissions.Assistant.Use, PlatformPermissions.Jobs.Read], ct);
        var actor = new Actor(account.UserId, Access.Platform);
        using var host = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.Replace(ServiceDescriptor.Singleton<ICurrentUser>(actor));
            services.Replace(ServiceDescriptor.Singleton<ILegalAcceptanceService>(new MutableLegal()));
        }));
        using var scope = host.Services.CreateScope();
        var services = scope.ServiceProvider;
        await AssistantExecutionActorTests.AcceptNoticeAsync(services);
        var catalog = services.GetRequiredService<AssistantToolCatalog>();
        var tools = JobKeys.Select(key => catalog.All.Single(tool => tool.Key == key)).ToArray();
        Assert.All(tools, tool => Assert.Equal(Access.Platform, tool.Access));
        await CheckJobQuestionsAsync(services, catalog);
        await CheckPanelAccessAsync(services, true);
        await PlatformOperators.GrantAsync(factory.Services, account.UserId, [PlatformPermissions.Assistant.Use], ct);
        await CheckPanelAccessAsync(services, false);

        foreach (var access in new[] { Access.Platform, Access.Consumer, Access.Business })
        {
            actor.Access = access;
            foreach (var tool in tools)
            {
                Assert.False(await tool.IsAvailableAsync(ct));
                var arguments = tool.Key == "platform_job" ? Args(new { jobId = Cleanup })
                    : tool.Key == "platform_job_preview" ? Args(new { jobId = Cleanup, timeOfDay = "04:00", timeZoneId = "UTC" }) : Args(new { });
                Assert.True((await tool.ExecuteAsync(arguments, ct)).IsFailure);
            }
        }
    }

    private static async Task CheckJobQuestionsAsync(IServiceProvider services, AssistantToolCatalog catalog)
    {
        var ct = AssistantTestData.Ct;
        var runs = services.GetRequiredService<IScheduledJobRunService>();
        var completed = (await runs.StartAsync(Cleanup, ct)).Value.Number;
        Assert.True((await runs.FinishAsync(completed, new(JobRunOutcome.Completed), ct)).IsSuccess);
        await ScheduledJobHistory.PassADayAsync(services, Cleanup, ct);
        var partial = (await runs.StartAsync(Cleanup, ct)).Value.Number;
        Assert.True((await runs.FinishAsync(partial, new(JobRunOutcome.Partial, JobRunReason.ScopesFailed,
            FailedScopes: 1, HasPendingWork: true), ct)).IsSuccess);

        // 1, 3 y 9. La ejecución identifica la corrida, nunca la organización en que falló.
        var jobs = await ReadAsync("platform_jobs", new { attention = true });
        var job = Assert.Single(jobs.GetProperty("items").EnumerateArray(), row => row.GetProperty("jobId").GetString() == Cleanup);
        Assert.Equal(1, job.GetProperty("lastRun").GetProperty("failedScopes").GetInt32());
        Assert.All(jobs.GetProperty("items").EnumerateArray(), row => Assert.True(row.GetProperty("needsAttention").GetBoolean()));
        var detail = await ReadAsync("platform_job", new { jobId = Cleanup, number = partial });
        Assert.Equal(partial, Assert.Single(detail.GetProperty("history").EnumerateArray()).GetProperty("number").GetInt64());
        Assert.Equal(JsonValueKind.String, detail.GetProperty("lastCompletedAtUtc").ValueKind);
        Assert.True(detail.GetProperty("partialLast30Days").GetInt32() >= 1);
        Assert.Equal(job.GetProperty("partialLast30Days").GetInt32(), detail.GetProperty("partialLast30Days").GetInt32());
        Assert.Equal(job.GetProperty("failuresLast30Days").GetInt32(), detail.GetProperty("failuresLast30Days").GetInt32());

        // 2. Qué borra y cuándo corre, usando el mismo dato que la ficha.
        if (InstalledModules.IsInstalled("WhatsApp"))
        {
            var messageJob = await ReadAsync("platform_job", new { jobId = "whatsapp.message-retention" });
            Assert.Contains("chat", messageJob.GetProperty("purpose").GetString()!, StringComparison.OrdinalIgnoreCase);
            Assert.True(messageJob.TryGetProperty("nextRunAtUtc", out _));
        }

        // 10. Los turnos de otro horario, sin guardar nada.
        var preview = await catalog.Find("platform_job_preview")!.ExecuteAsync(
            Args(new { jobId = Cleanup, days = new[] { 7 }, timeOfDay = "04:00", timeZoneId = "UTC" }), ct);
        var turns = Projection(Assert.IsType<AssistantCapabilityProjectionToolData>(preview.Value)).GetProperty("nextRunsUtc");
        Assert.Equal(3, turns.GetArrayLength());
        Assert.All(turns.EnumerateArray(), turn => Assert.Equal((DayOfWeek.Sunday, 4), (turn.GetDateTime().DayOfWeek, turn.GetDateTime().Hour)));

        // 4, 5 y 8. La lectura es actual y agregada. El filtro por función no amplía el resultado.
        var stuck = await ReadAsync("platform_stuck_work", new { });
        var function = stuck.GetProperty("items")[0].GetProperty("name").GetString();
        var selected = await ReadAsync("platform_stuck_work", new { function });
        Assert.Equal(function, Assert.Single(selected.GetProperty("items").EnumerateArray()).GetProperty("name").GetString());
        var queues = await ReadAsync("platform_queues", new { });
        Assert.Equal(JsonValueKind.Array, queues.GetProperty("queues").ValueKind);
        Assert.Equal(JsonValueKind.Array, queues.GetProperty("messages").ValueKind);

        async Task<JsonElement> ReadAsync(string key, object arguments)
        {
            var tool = catalog.Find(key)!;
            Assert.True(await tool.IsAvailableAsync(ct));
            var response = await tool.ExecuteAsync(Args(arguments), ct);
            Assert.True(response.IsSuccess, response.IsFailure ? response.Error.Code : "");
            var projection = Assert.IsType<AssistantCapabilityProjectionToolData>(response.Value);
            Assert.Empty(projection.SubjectUserIds);
            Assert.Empty(projection.SubjectMemberIds);
            Assert.Empty(projection.SubjectLabels);
            var data = Projection(projection);
            Assert.True(data.GetProperty("total").GetInt32() >= 0);
            Assert.Equal(DateTimeKind.Utc, data.GetProperty("observedAtUtc").GetDateTime().Kind);
            AssertAnonymous(data, key == "platform_queues");
            return data;
        }
    }

    private static async Task CheckPanelAccessAsync(IServiceProvider services, bool allowed)
    {
        var ct = AssistantTestData.Ct;
        var screens = services.GetRequiredService<AssistantScreenCatalog>();
        var policy = services.GetRequiredService<AssistantScreenContextPolicy>();
        foreach (var suffix in new[] { "", ".detail", ".stuck", ".technical" })
        {
            var entry = screens.FindByKey(Access.Platform, "platform.jobs" + suffix)!;
            Assert.Equal(allowed, await policy.CanOpenScreenAsync(entry.Screen, ct));
            Assert.Null(screens.FindByKey(Access.Business, entry.Screen.Key));
            Assert.Null(screens.FindByKey(Access.Consumer, entry.Screen.Key));
        }

        // 6, 7, 10 y 11. Ayuda para interpretar el estado y explicar qué se confirma en la pantalla.
        var catalog = services.GetRequiredService<AssistantToolCatalog>();
        var visible = (await catalog.ListAsync(ct)).Select(t => t.Key).ToHashSet(StringComparer.Ordinal);
        Assert.All(JobKeys, key => Assert.Equal(allowed, visible.Contains(key)));
        var help = await catalog.Find("help_article")!.ExecuteAsync(Args(new { topicKey = "platform.jobs" }), ct);
        var articles = Assert.IsType<AssistantHelpToolData>(help.Value).Articles;
        if (!allowed) { Assert.Empty(articles); return; }
        var article = Assert.Single(articles);
        Assert.Equal("platform.jobs", article.TopicKey);
        Assert.Equal(InstalledModules.IsInstalled("WhatsApp"), article.Text.Contains("WhatsApp", StringComparison.Ordinal));
        Assert.Contains("A revisar", article.Text, StringComparison.Ordinal);
        Assert.Contains("No puedo ejecutar un trabajo", article.Text, StringComparison.Ordinal);
    }

    private static void AssertAnonymous(JsonElement data, bool technical)
    {
        if (data.ValueKind == JsonValueKind.Array)
            foreach (var item in data.EnumerateArray()) AssertAnonymous(item, technical);
        if (data.ValueKind != JsonValueKind.Object) return;
        foreach (var field in data.EnumerateObject())
        {
            Assert.DoesNotContain(field.Name, new[] { "email", "userId", "memberId", "tenantId", "recipient",
                "fullName", "displayName", "organizationName", "phone", "actor", "accountId" });
            if (!technical) Assert.DoesNotContain(field.Name, new[] { "queue", "contract", "key", "reason" });
            if (field.Value.ValueKind == JsonValueKind.String)
                Assert.DoesNotContain("@", field.Value.GetString()!, StringComparison.Ordinal);
            AssertAnonymous(field.Value, technical);
        }
    }
}
