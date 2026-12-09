using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Integrations;
using ArquitecturaBaseMultitenant.Domain.Invitations;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TenantEntity = ArquitecturaBaseMultitenant.Domain.Tenancy.Tenant;

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Configurations.Tenant;

/// <summary>Invitación privada con vínculo al miembro de la misma organización y unicidad del destino pendiente.</summary>
internal sealed class InvitationConfiguration : IEntityTypeConfiguration<Invitation>
{
    public void Configure(EntityTypeBuilder<Invitation> builder)
    {
        builder.ToTable("Invitations", Schemas.Tenant);
        builder.HasKey(invitation => new { invitation.TenantId, invitation.Id });
        builder.Property(invitation => invitation.Status).HasConversion<string>().HasMaxLength(TextLimits.ShortName);
        builder.Property(invitation => invitation.Channel).HasMaxLength(TextLimits.ShortName);
        builder.Property(invitation => invitation.TokenHash).HasMaxLength(TextLimits.Description);
        builder.Property(invitation => invitation.BootstrapNonceHash).HasMaxLength(TextLimits.Description);
        builder.HasIndex(invitation => new { invitation.TenantId, invitation.Destination }).IsUnique()
            .HasFilter("\"Status\" = 'Pending'");
        builder.HasIndex(invitation => new { invitation.TenantId, invitation.TokenHash }).IsUnique();
        // ADR 0062: la retención recorre las cerradas de cada organización por la fecha en que se mandaron.
        builder.HasIndex(invitation => new { invitation.TenantId, invitation.IssuedAtUtc, invitation.Id })
            .HasDatabaseName("IX_Invitations_Closed").HasFilter("\"Status\" <> 'Pending'");
        // KAN-456: descubrimiento global de vencimientos sin registrar y de cerradas elegibles para retención; CONCURRENTLY en migración.
        builder.HasIndex(invitation => new { invitation.ExpiresAtUtc, invitation.TenantId, invitation.Id })
            .HasDatabaseName("IX_Invitations_UnrecordedExpiry")
            .HasFilter("\"ExpiryRecordedAtUtc\" IS NULL AND \"Status\" IN ('Pending', 'Revoked')");
        builder.HasIndex(invitation => new { invitation.IssuedAtUtc, invitation.TenantId, invitation.Id })
            .HasDatabaseName("IX_Invitations_ClosedDiscovery").HasFilter("\"Status\" <> 'Pending'");
        builder.HasIndex(invitation => new { invitation.TenantId, invitation.MemberId });
        builder.HasIndex(invitation => new
            {
                invitation.TenantId,
                invitation.MemberId,
                invitation.Destination,
                invitation.IssuedAtUtc,
                invitation.Id,
            })
            .HasDatabaseName("IX_Invitations_MemberDestinationHistory");
        builder.HasOne<Member>().WithMany()
            .HasForeignKey(invitation => new { invitation.TenantId, invitation.MemberId }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<TenantEntity>().WithMany()
            .HasForeignKey(invitation => invitation.TenantId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<ApplicationUser>().WithMany()
            .HasForeignKey(invitation => invitation.InviterUserId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<IntegrationCredential>().WithMany()
            .HasForeignKey(invitation => new { invitation.TenantId, invitation.InviterIntegrationCredentialId })
            .HasConstraintName("FK_Invitations_IntegrationCredential").OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(invitation => new { invitation.TenantId, invitation.InviterIntegrationCredentialId })
            .HasDatabaseName("IX_Invitations_IntegrationIssuer").HasFilter("\"InviterIntegrationCredentialId\" IS NOT NULL");
        builder.HasOne<ApplicationUser>().WithMany()
            .HasForeignKey(invitation => invitation.AcceptedByUserId).OnDelete(DeleteBehavior.Restrict);
    }
}
