using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Domain.Authorization;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Helpdesk;

/// <summary>Un proyecto recién creado no tiene componentes y puede no mostrar la prioridad. Se usa lo que haya o se avisa.</summary>
public sealed partial class HelpdeskInstalledClassificationTests
{
    [Fact]
    public async Task A_new_project_is_classified_with_what_it_has_and_platform_sees_why_it_cannot()
    {
        await using var database = new ApiFactory();
        await database.InitializeAsync();
        using var net = new Network();
        await using var app = Install(database, net);
        using var admin = Client(app);
        await HelpdeskSettingsPersistenceTests.AuthorizeAsync(app, admin, PlatformPermissions.Settings.Manage);
        await ConnectAsync(admin, Jira, new { version = 0, site = Network.Site, email = "servicio@example.test", apiKey = "jira-ficticia" });
        await ConnectAsync(admin, OpenRouter, new { version = 0, apiKey = Network.Key });
        await FundAsync(admin, 0, 1m, 5m);
        using var member = Client(app);
        var owner = await AccountJourney.RegisterAsync(app, member, Ct);
        var tenant = await HelpdeskRequestPersistenceTests.EnableAsync(app, member, owner, "Proyecto nuevo");
        object summary = new { fieldId = "summary", required = true };
        object priorities = Field("priority", 1), components = Field("components", 1);

        // Sin componentes, sin ese campo o con demasiados, alcanza con la prioridad. Al revés, con el componente.
        await CheckAsync([summary, Field("components", 0), priorities], "priority", null);
        await CheckAsync([summary, new { fieldId = "components" }, priorities], "priority", null);
        await CheckAsync([summary, priorities], "priority", null);
        await CheckAsync([summary, Field("components", 51), priorities], "priority", null);
        await CheckAsync([summary, components], "components", null);
        await CheckAsync([summary, Field("priority", 0), components], "components", null);
        // Sin ninguna de las dos no se consulta ni se reserva.
        await CheckAsync([summary], null, "NoOptions");
        await CheckAsync([summary, Field("components", 0)], null, "NoOptions");
        await CheckAsync([summary, Field("components", 51), Field("priority", 51)], null, "TooManyOptions");
        // Si no se pudo leer, el pedido todavía puede salir hacia la IA: no se puede decir lo contrario.
        await CheckAsync([], null, "Unreadable");
        // Alcanza con que un tipo se pueda clasificar para que la pantalla lo diga.
        net.ImprovementFields = [summary];
        await CheckAsync([summary, priorities], "priority", null);
        net.ImprovementFields = [summary, priorities];
        await CheckAsync([summary], null, null);

        async Task CheckAsync(object[] fields, string? suggested, string? issue)
        {
            net.Fields = fields;
            // Volver a probar la conexión descarta lo que se sabía del proyecto anterior.
            using (var status = JsonDocument.Parse(await admin.GetStringAsync(Jira, Ct)))
            using (var tested = await PlatformJourney.PostAsync(admin, Jira + "/test",
                new { version = status.RootElement.GetProperty("version").GetUInt32() }, Ct))
                Assert.Equal(HttpStatusCode.OK, tested.StatusCode);
            var settings = await admin.GetFromJsonAsync<JsonElement>(Budgets, Ct);
            Assert.Equal(issue, settings.TryGetProperty("classificationIssue", out var reason) ? reason.GetString() : null);
            Assert.Equal(issue is null or "Unreadable", await OfferedAsync(member));
            var (asked, tickets) = (net.Questions.Count, net.Tickets);

            await SendAsync(app, member, tenant, "Pedido de un proyecto nuevo");

            Assert.Equal(tickets + 1, net.Tickets);
            Assert.Equal(suggested == "priority", net.LastTicket.TryGetProperty("priority", out _));
            Assert.Equal(suggested == "components", net.LastTicket.TryGetProperty("components", out _));
            Assert.Equal(asked + (suggested is null ? 0 : 1), net.Questions.Count);
            if (suggested is null) return;
            using var question = JsonDocument.Parse(net.Questions[^1]);
            var messages = question.RootElement.GetProperty("messages");
            using var data = JsonDocument.Parse(messages[1].GetProperty("content").GetString()!);
            var (kept, dropped, unasked) = suggested == "priority" ? ("priorities", "components", "componentId")
                : ("components", "priorities", "priorityId");
            Assert.Single(data.RootElement.GetProperty(kept).EnumerateArray());
            Assert.False(data.RootElement.TryGetProperty(dropped, out _));
            Assert.DoesNotContain(unasked, messages[0].GetProperty("content").GetString());
        }
    }

    private static object Field(string fieldId, int count) => new
    {
        fieldId,
        allowedValues = Enumerable.Range(fieldId == "priority" ? 2 : 31, count)
            .Select(id => new { id = id.ToString(CultureInfo.InvariantCulture), name = id == 2 ? "Alta" : "Accesos" }),
    };
}
