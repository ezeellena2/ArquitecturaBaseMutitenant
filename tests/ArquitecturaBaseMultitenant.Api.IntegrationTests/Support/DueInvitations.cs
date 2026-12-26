using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Invitations;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;

/// <summary>
/// Lo que hace la cola a la hora en que vence una invitación, para una prueba que la vence cambiando su fecha en la base: consume el aviso
/// de cada organización con algo vencido sin registrar.
/// </summary>
internal static class DueInvitations
{
    internal static async Task RecordAsync(IServiceProvider services, CancellationToken ct)
    {
        var nowUtc = services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
        IReadOnlyList<Guid> organizations;
        await using (var discovery = services.CreateAsyncScope())
            organizations = await discovery.ServiceProvider.GetRequiredService<IInvitationRetentionRepository>()
                .ListOrganizationIdsWithUnrecordedExpiriesAsync(nowUtc, ct);
        foreach (var organizationId in organizations)
        {
            await using var scope = services.CreateAsyncScope();
            using var tenant = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(organizationId);
            var recorded = await scope.ServiceProvider.GetRequiredService<IQueuedMessageConsumer<CheckInvitationExpiries>>()
                .ConsumeAsync(new CheckInvitationExpiries(organizationId, nowUtc), ct);
            Assert.True(recorded.IsSuccess);
        }
    }
}
