using ArquitecturaBaseMultitenant.Infrastructure.Caching;
using System.Net;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using Microsoft.EntityFrameworkCore;
using static ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.WhatsApp.WhatsAppEmployeeJourney;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.WhatsApp;

/// <summary>
/// E2: un empleado le pregunta a su Asistente por el WhatsApp interno. La respuesta llega solo a su teléfono, con sus permisos de ese
/// momento, y quien atiende Internos ve que se le respondió en privado.
/// </summary>
[Collection(ApiTestGroup.Name)]
public sealed partial class WhatsAppPersonQuestionTests(ApiFactory factory)
{
    private const string Question = "¿Qué invitaciones se vencieron?";
    private const string Secret = "Dos: marta@ejemplo.com y leo@ejemplo.com.";
    private const string Private = "El Asistente le respondió en privado";
    private static readonly string[] Reader = [Permissions.Assistant.Use, Permissions.Users.Read];
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_first_question_waits_for_the_permission_and_then_is_answered_only_to_who_asked()
    {
        await using var scene = await Scene.StartAsync(factory);
        var ana = await scene.Journey.EmployeeAsync(Reader);
        Read(scene, "org_invitations", Secret, Invitations());

        // A Internos lo atienden personas, como viene de fábrica: sin permiso no se lee con IA y el enlace llega una sola vez.
        await scene.WriteAsync(ana, Question);
        await scene.SendAsync();
        var invited = Assert.Single(scene.Received(ana));
        Assert.Contains("/org/asistente/whatsapp?tenant=" + scene.Journey.Tenant, invited, StringComparison.Ordinal);
        Assert.Contains("queda esperando una hora", invited, StringComparison.Ordinal);
        Assert.Empty(scene.Intent.Seen);
        Assert.Equal(0, scene.Model.Calls);
        Assert.DoesNotContain("/org/asistente/whatsapp", (await scene.ChatTextsAsync(ana))[^1], StringComparison.Ordinal);
        Assert.NotNull((await scene.ChatAsync(ana)).WaitingSinceUtc);

        using (var allowed = await AllowAsync(ana)) Assert.Equal(HttpStatusCode.OK, allowed.StatusCode);
        await scene.Queue.DeliverAsync(scene.Host, Ct);
        await scene.BurstAsync(ana);
        Assert.Contains(Question, Assert.Single(scene.Intent.Seen), StringComparison.Ordinal);
        await scene.AnswerAsync();

        var answer = scene.Received(ana)[^1];
        Assert.Contains(Secret, answer, StringComparison.Ordinal);
        Assert.Contains("/org/asistente?tenant=" + scene.Journey.Tenant + "&conversation=", answer, StringComparison.Ordinal);
        Assert.Equal(Private, (await scene.ChatTextsAsync(ana))[^1]);
        Assert.Null((await scene.ChatAsync(ana)).WaitingSinceUtc);
        await AssertNobodyElseSeesAsync(scene, ana);

        // La cola repite: ni otro turno ni otro mensaje.
        var chat = await scene.ChatAsync(ana);
        var (calls, sent) = (scene.Model.Calls, scene.Received(ana).Count);
        await scene.Journey.InTenantAsync(async db =>
        {
            var question = await db.Set<WhatsAppAssistantAction>().AsNoTracking().SingleAsync(row => row.ChatId == chat.Id && row.Kind == WhatsAppPersonActionKind.Question, Ct);
            await SignalQueue.ConsumeAsync(scene.Host, new AskWhatsAppPersonQuestion(scene.Journey.Tenant, chat.Id, question.TurnId), Ct);
        });
        await SignalQueue.ConsumeAsync(scene.Host, await ReceiptAsync(scene, ana), Ct);
        await scene.AnswerAsync();
        Assert.Equal((calls, sent), (scene.Model.Calls, scene.Received(ana).Count));
    }

