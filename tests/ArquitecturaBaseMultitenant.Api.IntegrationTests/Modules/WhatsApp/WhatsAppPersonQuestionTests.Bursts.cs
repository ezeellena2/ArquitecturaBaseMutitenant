using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.WhatsApp;

/// <summary>Una ráfaga se contesta entera, y el chat deja de esperar solo cuando no queda nada sin contestar.</summary>
public sealed partial class WhatsAppPersonQuestionTests
{
    [Fact]
    public async Task Everything_written_or_said_in_a_burst_reaches_the_assistant_and_ends_the_wait()
    {
        await using var scene = await Scene.StartAsync(factory);
        var ana = await scene.Journey.EmployeeAsync(Reader);
        Read(scene, "org_invitations", Secret, Invitations());
        await scene.AllowAsync(ana);
        await scene.WriteAsync(ana, "¿Qué invitaciones", "se vencieron esta semana?");
        await scene.AnswerAsync();
        Assert.Contains(scene.Model.Contexts, context => context.Contains("¿Qué invitaciones\nse vencieron esta semana?", StringComparison.Ordinal));
        Assert.Null((await scene.ChatAsync(ana)).WaitingSinceUtc);

        scene.Model.Contexts.Clear();
        await scene.PassAsync(ana, TimeSpan.FromMinutes(1));
        await scene.AddMediaAsync(ana, WhatsAppMediaKind.Audio, "decime cuántas invitaciones hay");
        await scene.Journey.ReceiveAsync(ana, "las que vencieron");
        await scene.BurstAsync(ana);
        await scene.AnswerAsync();
        Assert.Contains(scene.Model.Contexts, context => context.Contains("decime cuántas invitaciones hay\nlas que vencieron", StringComparison.Ordinal));
        Assert.DoesNotContain(scene.Model.Contexts, context => context.Contains("esta semana?\ndecime", StringComparison.Ordinal));
        Assert.Equal(2, scene.Received(ana).Count);
        Assert.Null((await scene.ChatAsync(ana)).WaitingSinceUtc);
    }

    [Theory]
    [InlineData("mixed", "Decile a Juan que llego tarde")]
    [InlineData("question", "Quiero hablar con una persona")]
    public async Task What_was_asked_to_a_person_in_the_same_burst_keeps_waiting(string intent, string request)
    {
        foreach (var requestFirst in new[] { true, false })
        {
            await using var scene = await Scene.StartAsync(factory);
            var ana = await scene.Journey.EmployeeAsync(Reader);
            Read(scene, "org_invitations", Secret, Invitations());
            await scene.AllowAsync(ana);
            scene.Intent.Answer = intent;
            await scene.WriteAsync(ana, requestFirst ? [request, Question] : [Question, request]);
            await scene.AnswerAsync();
            Assert.Contains(Secret, Assert.Single(scene.Received(ana)), StringComparison.Ordinal);
            // El Asistente lee las dos cosas, para decir qué no hizo.
            Assert.Contains(scene.Model.Contexts, context => context.Contains(request, StringComparison.Ordinal) && context.Contains(Question, StringComparison.Ordinal));
            Assert.NotNull((await scene.ChatAsync(ana)).WaitingSinceUtc);
        }
    }

