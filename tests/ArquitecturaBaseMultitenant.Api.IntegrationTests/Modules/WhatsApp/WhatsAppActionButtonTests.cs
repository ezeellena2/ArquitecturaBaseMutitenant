using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Assistant;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Helpdesk;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.AssistantActions;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Actions;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Domain.Auditing;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Features;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Domain.Idempotency;
using ArquitecturaBaseMultitenant.Domain.Invitations;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using static ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.WhatsApp.WhatsAppEmployeeJourney;
using static ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.WhatsApp.WhatsAppPersonQuestionTests;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.WhatsApp;

/// <summary>
/// H4: un empleado confirma con un botón de WhatsApp lo que le preparó su Asistente. Las acciones están calificadas por un doble y el modelo
/// y Meta son simulados. Todo lo demás es la app instalada: la entrada, la cola, los permisos, el guardado y el envío.
/// </summary>
[Collection(ApiTestGroup.Name)]
public sealed partial class WhatsAppActionButtonTests(ApiFactory factory)
{
    private const string Ask = "Avisale a soporte que la planilla sale en blanco";
    private const string Problem = "La planilla sale en blanco";
    private const string Detail = "Exporto desde Reportes y el archivo no trae los importes.";
    private const string Email = "marta.nueva@ejemplo.com";
    private const string Private = "El Asistente le respondió en privado";
    private static readonly string[] Inviter = [Permissions.Assistant.Use, Permissions.Users.Read, Permissions.Roles.Read];
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_support_request_is_sent_only_with_the_button_once_and_only_its_author_reads_it()
    {
        await using var scene = await StartAsync();
        var ana = await scene.Journey.EmployeeAsync([Permissions.Assistant.Use]);
        await scene.AllowAsync(ana);
        await AskAsync(scene, ana, Ask, "helpdesk.create@2", Request());

        var card = Assert.Single(scene.Received(ana));
        foreach (var shown in new[] { "*Enviar a soporte*", "Tipo: Un problema", "Título: " + Problem, "Detalle: " + Detail, "Visibilidad: Compartido", "Con adjuntos: No", "tu nombre y tu correo" })
            Assert.Contains(shown, card, StringComparison.Ordinal);
        Assert.Equal(["Enviar a soporte", "Cambiar algo"], scene.Meta.Buttons(ana.Phone).Select(button => button.Title));
        Assert.Empty(await RequestsAsync(scene));

        // Un «sí» escrito no guarda, no consulta al modelo y no cambia el botón.
        var (calls, seen) = (scene.Model.Calls, scene.Intent.Seen.Count);
        foreach (var yes in new[] { "sí", "Dale!" })
        {
            await scene.WriteAsync(ana, yes);
            await scene.AnswerAsync();
            Assert.Contains("Tocá «Enviar a soporte» para confirmarlo.", scene.Received(ana)[^1], StringComparison.Ordinal);
        }
        Assert.Equal((calls, seen), (scene.Model.Calls, scene.Intent.Seen.Count));
        Assert.Empty(await RequestsAsync(scene));

        await TapAsync(scene, ana);
        var save = Assert.Single(scene.Queue.Pending, signal => signal.Message is SaveWhatsAppAssistantAction).Message;
        Assert.Empty(await RequestsAsync(scene));
        // Dos copias lo atienden a la vez.
        scene.Queue.Copies = 2;
        await scene.Queue.DeliverAsync(scene.Host, Ct, within: TimeSpan.FromMinutes(1));
        scene.Queue.Copies = 1;
        await scene.Queue.DeliverAsync(scene.Host, Ct, within: TimeSpan.FromMinutes(1));
        await scene.SendAsync();
        var request = Assert.Single(await RequestsAsync(scene));
        Assert.Equal((ana.UserId, HelpdeskRequestOrigin.WhatsApp, HelpdeskVisibility.Shared, Problem), (request.AuthorId!.Value, request.Origin, request.Visibility, request.Title));
        Assert.Equal(4, scene.Received(ana).Count);
        Assert.Matches("(Soporte ya tiene tu pedido|ya está hecho)", scene.Received(ana)[^1]);
        Assert.Null((await scene.ChatAsync(ana)).WaitingSinceUtc);

        // Otro toque y el mismo mensaje repetido por la cola: ni otro pedido ni otra respuesta que lo sugiera.
        await TapAsync(scene, ana);
        await scene.AnswerAsync();
        Assert.Contains("Eso ya está hecho.", scene.Received(ana)[^1], StringComparison.Ordinal);
        await SignalQueue.ConsumeAsync(scene.Host, save, Ct);
        await scene.AnswerAsync();
        Assert.Equal(5, scene.Received(ana).Count);
        Assert.Single(await RequestsAsync(scene));
        await scene.Journey.InTenantAsync(async db =>
        {
            var audit = Assert.Single(await db.Set<AuditEntry>().AsNoTracking().Where(row => row.EntityType == nameof(HelpdeskRequest)).ToListAsync(Ct));
            Assert.Equal((AuditChannel.WhatsApp, ana.UserId), (audit.Channel, audit.ActorId!.Value));
            Assert.Equal(1, await db.Set<DurableIdempotencyBinding>().CountAsync(row => row.OwnerUserId == ana.UserId && row.Kind == "helpdesk:request", Ct));
        });
        await AssertHiddenAsync(scene, ana, Detail);
    }

