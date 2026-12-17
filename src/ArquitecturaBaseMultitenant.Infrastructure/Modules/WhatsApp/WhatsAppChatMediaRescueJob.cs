using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Infrastructure.BackgroundJobs;
using ArquitecturaBaseMultitenant.Infrastructure.Queues;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp;

/// <summary>
/// Recuperación al iniciar la copia (ADR 0080). Incluye reservas futuras sin aviso. Cada turno
/// conserva el alcance y la fecha de sus ítems y solo se encola si no existe uno vigente.
/// </summary>
internal sealed class WhatsAppChatMediaRescueJob(
    IServiceScopeFactory scopes,
    TenantJobRunner tenants) : ILocalDispatchRecovery
{
    public async Task RecoverAsync(CancellationToken ct)
    {
        WhatsAppDueChatMediaTargetsRow due;
        await using (var listing = scopes.CreateAsyncScope())
        {
            due = await listing.ServiceProvider.GetRequiredService<IWhatsAppChatFileReader>()
                .FindDueChatMediaTargetsAsync(DateTimeOffset.MaxValue.UtcDateTime, ct);
        }

        static Task ResumeAsync(IServiceProvider provider, CancellationToken token) =>
            provider.GetRequiredService<IWhatsAppChatFileService>().ResumeTurnAsync(token);

        foreach (var id in due.OrganizationIds) await tenants.RunForTenantAsync(id, ResumeAsync, ct);

        if (due.PlatformDue)
        {
            await using var platform = scopes.CreateAsyncScope();
            await platform.ServiceProvider.GetRequiredService<IWhatsAppChatFileService>().ResumeTurnAsync(ct);
        }
    }
}
