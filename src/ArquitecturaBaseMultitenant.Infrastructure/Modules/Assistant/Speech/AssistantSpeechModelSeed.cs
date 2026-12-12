using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Configuration;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Domain.Auditing;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Extensions;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Assistant.Speech;

internal sealed class AssistantSpeechModelSeed(ApplicationDbContext context, ISecurityEventRepository events,
    TimeProvider clock) : IModuleDataSeedContributor
{
    public async Task StageAsync(CancellationToken ct)
    {
        context.RequireTransaction();
        const string provider = nameof(AssistantProvider.OpenAI);
        const string modelId = AssistantSpeechOptions.DefaultModel;
        if (await context.Set<AssistantModelPrice>().AnyAsync(row => row.Provider == provider && row.ProviderModelId == modelId, ct))
            return;

        // Catálogo de OpenAI, 2026-12-12. Este modelo no usa caché de prompts.
        var currency = CurrencyCode.Create(AssistantContractPolicy.BillingCurrency).Value;
        var input = new Money(1.25m, currency);
        var output = new Money(5m, currency);
        var model = AssistantModelPrice.Create(provider, modelId, "GPT-4o Mini Transcribe", input, output);
        model.Update(provider, modelId, model.DisplayName, input, output, true);
        model.SetTechnical(AssistantModelTechnical.Create(text: false, tools: false, images: false, pdf: false, adaptive: false,
            low: true, medium: false, high: false, maxInput: 16_000, maxOutput: 2_000, input, input, input,
            threshold: null, longInput: null, longOutput: null, longCache5Minutes: null, longCache1Hour: null, longCacheRead: null));
        context.Add(model);
        events.Add(SecurityEvent.ForPlatformSettings(AuditActorKind.System, Guid.Empty,
            "Initial speech model reference seed", clock.GetUtcNow().UtcDateTime));
    }
}
