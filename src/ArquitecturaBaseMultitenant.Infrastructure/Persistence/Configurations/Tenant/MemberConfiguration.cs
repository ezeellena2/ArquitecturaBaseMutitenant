using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Infrastructure.Identity;
using TenantEntity = ArquitecturaBaseMultitenant.Domain.Tenancy.Tenant;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Configurations.Tenant;

/// <summary>Mapea la membresía privada de una cuenta en una organización. La combinación de tenant y usuario es única para evitar perfiles duplicados.</summary>
internal sealed class MemberConfiguration : IEntityTypeConfiguration<Member>
{
    public void Configure(EntityTypeBuilder<Member> builder)
    {
        // Una membresía abierta tiene período y una que terminó o no se aceptó no lo tiene. Sin él no se guarda ninguna novedad.
        builder.ToTable("Members", Schemas.Tenant, table => table.HasCheckConstraint("CK_Members_OpenPeriod",
            "(\"Status\" IN ('Active', 'Inactive')) = (\"PeriodId\" IS NOT NULL)"));
        builder.HasIndex(member => new { member.TenantId, member.PeriodId })
            .IsUnique().HasFilter("\"PeriodId\" IS NOT NULL");
        builder.HasKey(member => new { member.TenantId, member.Id });
        builder.Property(member => member.Status).HasConversion<string>().HasMaxLength(TextLimits.ShortName);
        builder.Property(member => member.RemovalReason).HasConversion<string>().HasMaxLength(TextLimits.ShortName);
        builder.Property(member => member.InvitedContact).HasMaxLength(TextLimits.MaskedContact);
        builder.HasIndex(member => new { member.TenantId, member.UserId }).IsUnique();
        // El orden por fecha de alta de Usuarios (OrganizationUserReader).
        builder.HasIndex(member => new { member.TenantId, member.CreatedAtUtc, member.Id });
        builder.HasOne<TenantEntity>().WithMany()
            .HasForeignKey(member => member.TenantId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<ApplicationUser>().WithMany()
            .HasForeignKey(member => member.UserId).OnDelete(DeleteBehavior.Restrict);
    }
}
