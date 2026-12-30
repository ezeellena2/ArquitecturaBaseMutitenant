using ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Helpdesk;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Tools;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Assistant;

/// <summary>Compara el mismo pedido en ambos idiomas con y sin las capacidades instalables de Soporte.</summary>
public sealed partial class AssistantTurnRoomTests
{
    [Fact]
    public async Task Helpdesk_questions_fit_the_common_turn_budget_in_both_languages()
    {
        await using var installed = new Stage { ConfigureModule = builder => HelpdeskTestHost.Configure(builder, syncWorker: false) };
        await installed.InitializeAsync();
        foreach (var (culture, question) in new[]
        {
            ("es-AR", "¿Qué pedidos de soporte siguen abiertos?"),
            ("en-US", "Which support requests are still open?"),
        })
        {
            var baseline = await MeasureAsync(stage, culture, question, false);
            var enabled = await MeasureAsync(installed, culture, question, true);
            var onScreen = await MeasureAsync(installed, culture, question, true, Screen("business.helpdesk"));
            TestContext.Current.TestOutputHelper?.WriteLine(
                $"{culture} sin soporte={baseline} con soporte={enabled} aporte={enabled - baseline} en pantalla={onScreen} margen mínimo={FixedCeiling - Math.Max(enabled, onScreen)}");
            Assert.InRange(baseline, 1, FixedCeiling);
            Assert.InRange(enabled, 1, FixedCeiling);
            Assert.InRange(onScreen, 1, FixedCeiling);
        }

        static async Task<long> MeasureAsync(Stage target, string culture, string question, bool enabled, object? screen = null)
        {
            var headers = target.Session.Client.DefaultRequestHeaders.AcceptLanguage;
            headers.Clear();
            headers.ParseAdd(culture);
            try
            {
                await target.ChangeLanguageAsync(culture);
                using var scope = target.Session.Host.Services.CreateScope();
                var catalog = scope.ServiceProvider.GetRequiredService<AssistantToolCatalog>();
                Assert.Equal(enabled, catalog.All.Any(tool => tool.Key == "org_helpdesk_requests"));
                var answer = await target.AskAsync(await target.Session.ConversationAsync(), null, null, screen, question);
                Assert.Equal("done", answer.Event);
                var (messages, tools) = target.Session.Provider.Requests.Last();
                Assert.Contains(tools, tool => tool.Name == "assistant_catalog");
                if (screen is not null)
                    Assert.Contains(tools, tool => tool.Name is "my_helpdesk_requests" or "org_helpdesk_requests");
                return Weigh(messages, tools);
            }
            finally
            {
                headers.Clear();
                await target.ChangeLanguageAsync("es-AR");
            }
        }
    }
}