    [Fact]
    public async Task With_the_assistant_attending_the_chat_passes_to_a_person_after_the_answer()
    {
        await using var scene = await Scene.StartAsync(factory);
        await scene.AttendWithAssistantAsync();
        var ana = await scene.Journey.EmployeeAsync(Reader);
        Read(scene, "org_invitations", Secret, Invitations());
        await scene.AllowAsync(ana);
        await scene.WriteAsync(ana, "Quiero hablar con una persona", Question);
        await scene.AnswerAsync();
        // El envío terminado deja la señal del pase.
        await scene.AnswerAsync();
        var chat = await scene.ChatAsync(ana);
        Assert.Equal((WhatsAppAttentionMode.Person, WhatsAppNeedsPersonReason.RequestedPerson), (chat.AttentionMode, chat.NeedsPersonReason));
        Assert.NotNull(chat.WaitingSinceUtc);
        Assert.Collection(scene.Received(ana),
            answer => Assert.Contains(Secret, answer, StringComparison.Ordinal),
            passed => Assert.Contains("Te paso con una persona", passed, StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("photo")]
    [InlineData("old")]
    [InlineData("many")]
    public async Task The_chat_keeps_waiting_for_whatever_was_not_answered(string pending)
    {
        await using var scene = await Scene.StartAsync(factory);
        var ana = await scene.Journey.EmployeeAsync(Reader);
        Read(scene, "org_invitations", Secret, Invitations());
        await scene.AllowAsync(ana);
        scene.Intent.Answer = "other";
        if (pending == "many") await scene.WriteAsync(ana, "Hola");
        else await scene.WriteAsync(ana, "Necesito ayuda con mi recibo");
        switch (pending)
        {
            case "photo":
                // Solo queda la foto: el pedido ya se respondió.
                await scene.Journey.InTenantAsync(async db => (await db.Set<WhatsAppChat>().SingleAsync(row => row.WaId == ana.Phone, Ct)).ResolveAttention(Now()));
                await scene.PassAsync(ana, TimeSpan.FromMinutes(1));
                await scene.AddMediaAsync(ana, WhatsAppMediaKind.Image);
                break;
            case "old":
                // El pedido tiene más de un día, pero la conversación nunca se cerró.
                await scene.PassAsync(ana, TimeSpan.FromHours(20));
                await scene.WriteAsync(ana, "hola");
                await scene.PassAsync(ana, TimeSpan.FromHours(10));
                break;
            default:
                await scene.WriteAsync(ana, "Necesito ayuda con mi recibo");
                for (var index = 0; index < 12; index++) await scene.WriteAsync(ana, "hola");
                break;
        }
        scene.Intent.Answer = "question";
        await scene.WriteAsync(ana, Question);
        await scene.AnswerAsync();
        Assert.Contains(Secret, scene.Received(ana)[^1], StringComparison.Ordinal);
        Assert.NotNull((await scene.ChatAsync(ana)).WaitingSinceUtc);

        static DateTime Now() => TimeProvider.System.GetUtcNow().UtcDateTime;
    }

    [Fact]
    public async Task Two_questions_in_a_row_end_the_wait_when_the_second_is_answered()
    {
        await using var scene = await Scene.StartAsync(factory);
        var ana = await scene.Journey.EmployeeAsync(Reader);
        Read(scene, "org_invitations", Secret, Invitations());
        await scene.AllowAsync(ana);
        await scene.WriteAsync(ana, Question);
        await scene.WriteAsync(ana, "¿Y las de esta semana?");
        await scene.AnswerAsync();
        Assert.Equal(2, scene.Received(ana).Count);
        var chat = await scene.ChatAsync(ana);
        Assert.Null(chat.WaitingSinceUtc);
        Assert.False(chat.AwaitingReply);
    }

    [Fact]
    public async Task The_rows_of_the_private_assistant_do_not_hide_what_the_bot_did_nor_a_suggested_form()
    {
        await using var scene = await Scene.StartAsync(factory);
        var ana = await scene.Journey.EmployeeAsync(Reader);
        Read(scene, "org_invitations", Secret, Invitations());
        await scene.AllowAsync(ana);
        await scene.WriteAsync(ana, Question);
        var chat = await scene.ChatAsync(ana);
        await scene.Journey.InTenantAsync(db =>
        {
            var atUtc = TimeProvider.System.GetUtcNow().UtcDateTime.AddMinutes(-30);
            db.Add(WhatsAppAssistantAction.Decide(chat.Id, Guid.CreateVersion7(), 0, "AnswerFromKnowledge", null, null, null, atUtc));
            for (var index = 0; index < 12; index++)
                db.Add(WhatsAppAssistantAction.Decide(chat.Id, Guid.CreateVersion7(), 0, WhatsAppPersonActionKind.Answer, null, null, null, atUtc.AddMinutes(index + 1)));
            return Task.CompletedTask;
        });
        await using var scope = scene.Host.Services.CreateAsyncScope();
        using var organization = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(scene.Journey.Tenant);
        Assert.Single(await scope.ServiceProvider.GetRequiredService<IWhatsAppAssistantTurnReader>().ListPriorActionsAsync(chat.Id, Ct));
    }
}
