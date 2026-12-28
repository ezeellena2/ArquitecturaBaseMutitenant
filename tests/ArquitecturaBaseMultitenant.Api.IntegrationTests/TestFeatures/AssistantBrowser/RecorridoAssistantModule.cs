using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Integrations;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.TestFeatures.AssistantBrowser;

public static class RecorridoAssistantModule
{
    public static void Configure(IWebHostBuilder builder) => builder
        .UseSetting("Assistant:UseFakeChatClient", "true")
        .UseSetting("Assistant:IsolatedE2E", "true")
        .UseSetting("Assistant:TurnWorkerEnabled", "true")
        .UseSetting("Assistant:Channel:ProviderModelId", RecorridoChannelProvider.ModelId)
        .UseSetting("Speech:OpenAI:ApiKey", "isolated-speech-provider-key")
        .UseSetting("Assistant:Platform:ApiKey", "isolated-assistant-provider-key")
        .ConfigureAppConfiguration((_, configuration) => configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Assistant:UseFakeChatClient"] = "true",
            ["Assistant:IsolatedE2E"] = "true",
            ["Assistant:TurnWorkerEnabled"] = "true",
            ["Assistant:Channel:ProviderModelId"] = RecorridoChannelProvider.ModelId,
            ["Assistant:Authoring:ProviderModelId"] = RecorridoChannelProvider.ModelId,
            ["Assistant:Authoring:HomeHandoffWritesEnabled"] = "true",
            ["Assistant:Context:WritesEnabled"] = "true",
            ["Speech:OpenAI:ApiKey"] = "isolated-speech-provider-key",
            ["Assistant:Platform:ApiKey"] = "isolated-assistant-provider-key",
        }))
        .ConfigureTestServices(services =>
        {
            AssistantFakeChatRegistration.Configure(services);
            services.RemoveAll<IAssistantChannelProvider>();
            services.AddScoped<IAssistantChannelProvider, RecorridoChannelProvider>();
            services.RemoveAll<IAssistantChannelAuthoringProvider>();
            services.AddScoped<IAssistantChannelAuthoringProvider, RecorridoChannelProvider>();
            services.RemoveAll<IAssistantSpeechClient>();
            services.AddScoped<IAssistantSpeechClient, RecorridoSpeechClient>();
            // Las acciones se ofrecen solo calificadas (0068 §12): el entorno aislado las califica con el modelo falso.
            FakeChatClient.QualifyActionsWithInitialModels(services);
        });
}
