using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Forms.Persistence.Configurations;

internal sealed class FormActionRecipientConfiguration : IEntityTypeConfiguration<FormActionRecipient>
{
    public void Configure(EntityTypeBuilder<FormActionRecipient> builder)
    {
        builder.ToTable("FormActionRecipients", Schemas.Tenant);
        builder.HasKey(row => new { row.TenantId, row.Id });
        builder.HasOne<FormActionExecution>().WithMany().HasForeignKey(row => new { row.TenantId, row.ExecutionId })
            .OnDelete(DeleteBehavior.Restrict);
        builder.Property(row => row.Kind).HasConversion<string>().HasMaxLength(TextLimits.ShortName).IsRequired();
        builder.Property(row => row.Channel).HasConversion<string>().HasMaxLength(TextLimits.ShortName).IsRequired();
        builder.Property(row => row.State).HasConversion<string>().HasMaxLength(TextLimits.ShortName).IsRequired();
        builder.Property(row => row.FailureCode).HasMaxLength(TextLimits.ShortName);
        builder.HasIndex(row => new { row.TenantId, row.ExecutionId, row.UserId }).IsUnique().HasFilter("\"UserId\" IS NOT NULL");
        builder.HasIndex(row => new { row.TenantId, row.ExecutionId, row.ContactId }).IsUnique().HasFilter("\"ContactId\" IS NOT NULL");
        // Los destinatarios de una ejecución: los únicos de arriba piden UserId o ContactId, y buscar por ejecución no los usa (KAN-852).
        builder.HasIndex(row => new { row.TenantId, row.ExecutionId });
        builder.HasIndex(row => new { row.TenantId, row.UserId }).HasFilter("\"UserId\" IS NOT NULL");
        builder.HasIndex(row => new { row.TenantId, row.OutboxMessageId }).HasFilter("\"OutboxMessageId\" IS NOT NULL");
        builder.HasIndex(row => new { row.TenantId, row.LocationAccountId }).HasFilter("\"LocationAccountId\" IS NOT NULL");
        // El rescate parte de los destinatarios sin resolver, no de todas las acciones terminadas (KAN-702).
        builder.HasIndex(row => new { row.TenantId, row.ExecutionId }, "IX_FormActionRecipients_Unresolved")
            .HasFilter($"\"State\" = '{nameof(FormActionRecipientState.Failed)}' OR (\"State\" = '{nameof(FormActionRecipientState.Unconfirmed)}' AND \"FailureCode\" IS DISTINCT FROM '{FormActionRecipient.ReviewedFailureCode}')");
    }
}
