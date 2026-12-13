using ArquitecturaBaseMultitenant.Application.Models.Quotas;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp.Persistence;

internal sealed class WhatsAppAssistantActionConfiguration : IEntityTypeConfiguration<WhatsAppAssistantAction>
{
    public void Configure(EntityTypeBuilder<WhatsAppAssistantAction> builder)
    {
        builder.ToTable("WhatsAppAssistantActions", Schemas.Tenant);
        builder.HasKey(action => new { action.TenantId, action.Id });
        builder.HasOne<WhatsAppChat>().WithMany().HasForeignKey(action => new { action.TenantId, Id = action.ChatId })
            .OnDelete(DeleteBehavior.Cascade);
        builder.Property(action => action.Kind).HasMaxLength(TextLimits.ShortName);
        builder.Property(action => action.State).HasConversion<string>().HasMaxLength(TextLimits.ShortName);
        builder.Property(action => action.Details).HasColumnName("Why").HasConversion(WhatsAppChatContentConverter.Organization);
        builder.Property(action => action.Proposal).HasConversion(WhatsAppChatContentConverter.Organization);
        builder.Property(action => action.QuotaWindowKey).HasMaxLength(WindowQuotaKey.WindowKeyMaxLength);
        builder.Property(action => action.QuotaSubjectHash).HasMaxLength(WindowQuotaKey.SubjectHashLength);
        builder.HasIndex(action => new { action.TenantId, action.ChatId, action.TurnId, action.Position }).IsUnique();
        builder.HasIndex(action => new { action.TenantId, action.OutboxMessageId }).IsUnique().HasFilter("\"OutboxMessageId\" IS NOT NULL");
        builder.HasIndex(action => new { action.TenantId, action.MessageId }).IsUnique().HasFilter("\"MessageId\" IS NOT NULL");
        builder.HasIndex(action => new { action.TenantId, action.ChatId, action.DecidedAtUtc, action.Id });
        builder.HasIndex(action => new { action.TenantId, action.ChatId, action.DecidedAtUtc, action.Id },
                "IX_WhatsAppAssistantActions_LatestProposal")
            .HasFilter("\"ProposalId\" IS NOT NULL");
        builder.HasIndex(action => new { action.TenantId, action.DecidedAtUtc, action.Id })
            .HasFilter("\"Why\" IS NOT NULL");
        builder.HasIndex(action => new { action.TenantId, action.ChatId, action.DefinitionId, action.DeclinedAtUtc })
            .HasFilter("\"DeclinedAtUtc\" IS NOT NULL");
    }
}
