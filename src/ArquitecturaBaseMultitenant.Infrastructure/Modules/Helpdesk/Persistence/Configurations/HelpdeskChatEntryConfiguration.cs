using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Helpdesk.Persistence.Configurations;

/// <summary>Un solo sobre vigente por conversación. La orientación sin identidad no lo reemplaza.</summary>
internal sealed class HelpdeskChatEntryConfiguration : IEntityTypeConfiguration<HelpdeskChatEntry>
{
    public void Configure(EntityTypeBuilder<HelpdeskChatEntry> builder)
    {
        builder.ToTable("HelpdeskChatDrafts", Schemas.Platform);
        builder.HasKey(row => row.Id);
        builder.Property(row => row.Id).ValueGeneratedNever();
        builder.Property(row => row.ProtectedDraft).HasColumnType("text");
        builder.HasIndex(row => row.ChatId).IsUnique().HasFilter("\"ProtectedDraft\" IS NOT NULL");
        builder.HasIndex(row => row.UserId);
        builder.HasIndex(row => new { row.ExpiresAtUtc, row.Id });
    }
}
