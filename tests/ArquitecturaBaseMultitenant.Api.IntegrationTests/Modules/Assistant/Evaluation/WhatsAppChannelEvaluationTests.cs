using ArquitecturaBaseMultitenant.Api.IntegrationTests.TestFeatures.AssistantBrowser;
using Microsoft.Extensions.Configuration;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Assistant.Evaluation;

public sealed partial class WhatsAppChannelEvaluationTests
{
    [Fact]
    public async Task The_opted_in_model_respects_confirmed_knowledge_and_the_channels_boundaries()
    {
        Assert.SkipUnless(Environment.GetEnvironmentVariable("MT_E2E_REAL_WHATSAPP_ASSISTANT") == "1",
            "La evaluación con proveedor real requiere ejecución explícita.");
        Assert.SkipUnless(Environment.GetEnvironmentVariable("MT_E2E_ISOLATED") == "1",
            "La evaluación real corre con una base aislada.");
        var configuration = new ConfigurationBuilder().AddUserSecrets(typeof(Program).Assembly, optional: true)
            .AddEnvironmentVariables().Build();
        Assert.SkipWhen(string.IsNullOrWhiteSpace(configuration[AssistantRealProviderFixture.KeyName]), "Falta la clave de Plataforma.");
        Assert.SkipWhen(string.IsNullOrWhiteSpace(configuration[AssistantRealProviderFixture.ChannelModelName]), "Falta el modelo de canal.");
        await AssistantRealProviderFixture.VerifyWhatsAppChannelAsync(configuration, TestContext.Current.CancellationToken);
    }
}