    [Theory]
    [InlineData("consent", false)]
    [InlineData("module", false)]
    [InlineData("member", false)]
    [InlineData("taken", false)]
    [InlineData("organization", false)]
    [InlineData("permission", true)]
    [InlineData("coexistence", true)]
    public async Task Whatever_is_taken_away_before_delivery_keeps_the_data_from_leaving(string change, bool notified)
    {
        foreach (var queued in new[] { false, true })
        {
            await using var scene = await Scene.StartAsync(factory);
            var ana = await scene.Journey.EmployeeAsync([Permissions.Assistant.Use]);
            var grant = await scene.Journey.GrantAsync(ana.MemberId, Permissions.Users.Read);
            Read(scene, "org_invitations", Secret, Invitations());
            await scene.AllowAsync(ana);
            await scene.WriteAsync(ana, Question);
            if (queued)
            {
                // La respuesta ya está en la cola de salida: lo que cambia se ve recién al mandarla.
                await scene.Queue.DeliverAsync(scene.Host, Ct);
                await ChangeAsync(scene, ana, grant, change);
            }
            else
            {
                // El turno corre y la entrega todavía no empezó.
                var ask = scene.Queue.Pending.Single(signal => signal.Message is AskWhatsAppPersonQuestion).Message;
                await SignalQueue.ConsumeAsync(scene.Host, ask, Ct);
                var turn = scene.Queue.Pending.First(signal => signal.Message is Application.Modules.Assistant.Models.ExecuteAssistantTurn).Message;
                await SignalQueue.ConsumeAsync(scene.Host, turn, Ct);
                Assert.Contains(scene.Queue.Pending, signal => signal.Message is DeliverWhatsAppPersonAnswer);
                await ChangeAsync(scene, ana, grant, change);
            }
            await scene.AnswerAsync();
            await scene.SendAsync();

            var received = scene.Received(ana);
            Assert.All(received, text => Assert.DoesNotContain("marta@", text, StringComparison.Ordinal));
            if (!notified) Assert.Empty(received);
            else Assert.Contains(change == "permission" ? "Ya no puedo mostrarte eso." : "Te contesté en la app:", Assert.Single(received), StringComparison.Ordinal);
            Assert.All(await scene.ChatTextsAsync(ana), text => Assert.DoesNotContain("marta@", text, StringComparison.Ordinal));
        }
    }

