using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Infrastructure.BackgroundJobs;
using ArquitecturaBaseMultitenant.Infrastructure.Queues;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp;

/// <summary>
/// Recuperación al iniciar la copia (ADR 0080). Incluye reservas futuras sin aviso. Cada turno
/// conserva el alcance y la fecha de sus ítems y solo se encola si no existe uno vigente.
/// </summary>
internal sealed class WhatsAppTurnRescueJob(
    IServiceScopeFactory scopes,
    TenantJobRunner tenants) : ILocalDispatchRecovery
{
    public async Task RecoverAsync(CancellationToken ct)
    {
        await RescueAsync(WhatsAppTurnItemKind.AssistantBurst,
            (provider, token) => provider.GetRequiredService<IWhatsAppAssistantTurnService>().ResumeTurnAsync(token), ct);
        await RescueAsync(WhatsAppTurnItemKind.Transcription,
            (provider, token) => provider.GetRequiredService<IWhatsAppChatAudioService>().ResumeTurnAsync(token), ct);
        await RescueAsync(WhatsAppTurnItemKind.NoticeCopy,
            (provider, token) => provider.GetRequiredService<IWhatsAppFormActionMirrorService>().ResumeTurnAsync(token), ct);
    }

    private async Task RescueAsync(WhatsAppTurnItemKind kind, Func<IServiceProvider, CancellationToken, Task<Result>> resume,
        CancellationToken ct)
    {
        IReadOnlyList<Guid> due;
        await using (var listing = scopes.CreateAsyncScope())
        {
            due = await listing.ServiceProvider.GetRequiredService<IWhatsAppTurnReader>()
                .ListOrganizationsWithDueItemsAsync(kind, DateTimeOffset.MaxValue.UtcDateTime, ct);
        }

        foreach (var id in due) await tenants.RunForTenantAsync(id, resume, ct);
    }
}
