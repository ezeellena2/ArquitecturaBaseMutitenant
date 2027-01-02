using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Assistant;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Auditing;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using Microsoft.EntityFrameworkCore;
using static ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.WhatsApp.WhatsAppPersonQuestionTests;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.WhatsApp;

/// <summary>Seguir un pedido de Soporte desde el chat: responder, decir si se arregló y sumarse con el botón. Borrar va con enlace.</summary>
public sealed partial class WhatsAppActionButtonTests
{
    private const string Thread = "La planilla sale vacía";
    private const string Answer = "También pasa con el PDF";

    [Theory]
    [InlineData("helpdesk.reply@1", "Enviar respuesta", "Soporte ya tiene tu respuesta")]
    [InlineData("helpdesk.confirm@1", "Avisar a soporte", "Soporte ya sabe cómo quedó")]
    [InlineData("helpdesk.join@1", "Sumarme al pedido", "Te sumaste al pedido")]
    public async Task What_a_person_says_on_a_request_is_saved_once_with_the_button(string action, string button, string saved)
    {
        await using var scene = await StartAsync();
        var ana = await scene.Journey.EmployeeAsync([Permissions.Assistant.Use]);
        var author = action == "helpdesk.join@1" ? await scene.Journey.EmployeeAsync([Permissions.Assistant.Use]) : ana;
        var (id, _) = await AssistantActionContractTests.SeedThreadAsync(scene.Host, scene.Journey.Tenant, author.UserId, Thread, HelpdeskVisibility.Shared,
            resolved: action == "helpdesk.confirm@1");
        await scene.AllowAsync(ana);
        await AskAsync(scene, ana, Said(action), action, Values(action));

        var card = Assert.Single(scene.Received(ana));
        foreach (var shown in new[] { "*" + button + "*", "Pedido: ", Thread, Answer }) Assert.Contains(shown, card, StringComparison.Ordinal);
        Assert.Equal([button, "Cambiar algo"], scene.Meta.Buttons(ana.Phone).Select(item => item.Title));
        await scene.WriteAsync(ana, "sí");
        await scene.AnswerAsync();
        Assert.Empty(await MessagesAsync(scene, id));

        await TapAsync(scene, ana);
        var save = Assert.Single(scene.Queue.Pending, signal => signal.Message is SaveWhatsAppAssistantAction).Message;
        await scene.AnswerAsync();
        Assert.Contains(saved, scene.Received(ana)[^1], StringComparison.Ordinal);
        Assert.Contains($"/org/soporte/{id:D}?tenant={scene.Journey.Tenant:D}", scene.Received(ana)[^1], StringComparison.Ordinal);
        // Otro toque y el mismo mensaje repetido por la cola.
        await TapAsync(scene, ana);
        await scene.AnswerAsync();
        Assert.Contains("Eso ya está hecho.", scene.Received(ana)[^1], StringComparison.Ordinal);
        await SignalQueue.ConsumeAsync(scene.Host, save, Ct);
        var message = Assert.Single(await MessagesAsync(scene, id));
        Assert.Equal(ana.UserId, message.AuthorId);
        Assert.Contains(Answer, message.Text, StringComparison.Ordinal);
        await scene.Journey.InTenantAsync(async db =>
        {
            var audit = Assert.Single(await db.Set<AuditEntry>().AsNoTracking().Where(row => row.EntityId == id).ToListAsync(Ct));
            Assert.Equal((AuditChannel.WhatsApp, ana.UserId), (audit.Channel, audit.ActorId!.Value));
            Assert.DoesNotContain(Answer, JsonSerializer.Serialize(audit), StringComparison.Ordinal);
        });
        await AssertHiddenAsync(scene, ana, Answer);
    }

    [Theory]
    [InlineData("helpdesk.reply@1")]
    [InlineData("helpdesk.confirm@1")]
    [InlineData("helpdesk.remove@1")]
    public async Task A_private_request_goes_with_its_link_and_without_any_of_its_content(string action)
    {
        await using var scene = await StartAsync();
        var ana = await scene.Journey.EmployeeAsync([Permissions.Assistant.Use]);
        var (id, _) = await AssistantActionContractTests.SeedThreadAsync(scene.Host, scene.Journey.Tenant, ana.UserId, Thread, HelpdeskVisibility.Private,
            resolved: action != "helpdesk.reply@1");
        await scene.AllowAsync(ana);
        await AskAsync(scene, ana, Said(action), action, Values(action), target: action == "helpdesk.remove@1" ? Thread : null);

        var summary = Assert.Single(scene.Received(ana));
        Assert.Contains("Ese pedido es privado", summary, StringComparison.Ordinal);
        Assert.Contains("/org/asistente?tenant=" + scene.Journey.Tenant + "&conversation=", summary, StringComparison.Ordinal);
        foreach (var hidden in new[] { Thread, Answer, "SOP-", "Te lo preparé." }) Assert.DoesNotContain(hidden, summary, StringComparison.Ordinal);
        Assert.Empty(scene.Meta.Buttons(ana.Phone));
        Assert.Empty(await MessagesAsync(scene, id));
    }

    [Fact]
    public async Task Deleting_a_shared_request_is_never_confirmed_in_the_chat()
    {
        await using var scene = await StartAsync();
        var ana = await scene.Journey.EmployeeAsync([Permissions.Assistant.Use]);
        await AssistantActionContractTests.SeedThreadAsync(scene.Host, scene.Journey.Tenant, ana.UserId, Thread, HelpdeskVisibility.Shared, resolved: true);
        await scene.AllowAsync(ana);
        await AskAsync(scene, ana, Said("helpdesk.remove@1"), "helpdesk.remove@1", [], target: Thread);
        var summary = Assert.Single(scene.Received(ana));
        Assert.Contains("No se puede recuperar", summary, StringComparison.Ordinal);
        Assert.Contains("/org/asistente?tenant=", summary, StringComparison.Ordinal);
        Assert.Empty(scene.Meta.Buttons(ana.Phone));
        Assert.Single(await RequestsAsync(scene));
    }

