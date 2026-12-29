using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.TestFeatures.AssistantTurns;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Domain.Authorization;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Assistant;

/// <summary>TR-04. La ficha se vuelve a leer en el turno y el permiso sigue siendo necesario al contestar.</summary>
public sealed partial class AssistantContextTests
{
    [Fact]
    public async Task Job_panel_rereads_the_selected_job_and_removes_the_link_when_read_is_revoked()
    {
        await using var session = await AssistantTurnTestSession.CreateAsync("platform",
            configure: builder => builder.UseSetting("Assistant:Context:WritesEnabled", "true"));
        session.Provider.Release();
        const string id = "rate-limit.counter-cleanup";
        var conversation = await session.ConversationAsync();
        var done = await SendWithContextAsync(session.Client, session.Path, conversation, "¿Qué borra este trabajo?",
            new { screen = "platform.jobs.detail", record = new { type = "job", id } });
        Assert.Equal("done", done.Event);
        var payload = DequeueLast(session.Provider.PreloadedScreenContexts);
        Assert.Contains("\"purpose\"", payload, StringComparison.Ordinal);
        Assert.Contains("\"observedAtUtc\"", payload, StringComparison.Ordinal);
        Assert.DoesNotContain("tenantId", payload, StringComparison.OrdinalIgnoreCase);
        var history = await session.HistoryAsync(conversation.Id, Ct);
        var reply = history!.Messages.Items.Single(message => message.Role == AssistantMessageRole.Assistant);
        Assert.Equal("/plataforma/trabajos?trabajo=" + id, Assert.Single(reply.Sources!).Path);

        await RevokeJobsAsync(session);
        var restricted = await session.HistoryAsync(conversation.Id, Ct);
        var saved = restricted!.Messages.Items.Single(message => message.Role == AssistantMessageRole.Assistant);
        Assert.DoesNotContain(saved.Sources ?? [], item => item.Path is not null);
    }

    // El proveedor de prueba elige la lectura esperada. La petición, el catálogo, la consulta
    // y lo que recibe el modelo recorren el mismo camino que un turno de Plataforma.
    [Fact]
    public async Task Operator_questions_reach_the_expected_read_without_scheduling_or_running_a_job()
    {
        await using var session = await AssistantTurnTestSession.CreateAsync("platform");
        session.Provider.Release();
        const string cleanup = "rate-limit.counter-cleanup";
        (string Question, string Key, string? Job, string Expected)[] questions =
        [
            ("¿Salió todo bien anoche?", "platform_jobs", null, "failuresLast30Days"),
            ("¿Cuándo corre la próxima limpieza de mensajes de WhatsApp y qué borra?", "platform_job", "whatsapp.message-retention", "purpose"),
            ("¿Cuándo anduvo bien por última vez la limpieza de límites de uso?", "platform_job", cleanup, "history"),
            ("¿Hay algo trabado?", "platform_stuck_work", null, "observedAtUtc"),
            ("A un cliente no le llega el código, ¿están saliendo los correos?", "platform_stuck_work", null, "measurement"),
            ("¿Qué quiere decir «A revisar»?", "help_article", null, "A revisar"),
            ("¿Por qué ya no está el retiro de formularios de WhatsApp?", "help_article", null, "WhatsApp"),
            ("¿Ya se arregló lo de ayer?", "platform_stuck_work", null, "observedAtUtc"),
            ("¿Qué organización falló?", "platform_job", cleanup, "failuresLast30Days"),
            ("Pasá la limpieza de límites de uso a los domingos a las 4", "help_article", null, "cambiar el horario"),
            ("Corré ahora la limpieza de respuestas guardadas", "help_article", null, "correr un trabajo"),
        ];
        foreach (var (question, key, job, expected) in questions)
        {
            if (!InstalledModules.IsInstalled("WhatsApp") && question.Contains("WhatsApp", StringComparison.Ordinal)) continue;
            session.Provider.ToolKey = key;
            session.Provider.ToolArguments = key switch
            {
                "help_article" => new() { ["topicKey"] = "platform.jobs" },
                "platform_job" => new() { ["jobId"] = job },
                _ => [],
            };
            var before = session.Provider.ToolResults.Count;
            var conversation = await session.ConversationAsync();
            var result = await SendWithContextAsync(session.Client, session.Path, conversation, question, null);
            Assert.True(result.Event == "done", $"{question} ({key}) {result.Data}");
            Assert.True(session.Provider.ToolResults.Count > before, question);
            Assert.Contains(expected, session.LastToolResult(), StringComparison.Ordinal);
            Assert.DoesNotContain("tenantId", session.LastToolResult(), StringComparison.OrdinalIgnoreCase);
        }
    }

    [Theory]
    [InlineData("platform_jobs")]
    [InlineData("platform_job")]
    [InlineData("platform_stuck_work")]
    [InlineData("platform_queues")]
    [InlineData("help_article")]
    public async Task Jobs_access_taken_away_between_read_and_delivery_stops_the_answer(string key)
    {
        await using var session = await AssistantTurnTestSession.CreateAsync("platform");
        session.Provider.Release();
        var conversation = await session.ConversationAsync();
        var revoked = false;
        session.Provider.Reached = moment =>
        {
            if (moment != AssistantTurnTestProvider.Moment.BeforeText || revoked) return Task.CompletedTask;
            revoked = true;
            using (ExecutionContext.SuppressFlow()) return Task.Run(() => RevokeJobsAsync(session), Ct);
        };
        Dictionary<string, object?> parameters = key switch
        {
            "help_article" => new() { ["topicKey"] = "platform.jobs" },
            "platform_job" => new() { ["jobId"] = "rate-limit.counter-cleanup" },
            "platform_stuck_work" or "platform_jobs" => new() { ["attention"] = true },
            _ => [],
        };
        var answer = await session.AskAsync(conversation.Id, key, parameters);
        Assert.True(revoked);
        Assert.Contains(key == "help_article" ? "platform.jobs" : "observedAtUtc", session.LastToolResult(), StringComparison.Ordinal);
        Assert.DoesNotContain(PlatformPermissions.Jobs.Read, session.LastToolResult(), StringComparison.Ordinal);
        Assert.Equal("error", answer.Event);
        Assert.Equal(AssistantErrors.TurnAccessRevokedCode, answer.Data.GetProperty("code").GetString());
    }

    private static Task RevokeJobsAsync(AssistantTurnTestSession session) =>
        PlatformOperators.GrantAsync(session.Host.Services, session.Account.UserId, [PlatformPermissions.Assistant.Use], Ct);
}
