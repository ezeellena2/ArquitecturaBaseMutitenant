using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Idempotency;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Legal;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Application.Services.Idempotency;

internal static class IdempotencyRegistration
{
    public static IServiceCollection AddDurableIdempotency(this IServiceCollection services)
    {
        services.AddScoped<IDurableIdempotencyService, DurableIdempotencyService>();
        services.AddScoped<IDurableIdempotencyWriter, DurableIdempotencyWriter>();
        services.AddScoped<IAccountDeletionParticipant, DurableIdempotencyDeletionParticipant>();
        services.AddScoped<IDurableIdempotencyContributor, ActionRoleReplayContributor>();
        services.AddScoped<IDurableIdempotencyContributor, ActionInvitationReplayContributor>();
        services.AddScoped<IDurableIdempotencyContributor, ActionMemberRemovalReplayContributor>();
        services.AddScoped<IDurableIdempotencyContributor, ActionMemberStatusReplayContributor>();
        services.AddScoped<IDurableIdempotencyContributor, ActionModuleRequestReplayContributor>();
        return services;
    }
}