    [Fact]
    public async Task Cutting_the_permission_while_it_is_sent_never_lets_a_later_answer_out()
    {
        await using var scene = await Scene.StartAsync(factory);
        var ana = await scene.Journey.EmployeeAsync(Reader);
        Read(scene, "org_invitations", Secret, Invitations());
        await scene.AllowAsync(ana);
        await scene.WriteAsync(ana, Question);
        await scene.Queue.DeliverAsync(scene.Host, Ct);
        await Task.WhenAll(scene.SendAsync(), CutAsync(ana));
        // Cualquiera de los dos órdenes vale. Después del corte no sale nada más.
        Assert.InRange(scene.Received(ana).Count, 0, 1);
        var before = scene.Received(ana).Count;
        await scene.WriteAsync(ana, "¿Y las de esta semana?");
        await scene.AnswerAsync();
        Assert.DoesNotContain(scene.Received(ana).Skip(before), text => text.Contains("marta@", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Two_questions_share_the_day_and_the_second_waits_for_the_first()
    {
        await using var scene = await Scene.StartAsync(factory);
        var ana = await scene.Journey.EmployeeAsync(Reader);
        Read(scene, "org_invitations", Secret, Invitations());
        await scene.AllowAsync(ana);
        await scene.WriteAsync(ana, Question);
        await scene.WriteAsync(ana, "¿Cuántas invitaciones hay?");
        var asks = scene.Queue.Pending.Where(signal => signal.Message is AskWhatsAppPersonQuestion).Select(signal => signal.Message).ToArray();
        Assert.Equal(2, asks.Length);
        scene.Queue.Lose();
        // Dos copias toman las dos a la vez: una entra y la otra queda esperando su cierre.
        await Task.WhenAll(asks.Select(ask => SignalQueue.ConsumeAsync(scene.Host, ask, Ct)));
        await scene.AnswerAsync();

        var received = scene.Received(ana);
        Assert.True(received.Count(text => text.Contains(Secret, StringComparison.Ordinal)) == 2,
            string.Join(" | ", received) + " // " + string.Join(" | ", await scene.ActionsAsync(ana)));
        await scene.Journey.InTenantAsync(async db =>
        {
            var conversation = await db.Set<AssistantConversation>().AsNoTracking().SingleAsync(row => row.OwnerUserId == ana.UserId, Ct);
            Assert.StartsWith("Por WhatsApp · ", conversation.Title, StringComparison.Ordinal);
            Assert.Equal(2, await db.Set<AssistantTurn>().CountAsync(row => row.ConversationId == conversation.Id, Ct));
            Assert.Equal(AssistantTurnWork.PersonChannelEngineVersion, await db.Set<AssistantTurnWork>().Where(row => row.OwnerUserId == ana.UserId)
                .Select(row => row.EngineVersion).Distinct().SingleAsync(Ct));
        });

        // Si la sigue en la app, la próxima de WhatsApp empieza otra.
        using var mine = await ana.Client.GetAsync("/api/organization/assistant/conversations", Ct);
        Assert.Single((await WhatsAppAttentionJourney.JsonAsync(mine, Ct)).GetProperty("items").EnumerateArray());
    }

    [Theory]
    [InlineData("unclear", true)]
    [InlineData("other", false)]
    [InlineData("authoring", false)]
    public async Task What_is_not_clear_goes_to_the_assistant_only_after_one_of_its_answers(string intent, bool follows)
    {
        await using var scene = await Scene.StartAsync(factory);
        var ana = await scene.Journey.EmployeeAsync(Reader);
        Read(scene, "org_invitations", Secret, Invitations());
        await scene.AllowAsync(ana);
        scene.Intent.Answer = intent;
        await scene.WriteAsync(ana, "dale");
        await scene.AnswerAsync();
        Assert.Empty(scene.Received(ana));
        Assert.NotNull((await scene.ChatAsync(ana)).WaitingSinceUtc);

        scene.Intent.Answer = "question";
        await scene.WriteAsync(ana, Question);
        await scene.AnswerAsync();
        Assert.Single(scene.Received(ana));
        // Ya esperaba por lo anterior: contestar la consulta no lo da por atendido.
        Assert.NotNull((await scene.ChatAsync(ana)).WaitingSinceUtc);

        scene.Intent.Answer = intent;
        await scene.WriteAsync(ana, "Norte");
        await scene.AnswerAsync();
        Assert.Equal(follows ? 2 : 1, scene.Received(ana).Count);
    }

    [Fact]
    public async Task A_taken_chat_explains_it_once_and_an_attendant_or_a_customer_gets_what_they_get_today()
    {
        await using var scene = await Scene.StartAsync(factory);
        var ana = await scene.Journey.EmployeeAsync(Reader);
        Read(scene, "org_invitations", Secret, Invitations());
        await scene.AllowAsync(ana);
        await scene.Journey.ReceiveAsync(ana, "Hola, necesito ayuda con mi recibo");
        await TakeAsync(scene, ana);
        await scene.WriteAsync(ana, Question);
        await scene.WriteAsync(ana, "¿Y las de Sur?");
        await scene.AnswerAsync();
        Assert.Contains("lo está atendiendo una persona", Assert.Single(scene.Received(ana)), StringComparison.Ordinal);
        Assert.Equal(0, scene.Model.Calls);

        // Un empleado sin permiso del Asistente y un cliente no se clasifican ni reciben nada nuevo.
        var seen = scene.Intent.Seen.Count;
        var without = await scene.Journey.EmployeeAsync([Permissions.Users.Read]);
        await scene.WriteAsync(without, Question);
        var customer = without with { Phone = WhatsAppAttentionJourney.NewPhone() };
        await scene.Journey.ReceiveAsync(customer, Question);
        await scene.AnswerAsync();
        Assert.Empty(scene.Received(without));
        Assert.Equal(seen, scene.Intent.Seen.Count);
        Assert.Equal(0, scene.Model.Calls);
    }

    [Fact]
    public async Task When_the_assistant_attends_the_inbox_only_a_question_gets_the_link_and_the_answer_replaces_its_reply()
    {
        await using var scene = await Scene.StartAsync(factory);
        await scene.AttendWithAssistantAsync();
        var ana = await scene.Journey.EmployeeAsync(Reader);
        Read(scene, "org_invitations", Secret, Invitations());

        scene.Intent.Answer = "other";
        await scene.WriteAsync(ana, "Mañana llego tarde");
        await scene.SendAsync();
        Assert.DoesNotContain(scene.Received(ana), text => text.Contains("/org/asistente/whatsapp", StringComparison.Ordinal));

        // Era una consulta: recibe el enlace, una sola vez por día.
        scene.Intent.Answer = "question";
        await scene.WriteAsync(ana, Question);
        await scene.WriteAsync(ana, "¿Cuántas invitaciones hay?");
        await scene.SendAsync();
        Assert.Single(scene.Received(ana), text => text.Contains("/org/asistente/whatsapp", StringComparison.Ordinal));
        Assert.Equal(0, scene.Model.Calls);

        await scene.AllowAsync(ana);
        await scene.WriteAsync(ana, Question);
        await scene.AnswerAsync();
        Assert.Contains(Secret, scene.Received(ana)[^1], StringComparison.Ordinal);
        Assert.Equal(Private, (await scene.ChatTextsAsync(ana))[^1]);
        Assert.Equal(WhatsAppAttentionMode.Assistant, (await scene.ChatAsync(ana)).AttentionMode);
    }

    [Fact]
    public async Task New_terms_stop_the_answers_and_are_asked_once_even_if_the_permission_was_given()
    {
        await using var scene = await Scene.StartAsync(factory);
        var ana = await scene.Journey.EmployeeAsync(Reader);
        Read(scene, "org_invitations", Secret, Invitations());
        await scene.AllowAsync(ana);
        // La app no puede borrar una aceptación: se quita como dueño de la base para no publicarles términos nuevos a las demás pruebas.
        await using (var admin = Npgsql.NpgsqlDataSource.Create(factory.AdminConnectionString))
        await using (var remove = admin.CreateCommand("""DELETE FROM identity."LegalAcceptances" WHERE "UserId" = $1"""))
        {
            remove.Parameters.AddWithValue(ana.UserId);
            Assert.NotEqual(0, await remove.ExecuteNonQueryAsync(Ct));
        }
        await CacheGenerations.AdvanceAsync(scene.Host.Services, Ct, CacheTags.LegalAcceptances(ana.UserId));

        await scene.WriteAsync(ana, Question);
        await scene.WriteAsync(ana, Question);
        await scene.AnswerAsync();
        Assert.Contains("aceptar los términos nuevos", Assert.Single(scene.Received(ana)), StringComparison.Ordinal);
        Assert.Equal(0, scene.Model.Calls);
    }

    private static void Read(Scene scene, string tool, string reply, Dictionary<string, object?>? arguments = null)
    {
        scene.Model.ToolKey = tool;
        scene.Model.ToolArguments = arguments ?? [];
        scene.Model.ReplyText = reply;
    }

    private static async Task CutAsync(Employee employee)
    {
        using var cut = await AllowAsync(employee, allowed: false);
        Assert.Equal(HttpStatusCode.OK, cut.StatusCode);
    }

    private static Task TakeAsync(Scene scene, Employee employee) => scene.Journey.InTenantAsync(async db =>
    {
        var chat = await db.Set<WhatsAppChat>().SingleAsync(row => row.WaId == employee.Phone, Ct);
        var nowUtc = TimeProvider.System.GetUtcNow().UtcDateTime;
        Assert.True(chat.Take(Guid.NewGuid(), nowUtc).IsSuccess);
    });

    internal static async Task ChangeAsync(Scene scene, Employee ana, Guid grant, string change)
    {
        switch (change)
        {
            case "consent": await CutAsync(ana); break;
            case "module": await WhatsAppAttentionJourney.DisableAsync(scene.Host, scene.Journey.Tenant, AssistantFeature.Key, Ct); break;
            case "organization": await scene.Journey.EnableEmployeesAsync(false); break;
            case "taken": await TakeAsync(scene, ana); break;
            case "member":
                var detail = await StateAsync(scene.Journey.Owner, $"/api/users/{ana.MemberId}");
                using (var removed = await scene.Journey.Owner.DeleteAsync($"/api/users/{ana.MemberId}?version={detail.GetProperty("version").GetUInt32()}", Ct))
                    Assert.True(removed.IsSuccessStatusCode);
                break;
            case "permission":
                await scene.Journey.InTenantAsync(async db => db.Remove(await db.Set<RoleAssignment>().SingleAsync(row => row.Id == grant, Ct)));
                break;
            default:
                await scene.Journey.InTenantAsync(async db => Assert.Equal(1, await db.Set<WhatsAppChannel>()
                    .Where(row => row.OrganizationId == scene.Journey.Tenant).ExecuteUpdateAsync(set => set.SetProperty(row => row.Coexistence, true), Ct)));
                break;
        }
    }

    private static async Task<DeliverWhatsAppPersonAnswer> ReceiptAsync(Scene scene, Employee employee)
    {
        var chat = await scene.ChatAsync(employee);
        WhatsAppPersonDetails? details = null;
        await scene.Journey.InTenantAsync(async db => details = WhatsAppAssistantActionDetails.Read((await db.Set<WhatsAppAssistantAction>().AsNoTracking()
            .SingleAsync(row => row.ChatId == chat.Id && row.Kind == WhatsAppPersonActionKind.Answer, Ct)).Details)!.Person);
        var grant = details!.Grant;
        return new(grant.TenantId, grant.UserId, chat.Id, details.MessageId, grant.PeriodId, grant.PhoneId, grant.AllowedAtUtc, details.ConversationId!.Value, details.TurnId!.Value);
    }

    /// <summary>Ni la bandeja, ni la búsqueda, ni lo que se guarda del chat, ni la app de otro empleado tienen la respuesta.</summary>
    private static async Task AssertNobodyElseSeesAsync(Scene scene, Employee ana)
    {
        var chat = await scene.ChatAsync(ana);
        foreach (var path in new[] { $"/api/organization/whatsapp/internal/conversations/{chat.Id}", "/api/organization/whatsapp/internal/conversations",
            "/api/organization/whatsapp/internal/conversations?search=marta" })
        {
            using var page = await scene.Journey.Owner.GetAsync(path, Ct);
            Assert.Equal(HttpStatusCode.OK, page.StatusCode);
            Assert.DoesNotContain("marta@", await page.Content.ReadAsStringAsync(Ct), StringComparison.Ordinal);
        }
        await scene.Journey.InTenantAsync(async db =>
        {
            Assert.All(await db.Set<WhatsAppAssistantAction>().AsNoTracking().Where(row => row.ChatId == chat.Id).ToListAsync(Ct),
                row => Assert.DoesNotContain("marta@", row.Details, StringComparison.Ordinal));
            Assert.DoesNotContain("marta@", chat.LastMessagePreview, StringComparison.Ordinal);
        });
        var other = await scene.Journey.EmployeeAsync(Reader);
        await scene.AllowAsync(other);
        using var conversations = await other.Client.GetAsync("/api/organization/assistant/conversations", Ct);
        Assert.Empty((await WhatsAppAttentionJourney.JsonAsync(conversations, Ct)).GetProperty("items").EnumerateArray());
    }
}
