using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using FormsUniqueKeys = ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence.UniqueKeys;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Forms.Persistence.Configurations;

/// <summary>
/// Los valores de los datos de una persona en la organización (E16, §Datos): privados y con RLS, una fila por miembro
/// (<c>UniqueKeys.FormPersonDataMember</c>: dos primeros guardados a la vez son una edición simultánea), con FK compuesta a
/// <c>Members</c> que los borra con la membresía. Los valores van en jsonb, por la identidad de cada dato, con <c>{}</c> por defecto
/// en la base y un GIN <c>jsonb_path_ops</c> para encontrar con <c>@&gt;</c> a las personas que tienen un valor.
/// </summary>
internal sealed class FormPersonDataValuesConfiguration : IEntityTypeConfiguration<FormPersonDataValues>
{
    public void Configure(EntityTypeBuilder<FormPersonDataValues> builder)
    {
        builder.ToTable("FormPersonDataValues", Schemas.Tenant);
        builder.HasKey(values => new { values.TenantId, values.Id });
        builder.HasOne<Domain.Tenancy.Tenant>().WithMany().HasForeignKey(values => values.TenantId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Member>().WithMany().HasForeignKey(values => new { values.TenantId, values.MemberId })
            .OnDelete(DeleteBehavior.Cascade);
        builder.Property(values => values.Values).HasColumnType("jsonb").HasDefaultValueSql("'{}'::jsonb").IsRequired();
        builder.HasIndex(values => new { values.TenantId, values.MemberId }).IsUnique()
            .HasDatabaseName(FormsUniqueKeys.FormPersonDataMember);
        builder.HasIndex(values => values.Values).HasMethod("gin").HasOperators("jsonb_path_ops");
    }
}
