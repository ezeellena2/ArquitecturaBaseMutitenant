using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Forms.Persistence.Configurations;

internal sealed class FormApprovalTaskConfiguration : IEntityTypeConfiguration<FormApprovalTask>
{
    public void Configure(EntityTypeBuilder<FormApprovalTask> builder)
    {
        builder.ToTable("FormApprovalTasks", Schemas.Tenant);
        builder.HasKey(task => new { task.TenantId, task.Id });
        builder.HasOne<FormDefinition>().WithMany().HasForeignKey(task => new { task.TenantId, task.DefinitionId })
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<FormRecord>().WithMany().HasForeignKey(task => new { task.TenantId, task.RecordId })
            .OnDelete(DeleteBehavior.Restrict);
        builder.Property(task => task.State).HasConversion<string>().HasMaxLength(TextLimits.ShortName).IsRequired();
        builder.Property(task => task.Reason).HasMaxLength(FormApprovalTask.MaxReasonLength);
        builder.HasIndex(task => new { task.TenantId, task.RecordId }, "IX_FormApprovalTasks_OpenRecord")
            .IsUnique().HasFilter($"\"State\" = '{nameof(FormApprovalState.Open)}'");
        builder.HasIndex(task => new { task.TenantId, task.DefinitionId, task.RoleId, task.RequestedAtUtc, task.Id });
    }
}