    [Fact]
    public async Task The_first_answer_after_the_button_says_it_was_sent_and_links_to_the_request()
    {
        await using var scene = await StartAsync();
        var ana = await PreparedAsync(scene, [Permissions.Assistant.Use], "helpdesk.create@2", Request());
        await TapAsync(scene, ana);
        await scene.AnswerAsync();
        var request = Assert.Single(await RequestsAsync(scene));
        Assert.Contains("Listo. Soporte ya tiene tu pedido.", scene.Received(ana)[^1], StringComparison.Ordinal);
        Assert.Contains($"/org/soporte/{request.Id:D}?tenant={scene.Journey.Tenant:D}", scene.Received(ana)[^1], StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("private", "lo puede leer quien atiende el número")]
    [InlineData("attachments", "no van en el pedido")]
    [InlineData("long", "Revisalo y confirmalo en la app")]
    public async Task What_needs_the_screen_goes_with_its_link_and_without_a_button(string reason, string expected)
    {
        await using var scene = await StartAsync();
        var ana = await PreparedAsync(scene, [Permissions.Assistant.Use], "helpdesk.create@2", Request(reason == "private" ? "Private" : "Shared",
            reason == "attachments", reason == "long" ? new string('x', AssistantActionLimits.TextLength + 1) : Detail));
        var summary = Assert.Single(scene.Received(ana));
        Assert.Contains(expected, summary, StringComparison.Ordinal);
        Assert.Contains("Todavía no guardé nada", summary, StringComparison.Ordinal);
        Assert.Contains("/org/asistente?tenant=" + scene.Journey.Tenant + "&conversation=", summary, StringComparison.Ordinal);
        Assert.Empty(scene.Meta.Buttons(ana.Phone));
        // De un pedido privado no sale nada de lo que se contó, ni lo que escribió el modelo. Los otros van resumidos.
        foreach (var value in new[] { Problem, Detail[..20], "Te lo preparé." })
            Assert.Equal(reason != "private" && (reason != "long" || value != Detail[..20]), summary.Contains(value, StringComparison.Ordinal));
        // Sin botón no hay nada que recordarle: «sí» sigue como cualquier respuesta.
        await scene.WriteAsync(ana, "sí");
        Assert.DoesNotContain(scene.Received(ana), text => text.Contains("Tocá «", StringComparison.Ordinal));
        Assert.Empty(await RequestsAsync(scene));
    }

    [Theory]
    [InlineData("replaced", "Esa propuesta ya cambió. Usá la última.")]
    [InlineData("expired", "Esta propuesta venció.")]
    [InlineData("deleted", "Esta propuesta venció.")]
    [InlineData("role", "Cambió desde que te lo mostré. No guardé nada.")]
    [InlineData("permission", "Ya no tenés permiso para «Invitar usuario». No guardé nada.")]
    [InlineData("consent", "Desde este chat ya no puedo hacer cambios: no está permitido en tu cuenta.")]
    [InlineData("member", "Desde este chat ya no puedo hacer cambios: no está permitido en tu cuenta.")]
    [InlineData("taken", "Ahora no puedo hacer cambios desde este chat: lo está atendiendo una persona.")]
    [InlineData("module", "Esa función ya no está prendida. Fijate en la app si ya había quedado.")]
    [InlineData("organization", "Esa función ya no está prendida. Fijate en la app si ya había quedado.")]
    [InlineData("coexistence", "Te contesté en la app")]
    [InlineData("application", "Eso ya está hecho.")]
    public async Task Whatever_changed_between_the_card_and_the_button_is_explained_and_nothing_is_saved(string change, string expected)
    {
        await using var scene = await StartAsync();
        var role = await RoleAsync(scene, "Consultas", Permissions.Companies.Read);
        var ana = await scene.Journey.EmployeeAsync(Inviter);
        var grant = await scene.Journey.GrantAsync(ana.MemberId, Permissions.Users.Invite, Permissions.Companies.Read);
        await scene.AllowAsync(ana);
        await AskAsync(scene, ana, "Invitá a Marta", "users.invite@1", new() { ["email"] = Email, ["roles"] = new[] { "Consultas" } });
        var button = ConfirmButton(scene, ana);
        // El toque ya entró: lo que cambia se ve recién al guardar.
        var before = change is not ("replaced" or "expired");
        if (before) await TapAsync(scene, ana, button);
        await ChangeAsync(scene, ana, grant, role, change);
        if (!before) await TapAsync(scene, ana, button);
        await scene.AnswerAsync();
        await scene.SendAsync();

        var answer = Assert.Single(scene.Received(ana), text => text.Contains(expected, StringComparison.Ordinal));
        // Al dejar la organización le llega además el aviso de revisar sus métodos de ingreso, antes o después de esta respuesta.
        if (change != "member") Assert.Equal(answer, scene.Received(ana)[^1]);
        Assert.Equal(change == "application" ? 1 : 0, await InvitationsAsync(scene));
        Assert.All(await scene.ChatTextsAsync(ana), text => Assert.DoesNotContain(Email, text, StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task Cutting_it_while_it_is_being_saved_stops_the_save()
    {
        var gate = new Gate();
        await using var scene = await StartAsync(gate);
        var ana = await PreparedAsync(scene, [Permissions.Assistant.Use], "helpdesk.create@2", Request());
        // Lo corta justo cuando ya pidió la clave del intento.
        gate.AfterAttempt = async () => { using var cut = await AllowAsync(ana, allowed: false); Assert.Equal(HttpStatusCode.OK, cut.StatusCode); };
        await TapAsync(scene, ana);
        await scene.AnswerAsync();
        Assert.Contains("Desde este chat ya no puedo hacer cambios", scene.Received(ana)[^1], StringComparison.Ordinal);
        Assert.Empty(await RequestsAsync(scene));
    }

    [Fact]
    public async Task A_late_queue_does_not_save_and_offers_the_button_again()
    {
        await using var scene = await StartAsync();
        var ana = await PreparedAsync(scene, [Permissions.Assistant.Use], "helpdesk.create@2", Request());
        await TapAsync(scene, ana);
        await DelayAsync(scene, ana);
        await scene.AnswerAsync();
        Assert.Contains("Tardé más de lo normal y no guardé nada. ¿Lo hago ahora?", scene.Received(ana)[^1], StringComparison.Ordinal);
        Assert.Empty(await RequestsAsync(scene));
        Assert.Equal(3, scene.Meta.Buttons(ana.Phone).Count);

        await TapAsync(scene, ana, scene.Meta.Buttons(ana.Phone)[^1]);
        await scene.AnswerAsync();
        Assert.Contains("Soporte ya tiene tu pedido", scene.Received(ana)[^1], StringComparison.Ordinal);
        Assert.Single(await RequestsAsync(scene));
        // Tarde también se entera de que ya estaba hecho, en lugar de que no se guardó.
        await TapAsync(scene, ana);
        await DelayAsync(scene, ana);
        await scene.AnswerAsync();
        Assert.Contains("Eso ya está hecho.", scene.Received(ana)[^1], StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_application_and_the_phone_at_once_save_one_and_the_second_learns_it_is_done()
    {
        var (gate, reached, resume) = (new Gate(), new TaskCompletionSource(), new TaskCompletionSource());
        await using var scene = await StartAsync(gate);
        var ana = await PreparedAsync(scene, [Permissions.Assistant.Use], "helpdesk.create@2", Request());
        gate.BeforeWrite = () => { reached.TrySetResult(); return resume.Task; };
        await TapAsync(scene, ana);
        await TapAsync(scene, ana);
        var saves = scene.Queue.Pending.Where(signal => signal.Message is SaveWhatsAppAssistantAction).Select(signal => signal.Message).ToArray();
        Assert.Equal(2, saves.Length);
        scene.Queue.Lose();
        var first = SignalQueue.ConsumeAsync(scene.Host, saves[0], Ct);
        await reached.Task.WaitAsync(TimeSpan.FromMinutes(1), Ct);

        // El segundo toque y la app llegan mientras el primero guarda: ninguno muestra un error de clave.
        await SignalQueue.ConsumeAsync(scene.Host, saves[1], Ct);
        Assert.Single(scene.Queue.Pending, signal => signal.Message is SaveWhatsAppAssistantAction);
        var proposal = await ProposalIdAsync(scene, ana);
        using (var attempt = await ana.Client.PostAsJsonAsync($"/api/organization/assistant/proposals/{proposal}/attempts", new { }, Ct))
        {
            Assert.Equal(HttpStatusCode.OK, attempt.StatusCode);
            var key = (await WhatsAppAttentionJourney.JsonAsync(attempt, Ct)).GetProperty("idempotencyKey").GetString();
            using var application = await SendFromApplicationAsync(ana, key!);
            Assert.Equal(RequestErrors.IdempotencyKeyReusedCode, (await WhatsAppAttentionJourney.JsonAsync(application, Ct)).GetProperty("code").GetString());
        }
        resume.SetResult();
        await first;
        await scene.Queue.DeliverAsync(scene.Host, Ct, within: TimeSpan.FromMinutes(1));
        await scene.SendAsync();

        Assert.Single(await RequestsAsync(scene));
        Assert.Contains("Soporte ya tiene tu pedido", scene.Received(ana)[^2], StringComparison.Ordinal);
        Assert.Contains("Eso ya está hecho.", scene.Received(ana)[^1], StringComparison.Ordinal);
        using var state = await ana.Client.GetAsync($"/api/organization/assistant/proposals/{proposal}", Ct);
        Assert.Equal("applied", (await WhatsAppAttentionJourney.JsonAsync(state, Ct)).GetProperty("state").GetString());
    }

    [Fact]
    public async Task What_the_application_already_sent_is_already_done_on_the_phone()
    {
        await using var scene = await StartAsync();
        var ana = await PreparedAsync(scene, [Permissions.Assistant.Use], "helpdesk.create@2", Request());
        await TapAsync(scene, ana);
        using (var attempt = await ana.Client.PostAsJsonAsync($"/api/organization/assistant/proposals/{await ProposalIdAsync(scene, ana)}/attempts", new { }, Ct))
        using (var sent = await SendFromApplicationAsync(ana, (await WhatsAppAttentionJourney.JsonAsync(attempt, Ct)).GetProperty("idempotencyKey").GetString()!))
            Assert.Equal(HttpStatusCode.Accepted, sent.StatusCode);
        await scene.AnswerAsync();
        Assert.Contains("Eso ya está hecho.", scene.Received(ana)[^1], StringComparison.Ordinal);
        Assert.Single(await RequestsAsync(scene));
    }

    [Fact]
    public async Task Deleting_the_conversation_between_the_save_and_its_mark_still_says_it_was_sent()
    {
        var gate = new Gate();
        await using var scene = await StartAsync(gate);
        var ana = await PreparedAsync(scene, [Permissions.Assistant.Use], "helpdesk.create@2", Request());
        gate.BeforeMark = () => DeleteConversationAsync(ana);
        await TapAsync(scene, ana);
        await scene.AnswerAsync();
        Assert.Contains("Soporte ya tiene tu pedido", scene.Received(ana)[^1], StringComparison.Ordinal);
        Assert.Single(await RequestsAsync(scene));
    }

    [Fact]
    public async Task Another_copy_that_marks_it_first_does_not_break_the_one_that_saved()
    {
        var (gate, reached, resume) = (new Gate(), new TaskCompletionSource(), new TaskCompletionSource());
        await using var scene = await StartAsync(gate);
        var ana = await PreparedAsync(scene, [Permissions.Assistant.Use], "helpdesk.create@2", Request());
        // La que guardó se queda justo antes de marcar, con la propuesta que leyó. La otra encuentra el comprobante y la marca.
        gate.BeforeMark = () => { gate.BeforeMark = null; reached.SetResult(); return resume.Task; };
        await TapAsync(scene, ana);
        var save = Assert.Single(scene.Queue.Pending, signal => signal.Message is SaveWhatsAppAssistantAction).Message;
        scene.Queue.Lose();
        var first = SignalQueue.ConsumeAsync(scene.Host, save, Ct);
        await reached.Task.WaitAsync(TimeSpan.FromMinutes(1), Ct);
        await SignalQueue.ConsumeAsync(scene.Host, save, Ct);
        resume.SetResult();
        await first;
        await scene.AnswerAsync();
        Assert.Contains("Eso ya está hecho.", scene.Received(ana)[^1], StringComparison.Ordinal);
        Assert.Equal(2, scene.Received(ana).Count);
        Assert.Single(await RequestsAsync(scene));
    }

    [Theory]
    [InlineData("taken", false)]
    [InlineData("consent", false)]
    [InlineData("organization", false)]
    [InlineData("taken", true)]
    public async Task What_was_already_saved_is_never_denied_when_the_chat_can_no_longer_be_used(string change, bool stopped)
    {
        var gate = new Gate();
        await using var scene = await StartAsync(gate);
        var ana = await PreparedAsync(scene, [Permissions.Assistant.Use], "helpdesk.create@2", Request());
        await TapAsync(scene, ana);
        if (stopped)
        {
            // La copia se cae con el pedido guardado y la cola repite el mismo toque.
            var save = Assert.Single(scene.Queue.Pending, signal => signal.Message is SaveWhatsAppAssistantAction).Message;
            gate.BeforeMark = () => throw new InvalidOperationException("The copy stopped after saving.");
            await Assert.ThrowsAsync<InvalidOperationException>(() => SignalQueue.ConsumeAsync(scene.Host, save, Ct));
            gate.BeforeMark = null;
        }
        else
        {
            await scene.AnswerAsync();
            await TapAsync(scene, ana);
        }
        await WhatsAppPersonQuestionTests.ChangeAsync(scene, ana, default, change);
        await scene.AnswerAsync();

        var answer = scene.Received(ana)[^1];
        Assert.Contains("si ya había quedado", answer, StringComparison.Ordinal);
        foreach (var hidden in new[] { "guardé", "no hice", Problem, Detail }) Assert.DoesNotContain(hidden, answer, StringComparison.OrdinalIgnoreCase);
        Assert.Single(await RequestsAsync(scene));
    }

    [Fact]
    public async Task A_save_that_cannot_be_checked_never_says_that_nothing_was_saved()
    {
        var gate = new Gate { BeforeWrite = () => throw new InvalidOperationException("The copy stopped while it was saving.") };
        await using var scene = await StartAsync(gate);
        var ana = await PreparedAsync(scene, [Permissions.Assistant.Use], "helpdesk.create@2", Request());
        await TapAsync(scene, ana);
        var save = Assert.Single(scene.Queue.Pending, signal => signal.Message is SaveWhatsAppAssistantAction).Message;
        await Assert.ThrowsAsync<InvalidOperationException>(() => SignalQueue.ConsumeAsync(scene.Host, save, Ct));
        await DelayAsync(scene, ana);
        await scene.AnswerAsync();
        Assert.Contains("No pude confirmar si quedó.", scene.Received(ana)[^1], StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_rule_of_the_area_is_explained_with_its_own_words()
    {
        await using var scene = await StartAsync();
        var ana = await PreparedAsync(scene, [Permissions.Assistant.Use], "helpdesk.create@2", Request());
        var period = await PeriodAsync(scene, ana);
        await scene.Journey.InTenantAsync(db =>
        {
            for (var sent = 0; sent < HelpdeskSettingsLimits.DefaultRequestsPerHour; sent++)
                db.Add(HelpdeskRequest.Create(ana.UserId, period, HelpdeskRequestOrigin.Web, HelpdeskRequestType.Problem, $"Otro pedido número {sent}", "Detalle",
                    HelpdeskVisibility.Private, TimeProvider.System.GetUtcNow().UtcDateTime).Value);
            return Task.CompletedTask;
        });
        await TapAsync(scene, ana);
        await scene.AnswerAsync();
        Assert.Contains("No guardé nada.", scene.Received(ana)[^1], StringComparison.Ordinal);
        Assert.DoesNotContain("Helpdesk.", scene.Received(ana)[^1], StringComparison.Ordinal);
        Assert.Equal(HelpdeskSettingsLimits.DefaultRequestsPerHour, (await RequestsAsync(scene)).Count);
    }

    [Fact]
    public async Task Change_something_sends_what_is_written_next_to_the_assistant()
    {
        await using var scene = await StartAsync();
        var ana = await PreparedAsync(scene, [Permissions.Assistant.Use], "helpdesk.create@2", Request());
        await TapAsync(scene, ana, scene.Meta.Buttons(ana.Phone)[1]);
        await scene.AnswerAsync();
        Assert.Contains("Decime qué querés cambiar.", scene.Received(ana)[^1], StringComparison.Ordinal);
        Assert.Empty(await RequestsAsync(scene));

        var calls = scene.Model.Calls;
        scene.Intent.Answer = "other";
        await AskAsync(scene, ana, "es la de clientes", "helpdesk.create@2", Request(title: "La planilla de clientes sale en blanco"));
        Assert.True(scene.Model.Calls > calls);
        Assert.Contains("La planilla de clientes sale en blanco", scene.Received(ana)[^1], StringComparison.Ordinal);
    }

    [Fact]
    public async Task Somebody_else_cannot_use_the_button_and_a_customer_never_gets_one()
    {
        await using var scene = await StartAsync();
        var ana = await PreparedAsync(scene, [Permissions.Assistant.Use], "helpdesk.create@2", Request());
        var button = ConfirmButton(scene, ana);
        var bruno = await scene.Journey.EmployeeAsync([Permissions.Assistant.Use]);
        await scene.AllowAsync(bruno);
        await TapAsync(scene, bruno, button);
        var customer = bruno with { Phone = WhatsAppAttentionJourney.NewPhone() };
        await TapAsync(scene, customer, button);
        Assert.DoesNotContain(scene.Queue.Pending, signal => signal.Message is SaveWhatsAppAssistantAction);
        await scene.WriteAsync(customer, Ask);
        await scene.AnswerAsync();
        Assert.Empty(scene.Received(bruno));
        Assert.Empty(scene.Meta.Buttons(customer.Phone));
        Assert.Empty(await RequestsAsync(scene));
    }

    [Theory]
    [InlineData("off")]
    [InlineData("unqualified")]
    [InlineData("older")]
    public async Task Without_its_switch_or_its_exam_no_change_is_offered(string missing)
    {
        await using var scene = await StartAsync(enabled: missing != "off", qualified: missing != "unqualified",
            allowedSince: missing == "older" ? TimeProvider.System.GetUtcNow().AddHours(1) : default);
        var ana = await scene.Journey.EmployeeAsync([Permissions.Assistant.Use]);
        await scene.AllowAsync(ana);
        scene.Model.ReplyText = "Se hace en Soporte.";
        await scene.WriteAsync(ana, Ask);
        await scene.AnswerAsync();
        Assert.NotEmpty(scene.Model.OfferedTools);
        Assert.All(scene.Model.OfferedTools, tools => Assert.DoesNotContain(AssistantActionTools.ProposeKey, tools));
        Assert.Empty(scene.Meta.Buttons(ana.Phone));
    }

    private Task<Scene> StartAsync(Gate? gate = null, bool enabled = true, bool qualified = true, DateTimeOffset allowedSince = default) =>
        StartedAsync(factory, gate, enabled, qualified, allowedSince);

    private static async Task<Scene> StartedAsync(ApiFactory factory, Gate? gate, bool enabled, bool qualified, DateTimeOffset allowedSince)
    {
        var scene = await Scene.StartAsync(factory, builder =>
        {
            HelpdeskTestHost.Configure(builder, syncWorker: false);
            builder.UseSetting("Helpdesk:JoinWritesEnabled", "true");
            builder.UseSetting("Assistant:Channel:PersonActionsEnabled", enabled ? "true" : "false");
            builder.UseSetting("Assistant:Channel:PersonActionsAllowedSinceUtc", allowedSince.ToString("O", CultureInfo.InvariantCulture));
            builder.ConfigureTestServices(services =>
            {
                if (qualified) services.Replace(ServiceDescriptor.Singleton(provider => AssistantTurnRoomTests.Stage.QualifyEveryAction(provider)));
                if (gate is null) return;
                services.AddSingleton(gate);
                foreach (var registration in services.Where(row => row.ServiceType == typeof(IAssistantActionWriter)).ToArray())
                {
                    services.Remove(registration);
                    services.AddScoped<IAssistantActionWriter>(provider => new GatedWriter(
                        (IAssistantActionWriter)ActivatorUtilities.CreateInstance(provider, registration.ImplementationType!), gate));
                }
                var proposals = services.Single(row => row.ServiceType == typeof(IAssistantProposalService));
                services.Remove(proposals);
                services.AddScoped<IAssistantProposalService>(provider => new GatedProposals(
                    (IAssistantProposalService)ActivatorUtilities.CreateInstance(provider, proposals.ImplementationType!), gate));
            });
        });
        await scene.Journey.InTenantAsync(db =>
        {
            db.Add(TenantFeature.Create(scene.Journey.Tenant, HelpdeskFeature.Key, true, TenantFeatureSource.Manual, null).Value);
            db.Add(SecurityEvent.ForTenantFeatures(AuditActorKind.System, Guid.Empty, scene.Journey.Tenant, "Habilitar soporte de prueba",
                TimeProvider.System.GetUtcNow().UtcDateTime));
            return Task.CompletedTask;
        });
        return scene;
    }

    private static async Task<Employee> PreparedAsync(Scene scene, string[] permissions, string action, Dictionary<string, object> values)
    {
        var employee = await scene.Journey.EmployeeAsync(permissions);
        await scene.AllowAsync(employee);
        await AskAsync(scene, employee, Ask, action, values);
        return employee;
    }

    /// <summary>La persona pide y el modelo, que es un doble, prepara esa propuesta con las herramientas reales.</summary>
    private static async Task AskAsync(Scene scene, Employee employee, string text, string action, Dictionary<string, object> values,
        string? target = null)
    {
        scene.Model.ToolKey = AssistantActionTools.ProposeKey;
        scene.Model.ToolArguments = new()
        {
            ["action"] = action,
            ["values"] = values.Select(value => new { field = value.Key, value = value.Value }).ToArray(),
        };
        if (target is not null) scene.Model.ToolArguments["target"] = target;
        scene.Model.ReplyText = "Te lo preparé.";
        scene.Model.ToolResults.Clear();
        await scene.WriteAsync(employee, text);
        await scene.AnswerAsync();
        Assert.Contains("\"accepted\"", Assert.Single(scene.Model.ToolResults), StringComparison.Ordinal);
    }

    private static Dictionary<string, object> Request(string visibility = "Shared", bool attachments = false, string detail = Detail, string title = Problem) => new()
    {
        ["type"] = "Problem",
        ["title"] = title,
        ["description"] = detail,
        ["visibility"] = visibility,
        ["attachments"] = attachments,
    };

    private static (string Id, string Title) ConfirmButton(Scene scene, Employee employee) => scene.Meta.Buttons(employee.Phone)[0];

    private static async Task TapAsync(Scene scene, Employee employee, (string Id, string Title)? button = null)
    {
        var (id, title) = button ?? ConfirmButton(scene, employee);
        using var anonymous = WhatsAppAttentionJourney.Client(scene.Host);
        await WhatsAppAttentionJourney.ReceiveAsync(scene.Host, anonymous, scene.Journey.Number, employee.Phone, title, Ct, replyId: id);
    }

    /// <summary>La cola se demoró: el último toque quedó hace más de diez minutos.</summary>
    private static async Task DelayAsync(Scene scene, Employee employee)
    {
        var chat = await scene.ChatAsync(employee);
        await scene.Journey.InTenantAsync(async db =>
        {
            var tap = await db.Set<WhatsAppAssistantAction>().Where(row => row.ChatId == chat.Id && row.Kind == WhatsAppPersonActionKind.Confirm)
                .OrderByDescending(row => row.DecidedAtUtc).FirstAsync(Ct);
            var details = WhatsAppAssistantActionDetails.Read(tap.Details)!;
            db.Entry(tap).Property(row => row.Details).CurrentValue = JsonSerializer.Serialize(details with
            {
                Person = details.Person! with { TappedAtUtc = details.Person.TappedAtUtc!.Value.AddMinutes(-11) },
            });
        });
    }

    private static async Task ChangeAsync(Scene scene, Employee ana, Guid grant, Role role, string change)
    {
        switch (change)
        {
            case "replaced":
                await AskAsync(scene, ana, "Invitá a Marta pero sin roles", "users.invite@1", new() { ["email"] = Email });
                break;
            case "expired":
                var proposal = await ProposalIdAsync(scene, ana);
                await scene.Journey.InTenantAsync(async db => Assert.Equal(1, await db.Set<AssistantProposal>().Where(row => row.Id == proposal)
                    .ExecuteUpdateAsync(set => set.SetProperty(row => row.CreatedAtUtc, row => row.CreatedAtUtc.AddHours(-30)), Ct)));
                break;
            case "deleted":
                await DeleteConversationAsync(ana);
                break;
            case "role":
                await scene.Journey.InTenantAsync(async db =>
                    Assert.True((await db.Set<Role>().SingleAsync(row => row.Id == role.Id, Ct)).Update("Consultas", "Ahora también ve usuarios",
                        RoleScope.Organization, null, [Permissions.Companies.Read, Permissions.Users.Read]).IsSuccess));
                break;
            case "application":
                using (var invited = await InviteFromApplicationAsync(scene, ana, role.Id)) Assert.True(invited.IsSuccessStatusCode, await invited.Content.ReadAsStringAsync(Ct));
                break;
            default:
                await WhatsAppPersonQuestionTests.ChangeAsync(scene, ana, grant, change);
                break;
        }
    }

    private static async Task<HttpResponseMessage> InviteFromApplicationAsync(Scene scene, Employee ana, Guid roleId)
    {
        var proposal = await ProposalIdAsync(scene, ana);
        using var attempt = await ana.Client.PostAsJsonAsync($"/api/organization/assistant/proposals/{proposal}/attempts", new { }, Ct);
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/users/invitations");
        request.Headers.Add("Idempotency-Key", (await WhatsAppAttentionJourney.JsonAsync(attempt, Ct)).GetProperty("idempotencyKey").GetString());
        request.Content = JsonContent.Create(new { email = Email, roleIds = new[] { roleId }, companies = Array.Empty<object>() });
        return await ana.Client.SendAsync(request, Ct);
    }

    private static async Task<HttpResponseMessage> SendFromApplicationAsync(Employee ana, string key)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/organization/helpdesk/requests");
        request.Headers.Add("Idempotency-Key", key);
        request.Content = new MultipartFormDataContent
        {
            { new StringContent("Problem"), "type" }, { new StringContent("Shared"), "visibility" },
            { new StringContent(Problem), "title" }, { new StringContent(Detail), "description" },
        };
        return await ana.Client.SendAsync(request, Ct);
    }

    private static async Task<Role> RoleAsync(Scene scene, string name, params string[] permissions)
    {
        var role = Role.Create(name, null, RoleScope.Organization, null, permissions).Value;
        await scene.Journey.InTenantAsync(db => { db.Add(role); return Task.CompletedTask; });
        return role;
    }

    private static async Task<Guid> ProposalIdAsync(Scene scene, Employee employee)
    {
        Guid id = default;
        await scene.Journey.InTenantAsync(async db => id = await db.Set<AssistantProposal>().AsNoTracking().Where(row => row.OwnerUserId == employee.UserId)
            .OrderBy(row => row.CreatedAtUtc).Select(row => row.Id).FirstAsync(Ct));
        return id;
    }

    private static async Task<Guid> PeriodAsync(Scene scene, Employee employee)
    {
        Guid? period = null;
        await scene.Journey.InTenantAsync(async db => period = await db.Members.AsNoTracking().Where(row => row.Id == employee.MemberId).Select(row => row.PeriodId).SingleAsync(Ct));
        return period!.Value;
    }

    private static async Task<IReadOnlyList<HelpdeskRequest>> RequestsAsync(Scene scene)
    {
        IReadOnlyList<HelpdeskRequest> rows = [];
        await scene.Journey.InTenantAsync(async db => rows = await db.Set<HelpdeskRequest>().AsNoTracking().ToListAsync(Ct));
        return rows;
    }

    private static async Task<int> InvitationsAsync(Scene scene)
    {
        var count = 0;
        await scene.Journey.InTenantAsync(async db => count = await db.Set<AuditEntry>().AsNoTracking()
            .CountAsync(row => row.EntityType == nameof(Invitation) && row.Action == AuditAction.Created, Ct));
        return count;
    }

    /// <summary>Ni la bandeja de Internos ni lo que se guarda del chat tienen lo que se mandó.</summary>
    private static async Task AssertHiddenAsync(Scene scene, Employee ana, string secret)
    {
        var chat = await scene.ChatAsync(ana);
        foreach (var path in new[] { $"/api/organization/whatsapp/internal/conversations/{chat.Id}", "/api/organization/whatsapp/internal/conversations" })
        {
            using var page = await scene.Journey.Owner.GetAsync(path, Ct);
            Assert.Equal(HttpStatusCode.OK, page.StatusCode);
            Assert.DoesNotContain(secret, await page.Content.ReadAsStringAsync(Ct), StringComparison.Ordinal);
        }
        Assert.Contains(Private, await scene.ChatTextsAsync(ana));
        Assert.All(await scene.ActionsAsync(ana), row => Assert.DoesNotContain(secret, row, StringComparison.Ordinal));
    }

    /// <summary>Lo que la prueba hace en el momento exacto en que se guarda.</summary>
    private sealed class Gate
    {
        internal Func<Task>? AfterAttempt { get; set; }
        internal Func<Task>? BeforeWrite { get; set; }
        internal Func<Task>? BeforeMark { get; set; }
    }

    private sealed class GatedWriter(IAssistantActionWriter inner, Gate gate) : IAssistantActionWriter
    {
        public IReadOnlyList<string> SaveRoutes => inner.SaveRoutes;

        public async Task<Result<AssistantActionWriteResult>> WriteAsync(object request, CancellationToken cancellationToken)
        {
            if (gate.BeforeWrite is { } before) await before();
            return await inner.WriteAsync(request, cancellationToken);
        }
    }

    private sealed class GatedProposals(IAssistantProposalService inner, Gate gate) : IAssistantProposalService
    {
        public Task<Result<AssistantProposalResponse>> GetAsync(Guid proposalId, CancellationToken ct) => inner.GetAsync(proposalId, ct);

        public async Task<Result<AssistantProposalAttemptResponse>> AttemptAsync(Guid proposalId, CancellationToken ct)
        {
            var attempt = await inner.AttemptAsync(proposalId, ct);
            if (gate.AfterAttempt is { } after) await after();
            return attempt;
        }

        public Task<Result<AssistantProposalResponse>> AppliedAsync(Guid proposalId, AssistantProposalAppliedRequest request, CancellationToken ct) =>
            inner.AppliedAsync(proposalId, request, ct);

        public async Task<Result> AcknowledgeAsync(Guid proposalId, CancellationToken ct)
        {
            if (gate.BeforeMark is { } before) await before();
            return await inner.AcknowledgeAsync(proposalId, ct);
        }
    }
}
