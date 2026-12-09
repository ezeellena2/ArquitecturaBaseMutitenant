using ArquitecturaBaseMultitenant.Domain.Integrations;
using ArquitecturaBaseMultitenant.Domain.Invitations;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Integrations.Persistence;

internal sealed class IntegrationsModelContributor : IPersistenceModelContributor
{
    public string ConfigurationNamespace => typeof(Configurations.IntegrationCredentialConfiguration).Namespace!;

    public IReadOnlyDictionary<Type, string> GlobalEntities { get; } =
        new Dictionary<Type, string> { [typeof(IntegrationCredentialSecret)] = Schemas.Identity };

    public void Configure(ModelBuilder builder)
    {
        builder.ApplyConfigurationsFromAssembly(GetType().Assembly, type => type.Namespace == ConfigurationNamespace);

        // InvitationConfiguration mapea la entidad del núcleo. El módulo aporta solo el vínculo al emisor.
        var invitations = builder.Entity<Invitation>();
        invitations.HasOne<IntegrationCredential>().WithMany()
            .HasForeignKey(invitation => new { invitation.TenantId, invitation.InviterIntegrationCredentialId })
            .HasConstraintName("FK_Invitations_IntegrationCredential").OnDelete(DeleteBehavior.Restrict);
        invitations.HasIndex(invitation => new { invitation.TenantId, invitation.InviterIntegrationCredentialId })
            .HasDatabaseName("IX_Invitations_IntegrationIssuer").HasFilter("\"InviterIntegrationCredentialId\" IS NOT NULL");
    }
}