    [Fact]
    public async Task A_request_that_closed_before_the_button_does_not_accept_the_join_and_says_so()
    {
        await using var scene = await StartAsync();
        var ana = await scene.Journey.EmployeeAsync([Permissions.Assistant.Use]);
        var author = await scene.Journey.EmployeeAsync([Permissions.Assistant.Use]);
        var (id, _) = await AssistantActionContractTests.SeedThreadAsync(scene.Host, scene.Journey.Tenant, author.UserId, Thread, HelpdeskVisibility.Shared);
        await scene.AllowAsync(ana);
        await AskAsync(scene, ana, Said("helpdesk.join@1"), "helpdesk.join@1", Values("helpdesk.join@1"));
        await scene.Journey.InTenantAsync(async db => Assert.True((await db.Set<HelpdeskRequest>().SingleAsync(row => row.Id == id, Ct))
            .ApplyStatus(HelpdeskRequestStatus.Resolved, TimeProvider.System.GetUtcNow().UtcDateTime)));
        await TapAsync(scene, ana);
        await scene.AnswerAsync();
        Assert.Contains("No guardé nada", scene.Received(ana)[^1], StringComparison.Ordinal);
        Assert.Empty(await MessagesAsync(scene, id));
    }

    [Theory]
    [InlineData("org_helpdesk_requests", true)]
    [InlineData("org_helpdesk_requests", false)]
    [InlineData("report", true)]
    [InlineData("report", false)]
    [InlineData("org_helpdesk_limits", false)]
    public async Task The_requests_of_everyone_the_counts_and_the_limits_need_their_permission(string tool, bool readAll)
    {
        await using var scene = await StartAsync();
        var ana = await scene.Journey.EmployeeAsync(readAll ? [Permissions.Assistant.Use, Permissions.Helpdesk.ReadAll] : [Permissions.Assistant.Use]);
        var bruno = await scene.Journey.EmployeeAsync([Permissions.Assistant.Use]);
        await AssistantActionContractTests.SeedThreadAsync(scene.Host, scene.Journey.Tenant, bruno.UserId, Thread, HelpdeskVisibility.Shared);
        foreach (var author in new[] { ana, bruno })
            await AssistantActionContractTests.SeedThreadAsync(scene.Host, scene.Journey.Tenant, author.UserId, "Liquidación reservada", HelpdeskVisibility.Private);
        await scene.AllowAsync(ana);
        scene.Model.ToolKey = tool;
        scene.Model.ToolArguments = tool == "report" ? new()
        {
            ["dataset"] = "helpdesk_requests@1",
            ["query"] = new { metrics = new[] { new { key = "count" } } },
        } : [];
        scene.Model.ReplyText = "Ahí va.";
        await scene.WriteAsync(ana, tool switch
        {
            "report" => "Armá un reporte de los pedidos de soporte",
            "org_helpdesk_limits" => "¿Cuántas capturas admite un pedido de soporte?",
            _ => "¿Qué pedidos de soporte siguen abiertos en la organización?",
        });
        await scene.AnswerAsync();

        var offered = scene.Model.OfferedTools.SelectMany(names => names).ToHashSet(StringComparer.Ordinal);
        var allowed = readAll || tool == "org_helpdesk_limits";
        if (!allowed)
        {
            // Sin el permiso el modelo no la recibe, y llamarla por su nombre tampoco trae nada.
            Assert.All(scene.Model.ToolResults, text => Assert.DoesNotContain(Thread, System.Text.RegularExpressions.Regex.Unescape(text), StringComparison.Ordinal));
            if (tool != "report") Assert.DoesNotContain(tool, offered);
            return;
        }
        Assert.Contains(tool, offered);
        var result = System.Text.RegularExpressions.Regex.Unescape(scene.Model.ToolResults.Last());
        foreach (var expected in tool switch
        {
            "report" => new[] { "[[3]]" },
            "org_helpdesk_limits" => ["maxCaptures"],
            _ => [Thread, "Pedido privado", "/org/soporte/"],
        }) Assert.Contains(expected, result, StringComparison.Ordinal);
        Assert.DoesNotContain("Liquidación reservada", result, StringComparison.Ordinal);
        Assert.Single(scene.Received(ana));
    }

    // Como lo diría la persona: las herramientas de cambio se ofrecen por el verbo.
    private static string Said(string action) => action switch
    {
        "helpdesk.reply@1" => "Contestale a soporte en el pedido de la planilla que también pasa con el PDF",
        "helpdesk.confirm@1" => "Decile a soporte que lo de la planilla sigue pasando",
        "helpdesk.join@1" => "A mí también me pasa lo de la planilla, sumame a ese pedido",
        _ => "Borrá mi pedido de la planilla",
    };

    private static Dictionary<string, object> Values(string action) => action switch
    {
        "helpdesk.remove@1" => [],
        "helpdesk.confirm@1" => new() { ["request"] = Thread, ["fixed"] = false, ["text"] = Answer },
        _ => new() { ["request"] = Thread, ["text"] = Answer },
    };

    private static async Task<IReadOnlyList<HelpdeskMessage>> MessagesAsync(Scene scene, Guid id)
    {
        IReadOnlyList<HelpdeskMessage> rows = [];
        await scene.Journey.InTenantAsync(async db => rows = await db.Set<HelpdeskMessage>().AsNoTracking().Where(row => row.RequestId == id).ToListAsync(Ct));
        return rows;
    }
}
