using ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Helpdesk;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Help;
using ArquitecturaBaseMultitenant.Application.Models.Help;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Domain.Users;
using Microsoft.Extensions.DependencyInjection;
using static ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Integrations.McpTestData;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.TestFeatures.ChannelQuestions.Helpdesk;

/// <summary>SP-13. La ayuda explica cómo seguir un pedido ya enviado sin prometer una respuesta ni sugerir un duplicado.</summary>
[Collection(ApiTestGroup.Name)]
public sealed class HelpdeskChannelHelpTests(ApiFactory factory)
{
    private const string Topic = "helpdesk.requests";
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("es", "¿Por qué mi pedido no tiene número?", "No hace falta mandarlo de nuevo")]
    [InlineData("es", "¿Qué me contestaron?", "leé las respuestas")]
    [InlineData("es", "¿Cuánto tarda? ¿Lo leyó alguien?", "No hay un plazo")]
    [InlineData("es", "Me equivoqué, borralo", "Si está cerrado y aparece **Borrar pedido**")]
    [InlineData("es", "¿Cómo silencio los avisos de un solo pedido?", "activá **Silenciar WhatsApp**")]
    [InlineData("en", "Why doesn't my request have a number?", "No need to send it again")]
    [InlineData("en", "What did support reply?", "read the replies")]
    [InlineData("en", "How long does it take? Has anyone read it?", "no set response time")]
    [InlineData("en", "I made a mistake, delete it", "If the request is closed and **Delete request** appears")]
    [InlineData("en", "How do I mute notifications for just one request?", "turn on **Mute WhatsApp**")]
    public async Task Assistant_search_explains_sent_requests_only_with_the_module_and_either_permission(
        string language, string question, string expected)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var reader = scope.ServiceProvider.GetRequiredService<IHelpArticleReader>();
        var context = new HelpArticleContext(Access.Business, language, [.. reader.Catalog.Select(item => item.RouteKey)],
            [Permissions.Helpdesk.Request], [HelpdeskFeature.Key]);
        var search = new HelpArticleRequest(null, question);
        foreach (var permission in new[] { Permissions.Helpdesk.Request, Permissions.Helpdesk.ReadAll })
        {
            var articles = await reader.SearchAsync(search, context with { Permissions = [permission] }, Ct);
            var guide = Assert.Single(articles, article => article.TopicKey == Topic);
            Assert.Contains(expected, guide.Text, StringComparison.Ordinal);
        }

        var direct = new HelpArticleRequest(Topic, null);
        Assert.Empty(await reader.SearchAsync(direct, context with { Permissions = [] }, Ct));
        Assert.Empty(await reader.SearchAsync(direct, context with { Modules = [] }, Ct));
        Assert.Empty(await reader.SearchAsync(direct, context with { Access = Access.Consumer }, Ct));
    }

    [Fact]
    public async Task Mcp_finds_the_number_explanation_without_granting_creation_or_revealing_any_request()
    {
        using var host = HelpdeskTestHost.Installed(factory);
        using var owner = Client(host);
        var account = await AccountJourney.RegisterAsync(host, owner, Ct);
        var tenant = await HelpdeskRequestPersistenceTests.EnableAsync(host, owner, account, "Ayuda de Soporte");
        await EnableAsync(factory, tenant);
        const string title = "Anexo privado sobre el pedido sin número";
        using var submitted = await HelpdeskRequestPersistenceTests.SubmitAsync(owner, Guid.NewGuid().ToString("N"), title);
        submitted.EnsureSuccessStatusCode();
        using var client = Client(host);
        var author = await IssueAsync(owner, Permissions.Helpdesk.Request);
        var reader = await IssueAsync(owner, Permissions.Helpdesk.ReadAll);
        var other = await IssueAsync(owner, Permissions.Users.Read);
        const string uri = "help://" + Topic;
        foreach (var token in new[] { author, reader })
        {
            var resources = await ResourcesAsync(client, token);
            Assert.Contains(uri, resources);
            if (token == author) Assert.Contains("help://helpdesk.new", resources);
            else Assert.DoesNotContain("help://helpdesk.new", resources);
            foreach (var (language, search, expected) in new[]
            {
                ("es", "¿Por qué mi pedido no tiene número?", "El número se agrega solo"),
                ("en", "Why doesn't my request have a number?", "The number is added automatically"),
            })
            {
                var result = await ReadAsync(client, token, "org_help_v1", new { search, language });
                Assert.DoesNotContain(title, result.ToString(), StringComparison.Ordinal);
                Assert.DoesNotContain("Falla de prueba", result.ToString(), StringComparison.Ordinal);
                var guide = Assert.Single(result.GetProperty("articles").EnumerateArray(),
                    item => item.GetProperty("topicKey").GetString() == Topic);
                Assert.Contains(expected, guide.GetProperty("text").GetString()!, StringComparison.Ordinal);
            }
        }

        Assert.DoesNotContain(uri, await ResourcesAsync(client, other));
        var denied = await ReadAsync(client, other, "org_help_v1", new { topicKey = Topic });
        Assert.Empty(denied.GetProperty("articles").EnumerateArray());
        var hidden = await RpcAsync(client, other, "resources/read", new { uri });
        Assert.Equal("Integrations.Resource.NotFound", hidden.GetProperty("error").GetProperty("data").GetProperty("code").GetString());
    }
}
