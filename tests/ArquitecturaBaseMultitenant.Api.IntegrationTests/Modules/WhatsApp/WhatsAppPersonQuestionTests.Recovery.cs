using System.Net;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Assistant;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using Microsoft.EntityFrameworkCore;
using static ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.WhatsApp.WhatsAppEmployeeJourney;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.WhatsApp;

/// <summary>Ninguna pregunta queda sin respuesta ni se contesta dos veces: lo que ya contestó otro, las que esperan y los avisos.</summary>
public sealed partial class WhatsAppPersonQuestionTests
{
    private const string Link = "/org/asistente/whatsapp";

    [Fact]
    public async Task A_suggested_draft_does_not_take_the_place_of_the_question_that_waits_for_the_permission()
    {
        await using var scene = await Scene.StartAsync(factory);
        await AssistantConversationAgentTests.ConfigureAgentAsync(scene.Host.Services, scene.Journey.Tenant);
        var ana = await scene.Journey.EmployeeAsync(Reader);
        Read(scene, "org_invitations", Secret, Invitations());
        await scene.WriteAsync(ana, Question);
        await scene.SendAsync();
        Assert.Single(scene.Received(ana));
        // Quien atiende ya tiene un borrador para ese mismo mensaje.
        Assert.NotNull((await scene.ChatAsync(ana)).AssistantDraftActionId);

        await AllowAndResumeAsync(scene, ana);
        Assert.Single(scene.Received(ana), text => text.Contains(Secret, StringComparison.Ordinal));
        Assert.Equal(2, scene.Received(ana).Count);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task What_the_bot_or_a_person_already_answered_is_not_answered_again_after_the_permission(bool person)
    {
        await using var scene = await Scene.StartAsync(factory);
        await AssistantConversationAgentTests.ConfigureAgentAsync(scene.Host.Services, scene.Journey.Tenant);
        if (!person) await scene.AttendWithAssistantAsync();
        var ana = await scene.Journey.EmployeeAsync(Reader);
        Read(scene, "org_invitations", Secret, Invitations());
        await scene.WriteAsync(ana, Question);
        await scene.SendAsync();
        if (person)
            await scene.Journey.InTenantAsync(async db =>
            {
                var chat = await db.Set<WhatsAppChat>().SingleAsync(row => row.WaId == ana.Phone, Ct);
                db.Add(WhatsAppChatMessage.Outbound(chat.Id, WhatsAppChatMessageKind.Text, Guid.NewGuid(), "Bruno", "Ahora te cuento", Guid.NewGuid(), null,
                    TimeProvider.System.GetUtcNow().UtcDateTime));
            });
        // WhatsApp contesta siempre: con el asistente de Internos va su respuesta y además el enlace, que no promete otra.
        else
        {
            Assert.Equal(2, scene.Received(ana).Count);
            var link = Assert.Single(scene.Received(ana), text => text.Contains(Link, StringComparison.Ordinal));
            Assert.DoesNotContain("queda esperando", link, StringComparison.Ordinal);
        }

        // La pantalla del permiso tampoco anuncia una respuesta que no va a llegar.
        Assert.Equal(System.Text.Json.JsonValueKind.Null, Assert.Single((await StateAsync(ana.Client)).GetProperty("phones").EnumerateArray())
            .GetProperty("pendingQuestionAtUtc").ValueKind);
        var before = scene.Received(ana).Count;
        await AllowAndResumeAsync(scene, ana);
        Assert.Equal(before, scene.Received(ana).Count);
        Assert.Equal(0, scene.Model.Calls);
        await scene.WriteAsync(ana, Question);
        await scene.AnswerAsync();
        Assert.Single(scene.Received(ana), text => text.Contains(Secret, StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_question_refused_by_the_daily_limit_wakes_the_next_one()
    {
        await using var scene = await Scene.StartAsync(factory);
        var ana = await scene.Journey.EmployeeAsync(Reader);
        Read(scene, "org_invitations", Secret, Invitations());
        await scene.Journey.InTenantAsync(async db =>
        {
            // Le queda una sola, también si en la organización todavía es ayer.
            var limit = (await db.Set<AssistantPlatformSettings>().AsNoTracking().SingleAsync(Ct)).DailyMessageLimit;
            var today = DateOnly.FromDateTime(TimeProvider.System.GetUtcNow().UtcDateTime);
            foreach (var day in new[] { today.AddDays(-1), today })
            {
                var quota = AssistantPlatformKeyDailyQuota.Create(ana.UserId, scene.Journey.Tenant, day);
                for (var used = 1; used < limit; used++) { quota.Reserve(); quota.Consume(); }
                db.Add(quota);
            }
        });
        await scene.AllowAsync(ana);
        await WaitBehindTheFirstAsync(scene, ana, Question, "¿Qué invitaciones hay esta semana?", "¿Qué invitaciones quedan pendientes?");
        await scene.AnswerAsync();

        var received = scene.Received(ana);
        Assert.Single(received, text => text.Contains(Secret, StringComparison.Ordinal));
        Assert.Equal(2, received.Count(text => text.Contains("Usaste tus ", StringComparison.Ordinal)));
        Assert.Equal(3, received.Count);
    }

    [Fact]
    public async Task Deleting_the_conversation_that_was_being_answered_does_not_leave_the_next_question_behind()
    {
        await using var scene = await Scene.StartAsync(factory);
        var ana = await scene.Journey.EmployeeAsync(Reader);
        Read(scene, "org_invitations", Secret, Invitations());
        await scene.AllowAsync(ana);
        await WaitBehindTheFirstAsync(scene, ana, Question, "¿Qué invitaciones hay esta semana?");
        await DeleteConversationAsync(ana);
        // Borrarla despierta a la que espera. Si ese aviso se pierde, vuelve sola un rato después.
        scene.Queue.Lose(message => message is DeliverWhatsAppPersonAnswer);
        await scene.Queue.DeliverAsync(scene.Host, Ct, within: TimeSpan.FromMinutes(5));
        await scene.SendAsync();
        Assert.Single(scene.Received(ana), text => text.Contains(Secret, StringComparison.Ordinal));
    }

    [Fact]
    public async Task Deleting_the_conversation_while_it_is_answered_still_passes_the_chat_to_the_person_that_was_asked_for()
    {
        await using var scene = await Scene.StartAsync(factory);
        await scene.AttendWithAssistantAsync();
        var ana = await scene.Journey.EmployeeAsync(Reader);
        Read(scene, "org_invitations", Secret, Invitations());
        await scene.AllowAsync(ana);
        await scene.WriteAsync(ana, "Quiero hablar con una persona", Question);
        var ask = Assert.Single(scene.Queue.Pending, signal => signal.Message is AskWhatsAppPersonQuestion).Message;
        scene.Queue.Lose();
        await SignalQueue.ConsumeAsync(scene.Host, ask, Ct);
        Assert.Contains(scene.Queue.Pending, signal => signal.Message is ExecuteAssistantTurn);
        await DeleteConversationAsync(ana);
        var removed = Assert.Single(scene.Queue.Pending, signal => signal.Message is DeliverWhatsAppPersonAnswer { Removed: true }).Message;
        await scene.AnswerAsync();

        var chat = await scene.ChatAsync(ana);
        Assert.Equal((WhatsAppAttentionMode.Person, WhatsAppNeedsPersonReason.RequestedPerson), (chat.AttentionMode, chat.NeedsPersonReason));
        Assert.NotNull(chat.WaitingSinceUtc);
        // La cola lo repite: el pase va una sola vez y no llega nada de lo que se había consultado.
        await SignalQueue.ConsumeAsync(scene.Host, removed, Ct);
        await scene.AnswerAsync();
        Assert.Contains("Te paso con una persona", Assert.Single(scene.Received(ana)), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("answered")]
    [InlineData("waiting")]
    [InlineData("person")]
    public async Task An_audio_transcribed_after_the_next_text_still_reaches_the_assistant(string next)
    {
        const string said = "decime cuántas invitaciones hay";
        await using var scene = await Scene.StartAsync(factory);
        var ana = await scene.Journey.EmployeeAsync(Reader);
        Read(scene, "org_invitations", Secret, Invitations());
        await scene.AllowAsync(ana);
        await scene.WriteAsync(ana, "hola");
        await scene.PassAsync(ana, TimeSpan.FromMinutes(1));
        var audio = await scene.AddAudioAsync(ana);
        await scene.Journey.ReceiveAsync(ana, Question);
        if (next != "waiting")
        {
            await scene.BurstAsync(ana);
            await scene.AnswerAsync();
            Assert.Single(scene.Received(ana));
            Assert.NotNull((await scene.ChatAsync(ana)).WaitingSinceUtc);
        }
        if (next == "person")
            await scene.Journey.InTenantAsync(async db =>
            {
                var chat = await db.Set<WhatsAppChat>().SingleAsync(row => row.WaId == ana.Phone, Ct);
                db.Add(WhatsAppChatMessage.Outbound(chat.Id, WhatsAppChatMessageKind.Text, Guid.NewGuid(), "Bruno", "Son dos", Guid.NewGuid(), null,
                    TimeProvider.System.GetUtcNow().UtcDateTime));
            });

        await scene.TranscribeAsync(ana, audio, said);
        var late = Assert.Single(scene.Queue.Pending, signal => signal.Message is AskWhatsAppPersonQuestion).Message;
        await scene.AnswerAsync();
        if (next == "waiting")
        {
            // El texto siguiente todavía no se atendió: el audio espera a esa ráfaga para no contestarse dos veces.
            Assert.Empty(scene.Received(ana));
            await scene.BurstAsync(ana);
            await scene.Queue.DeliverAsync(scene.Host, Ct, within: TimeSpan.FromMinutes(1));
            await scene.AnswerAsync();
        }
        // La cola repite la señal.
        await SignalQueue.ConsumeAsync(scene.Host, late, Ct);
        await scene.AnswerAsync();

        Assert.Equal(next == "person" ? 1 : 2, scene.Received(ana).Count);
        Assert.Equal(next != "person", scene.Model.Contexts.Any(context => context.Contains(said, StringComparison.Ordinal)));
        if (next != "person") Assert.Null((await scene.ChatAsync(ana)).WaitingSinceUtc);
    }

    [Fact]
    public async Task A_question_whose_references_were_cleared_by_retention_never_blocks_the_others()
    {
        await using var scene = await Scene.StartAsync(factory);
        var ana = await scene.Journey.EmployeeAsync(Reader);
        Read(scene, "org_invitations", Secret, Invitations());
        await scene.AllowAsync(ana);
        await WaitBehindTheFirstAsync(scene, ana, Question, "¿Qué invitaciones hay esta semana?", "¿Qué invitaciones quedan pendientes?");
        var chat = await scene.ChatAsync(ana);
        Guid cleared = default;
        await scene.Journey.InTenantAsync(async db =>
        {
            var second = (await db.Set<WhatsAppAssistantAction>().Where(row => row.ChatId == chat.Id && row.Kind == WhatsAppPersonActionKind.Question)
                .OrderBy(row => row.DecidedAtUtc).ToListAsync(Ct))[1];
            second.ClearRetainedContent();
            cleared = second.TurnId;
        });
        await SignalQueue.ConsumeAsync(scene.Host, new AskWhatsAppPersonQuestion(scene.Journey.Tenant, chat.Id, cleared), Ct);
        await scene.AnswerAsync();
        Assert.Equal(2, scene.Received(ana).Count(text => text.Contains(Secret, StringComparison.Ordinal)));
        await scene.Journey.InTenantAsync(async db => Assert.False(await db.Set<WhatsAppAssistantAction>()
            .AnyAsync(row => row.ChatId == chat.Id && row.Kind == WhatsAppPersonActionKind.Question && row.ConsolidatedAtUtc == null, Ct)));
    }

    [Fact]
    public async Task The_link_comes_once_per_notice_and_again_after_cutting_the_permission()
    {
        await using var scene = await Scene.StartAsync(factory);
        var ana = await scene.Journey.EmployeeAsync(Reader);
        Read(scene, "org_invitations", Secret, Invitations());
        await AskTwiceAsync();

        // Lo permitió y lo cortó: la próxima vez recibe otra vez cómo retomarlo, sin repetirlo en cada mensaje.
        await AllowAndResumeAsync(scene, ana);
        await CutAsync(ana);
        await AskTwiceAsync();

        // Un aviso anterior, de otra versión o de cuando estuvo antes en la organización, no cuenta.
        foreach (var older in new Func<WhatsAppPersonNotice, WhatsAppPersonNotice>[]
            { notice => notice with { Version = "anterior" }, notice => notice with { PeriodId = Guid.NewGuid() } })
        {
            var chat = await scene.ChatAsync(ana);
            await scene.Journey.InTenantAsync(async db =>
            {
                var last = await db.Set<WhatsAppAssistantAction>().Where(row => row.ChatId == chat.Id && row.Kind == WhatsAppPersonActionKind.Consent)
                    .OrderByDescending(row => row.DecidedAtUtc).FirstAsync(Ct);
                var details = WhatsAppAssistantActionDetails.Read(last.Details)!;
                db.Entry(last).Property(row => row.Details).CurrentValue =
                    System.Text.Json.JsonSerializer.Serialize(details with { PersonNotice = older(details.PersonNotice!) });
            });
            await AskTwiceAsync();
        }

        async Task AskTwiceAsync()
        {
            var before = Links();
            await scene.WriteAsync(ana, Question);
            await scene.WriteAsync(ana, "¿Qué invitaciones hay esta semana?");
            await scene.SendAsync();
            Assert.Equal(before + 1, Links());
        }

        int Links() => scene.Received(ana).Count(text => text.Contains(Link, StringComparison.Ordinal));
    }

    internal static async Task DeleteConversationAsync(Employee employee)
    {
        using var mine = await employee.Client.GetAsync("/api/organization/assistant/conversations", Ct);
        var conversation = Assert.Single((await WhatsAppAttentionJourney.JsonAsync(mine, Ct)).GetProperty("items").EnumerateArray());
        using var deleted = await employee.Client.DeleteAsync($"/api/organization/assistant/conversations/{conversation.GetProperty("id").GetGuid()}" +
            $"?version={conversation.GetProperty("version").GetUInt32()}", Ct);
        Assert.True(deleted.IsSuccessStatusCode, await deleted.Content.ReadAsStringAsync(Ct));
    }

    /// <summary>La primera ya corre y las demás esperan su cierre, sin otra señal pendiente que las despierte enseguida.</summary>
    private static async Task WaitBehindTheFirstAsync(Scene scene, Employee employee, params string[] questions)
    {
        foreach (var question in questions) await scene.WriteAsync(employee, question);
        var asks = scene.Queue.Pending.Where(signal => signal.Message is AskWhatsAppPersonQuestion).Select(signal => signal.Message).ToArray();
        Assert.Equal(questions.Length, asks.Length);
        scene.Queue.Lose();
        foreach (var ask in asks) await SignalQueue.ConsumeAsync(scene.Host, ask, Ct);
        Assert.Contains(scene.Queue.Pending, signal => signal.Message is ExecuteAssistantTurn);
    }

    private static async Task AllowAndResumeAsync(Scene scene, Employee employee)
    {
        using (var allowed = await AllowAsync(employee)) Assert.Equal(HttpStatusCode.OK, allowed.StatusCode);
        await scene.Queue.DeliverAsync(scene.Host, Ct);
        await scene.BurstAsync(employee);
        await scene.AnswerAsync();
    }
}
