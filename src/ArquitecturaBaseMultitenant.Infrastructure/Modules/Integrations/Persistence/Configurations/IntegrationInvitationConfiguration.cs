using ArquitecturaBaseMultitenant.Domain.Integrations;
using ArquitecturaBaseMultitenant.Domain.Invitations;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Integrations.Persistence.Configurations;

internal sealed class IntegrationInvitationConfiguration : IEntityTypeConfiguration<Invitation>
{
    public void Configure(EntityTypeBuilder<Invitation> builder)
    {
        builder.HasOne<IntegrationCredential>().WithMany()
            .HasForeignKey(invitation => new { invitation.TenantId, invitation.InviterIntegrationCredentialId })
            .HasConstraintName("FK_Invitations_IntegrationCredential").OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(invitation => new { invitation.TenantId, invitation.InviterIntegrationCredentialId })
            .HasDatabaseName("IX_Invitations_IntegrationIssuer").HasFilter("\"InviterIntegrationCredentialId\" IS NOT NULL");
    }
}
