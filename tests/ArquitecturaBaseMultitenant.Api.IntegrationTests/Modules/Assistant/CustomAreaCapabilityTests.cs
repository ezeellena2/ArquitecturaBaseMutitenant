using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.TestFeatures.AssistantTurns;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.TestFeatures.Capabilities;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Capabilities;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Features;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Assistant;

/// <summary>
/// IA-04 (parte Asistente): una lectura y una pantalla inventadas registradas solo por los puertos de capacidades aparecen
/// automáticamente en el Asistente con sus textos y etiqueta traducida, y desaparecen al apagar su módulo.
/// </summary>
[Collection(ApiTestGroup.Name)]
public sealed class CustomAreaCapabilityTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task IA04_custom_area_source_appears_in_assistant_with_area_texts_and_disappears_when_module_is_off()
    {
        await using var session = await AssistantTurnTestSession.CreateAsync("business",
            configure: builder => builder
                .UseSetting("Assistant:Context:WritesEnabled", "true")
                .ConfigureTestServices(services =>
                {
                    services.AddSingleton<IFeatureDefinitionContributor, TestAreaCapabilitySource>();
                    services.AddScoped<IReadCapabilitySource, TestAreaCapabilitySource>();
                    services.AddSingleton<IAssistantScreenSource, TestAreaCapabilitySource>();
                }));

        var orgId = session.TenantId!.Value;
        await TestAreaCapabilitySource.SetModuleAsync(session.Host.Services, orgId, enabled: true, Ct);

        var widgetId = Guid.NewGuid().ToString("D");
        var conversation = await CreateConversationAsync(session.Client, session.Path);

        // 1. Módulo prendido: el contexto de pantalla se precarga, la herramienta aparece y el evento tool lleva la etiqueta del área.
        session.Provider.ToolKey = TestAreaCapabilitySource.ReadKey;
        session.Provider.ToolArguments = new Dictionary<string, object?> { ["widgetId"] = widgetId };
        session.Provider.Release();
        var framesOn = await SendAndCollectAsync(session.Client, session.Path, conversation, "¿Qué tiene este widget?",
            new { screen = TestAreaCapabilitySource.ScreenKey, record = new { type = "widget", id = widgetId } });

        var toolFrame = Assert.Single(framesOn, frame => frame.Event == "tool" && frame.Data.GetProperty("state").GetString() == "running");
        Assert.Equal("Tool." + TestAreaCapabilitySource.ReadKey, toolFrame.Data.GetProperty("labelKey").GetString());
        Assert.Equal("Consultando widgets de prueba…", toolFrame.Data.GetProperty("label").GetString());
        var doneOn = Assert.Single(framesOn, frame => frame.Event == "done");
        Assert.Equal("Complete", doneOn.Data.GetProperty("message").GetProperty("status").GetString());
        Assert.True(session.Provider.PreloadedScreenContexts.TryDequeue(out var preloaded));
        Assert.Contains("Widget de prueba", preloaded, StringComparison.Ordinal);
        while (session.Provider.PreloadedScreenContexts.TryDequeue(out _)) { }
        while (session.Provider.OfferedTools.TryDequeue(out _)) { }

        // 2. Módulo apagado: desaparece del catálogo de herramientas y el registro de la pantalla ya no se lee.
        await TestAreaCapabilitySource.SetModuleAsync(session.Host.Services, orgId, enabled: false, Ct);
        session.Provider.ToolKey = null;
        var conversation2 = await CreateConversationAsync(session.Client, session.Path);
        var framesOff = await SendAndCollectAsync(session.Client, session.Path, conversation2, "¿Qué tiene este widget?",
            new { screen = TestAreaCapabilitySource.ScreenKey, record = new { type = "widget", id = widgetId } });

        var doneOff = Assert.Single(framesOff, frame => frame.Event == "done");
        Assert.Equal("Complete", doneOff.Data.GetProperty("message").GetProperty("status").GetString());
        Assert.True(session.Provider.PreloadedScreenContexts.TryDequeue(out var preloadedOff));
        Assert.Contains("unavailable", preloadedOff, StringComparison.Ordinal);
        Assert.DoesNotContain("Widget de prueba", preloadedOff, StringComparison.Ordinal);
        Assert.True(session.Provider.OfferedTools.TryDequeue(out var toolsOff));
        Assert.DoesNotContain(TestAreaCapabilitySource.ReadKey, toolsOff);
    }

    private static async Task<AssistantConversationSummaryResponse> CreateConversationAsync(HttpClient client, string path)
    {
        using var request = AssistantTurnTestSession.Request(HttpMethod.Post, path + "/conversations", "{}", Guid.NewGuid());
        using var response = await client.SendAsync(request, Ct);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<AssistantConversationSummaryResponse>(AssistantTurnTestSession.Json, Ct))!;
    }

    private static async Task<List<AssistantSseTestReader.Frame>> SendAndCollectAsync(HttpClient client, string path,
        AssistantConversationSummaryResponse conversation, string text, object context)
    {
        var body = JsonSerializer.Serialize(new { text, attachmentIds = Array.Empty<Guid>(), conversationVersion = conversation.Version, context });
        using var request = AssistantTurnTestSession.Request(HttpMethod.Post,
            path + $"/conversations/{conversation.Id:D}/messages", body, Guid.NewGuid());
        using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, Ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var stream = await AssistantSseTestReader.OpenAsync(response, Ct);
        var frames = new List<AssistantSseTestReader.Frame>();
        while (true)
        {
            var frame = await stream.NextAsync(Ct);
            frames.Add(frame);
            if (frame.Event is "done" or "error") return frames;
        }
    }
}
