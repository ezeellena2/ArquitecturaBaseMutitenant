using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Forms.Persistence.Configurations;

internal sealed class FormActionExecutionConfiguration : IEntityTypeConfiguration<FormActionExecution>
{
    public void Configure(EntityTypeBuilder<FormActionExecution> builder)
    {
        builder.ToTable("FormActionExecutions", Schemas.Tenant);
        builder.HasKey(row => new { row.TenantId, row.Id });
        builder.HasOne<FormRecord>().WithMany().HasForeignKey(row => new { row.TenantId, row.RecordId })
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<FormRuleSet>().WithMany()
            .HasForeignKey(row => new { row.TenantId, row.DefinitionId, row.RuleSetId })
            .HasPrincipalKey(ruleSet => new { ruleSet.TenantId, ruleSet.DefinitionId, ruleSet.Id })
            .OnDelete(DeleteBehavior.Restrict);
        builder.Property(row => row.Event).HasConversion<string>().HasMaxLength(TextLimits.ShortName).IsRequired();
        builder.Property(row => row.State).HasConversion<string>().HasMaxLength(TextLimits.ShortName).IsRequired();
        builder.Property(row => row.Kind).HasConversion<short>().IsRequired();
        builder.Property(row => row.LastRequestKind).HasConversion<string>().HasMaxLength(TextLimits.ShortName);
        builder.Property(row => row.TraceParent).HasMaxLength(TextLimits.ShortName);
        builder.Property(row => row.FailureCode).HasMaxLength(TextLimits.ShortName);
        builder.HasIndex(row => new { row.TenantId, row.RecordId, row.Event, row.RuleId, row.ActionId }).IsUnique();
        builder.HasIndex(row => new { row.TenantId, row.RecordId, row.Event, row.RuleId, row.Position });
        builder.HasIndex(row => new { row.TenantId, row.DefinitionId, row.RecordId });
        builder.HasIndex(row => new { row.TenantId, row.CreatedAtUtc, row.Id })
            .HasFilter($"\"State\" IN ('{nameof(FormActionExecutionState.Pending)}', '{nameof(FormActionExecutionState.InProgress)}')");
        // ADR 0080 (KAN-700): lo que el turno de cada organización tiene pendiente, para su reclamo y el descubrimiento del
        // rescate; CONCURRENTLY en migración. La base pone NextAttemptAtUtc en now() si la fila la escribe la versión anterior,
        // pero el default queda fuera del modelo: esta versión siempre escribe la columna.
        builder.HasIndex(row => new { row.TenantId, row.NextAttemptAtUtc }, DueWorkIndex).HasFilter(DueWorkFilter);
        // El rescate busca las detenidas sin avisar sin pasar por las terminadas (KAN-702).
        builder.HasIndex(row => new { row.TenantId, row.CreatedAtUtc, row.Id }, "IX_FormActionExecutions_StallPending")
            .HasFilter($"\"StallNoticedAtUtc\" IS NULL AND \"State\" IN ('{nameof(FormActionExecutionState.Failed)}', '{nameof(FormActionExecutionState.Uncertain)}')");
    }

    internal const string DueWorkIndex = "IX_FormActionExecutions_DueWork";

    internal const string DueWorkFilter = "\"NextAttemptAtUtc\" IS NOT NULL";
}
