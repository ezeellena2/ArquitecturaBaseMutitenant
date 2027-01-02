using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Capabilities;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Application.Services.OrganizationUsers;

/// <summary>Registra los usuarios de la organización (miembros, invitaciones y roles), con su fuente de «Para resolver» y sus acciones (ADR 0068).</summary>
internal static class OrganizationUsersRegistration
{
    internal static IServiceCollection AddOrganizationUsers(this IServiceCollection services)
    {
        services.AddScoped<IReadCapabilitySource, OrganizationUserReadSource>();
        services.AddScoped<IAssistantScreenSource, OrganizationUserScreenSource>();
        services.AddScoped<IPendingItemSource, OrganizationUserPendingItems>();
        services.AddScoped<MemberActionResolver>();
        services.AddScoped<MemberActionPolicy>();
        services.AddScoped<IAssistantActionSource, OrganizationUserActionSource>();
        services.AddScoped<IAssistantActionSource, OrganizationUserAccessActionSource>();
        services.AddScoped<IOrganizationUserService, OrganizationUserService>();
        services.AddScoped<OrganizationUserAssignmentWriter>();
        services.AddScoped<OrganizationUserAdministratorGuard>();
        services.AddScoped<OrganizationUserAccessRemover>();
        services.AddScoped<OrganizationUserInvitationWriter>();
        services.AddScoped<OrganizationMembershipEndNoticeBuilder>();
        services.AddScoped<OrganizationAvailableLoginMethodsResolver>();
        services.AddScoped<OrganizationMembershipEndNotifier>();
        services.AddScoped<OrganizationUserEditor>();
        services.AddScoped<OrganizationUserStatusEditor>();
        services.AddScoped<OrganizationUserRemover>();
        return services;
    }
}
