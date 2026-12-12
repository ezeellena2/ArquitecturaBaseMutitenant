using ArquitecturaBaseMultitenant.Domain.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TenantEntity = ArquitecturaBaseMultitenant.Domain.Tenancy.Tenant;

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Configurations;

internal static class ConversationTopicMapping
{
    internal static void ConfigureTopic<TTopic>(EntityTypeBuilder<TTopic> builder, string table) where TTopic : ConversationTopic
    {
        builder.HasBaseType((Type?)null);
        builder.ToTable(table, Schemas.Tenant);
        builder.HasKey(topic => new { topic.TenantId, topic.Id });
        builder.HasOne<TenantEntity>().WithMany().HasForeignKey(topic => topic.TenantId).OnDelete(DeleteBehavior.Restrict);
        builder.Property(topic => topic.Version).IsRowVersion();
        builder.Property(topic => topic.CreatedAtUtc).HasDefaultValueSql("now()");
        builder.Property(topic => topic.Topic).HasMaxLength(TextLimits.OrganizationName);
        builder.Property(topic => topic.TopicKey).HasMaxLength(TextLimits.OrganizationName);
        builder.Property(topic => topic.Description).HasMaxLength(TextLimits.Description);
        builder.Property(topic => topic.DismissedBySort).HasMaxLength(TextLimits.PersonDisplayName);
        builder.HasIndex(topic => new { topic.TenantId, topic.TopicKey }).IsUnique();
        builder.HasIndex(topic => new { topic.TenantId, topic.Topic, topic.Id });
        builder.HasIndex(topic => new { topic.TenantId, topic.Description, topic.Id });
        builder.HasIndex(topic => new { topic.TenantId, topic.Questions, topic.Id });
        builder.HasIndex(topic => new { topic.TenantId, topic.People, topic.Id });
        builder.HasIndex(topic => new { topic.TenantId, topic.LastAtUtc, topic.Id });
        builder.HasIndex(topic => new { topic.TenantId, topic.State, topic.Id });
        builder.HasIndex(topic => new { topic.TenantId, topic.DismissedBySort, topic.Id });
        builder.HasIndex(topic => new { topic.TenantId, topic.DismissedAtUtc, topic.Id });
        builder.HasIndex(topic => new { topic.TenantId, topic.ReviewedByUserId, topic.Id }).HasFilter("\"ReviewedByUserId\" IS NOT NULL");
        builder.HasIndex(topic => new { topic.TenantId, topic.DismissedByUserId, topic.Id }).HasFilter("\"DismissedByUserId\" IS NOT NULL");
    }

    internal static void ConfigureReporter<TTopic, TReporter>(EntityTypeBuilder<TReporter> builder, string table)
        where TTopic : ConversationTopic where TReporter : ConversationTopicReporter
    {
        builder.HasBaseType((Type?)null);
        builder.ToTable(table, Schemas.Tenant);
        builder.HasKey(reporter => new { reporter.TenantId, reporter.TopicId, reporter.Digest });
        builder.Property(reporter => reporter.Digest).HasMaxLength(ConversationTopicReporter.DigestLength);
        builder.HasOne<TTopic>().WithMany().HasForeignKey(reporter => new { reporter.TenantId, reporter.TopicId })
            .OnDelete(DeleteBehavior.Cascade);
    }
}
