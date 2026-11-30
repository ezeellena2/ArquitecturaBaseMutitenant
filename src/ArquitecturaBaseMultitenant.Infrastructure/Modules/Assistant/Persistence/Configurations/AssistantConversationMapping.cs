using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Domain.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Assistant.Persistence.Configurations;

/// <summary>
/// Lo común de los mensajes y de las operaciones durables de la organización y de Plataforma. Cada configuración conserva su
/// tabla, su esquema, su clave, sus relaciones y los índices que llevan la organización o el acceso.
/// </summary>
internal static class AssistantConversationMapping
{
    internal static void ConfigureMessage<T>(EntityTypeBuilder<T> builder) where T : AssistantMessageBase
    {
        builder.Property(value => value.Role).HasMaxLength(TextLimits.ShortName).IsRequired();
        builder.Property(value => value.Status).HasConversion<string>().HasMaxLength(TextLimits.ShortName).IsRequired();
        builder.Property(value => value.Text).HasMaxLength(TextLimits.LegalDocument);
        builder.Property(value => value.ToolKey).HasMaxLength(TextLimits.ShortName);
        builder.Property(value => value.ToolState).HasConversion<string>().HasMaxLength(TextLimits.ShortName);
        builder.Property(value => value.LinksJson).HasColumnType("jsonb");
        builder.Property(value => value.SubjectUserIds).HasColumnType("uuid[]");
        builder.Property(value => value.SubjectLabelsJson).HasColumnType("jsonb");
        builder.HasIndex(value => value.SubjectUserIds).HasMethod("gin");
    }

    internal static void ConfigureDurableOperation<T>(EntityTypeBuilder<T> builder) where T : AssistantDurableOperationBase
    {
        builder.Property(value => value.Kind).HasMaxLength(TextLimits.ShortName);
        builder.Property(value => value.QuickKey).HasMaxLength(TextLimits.ShortName);
        builder.Property(value => value.SnapshotJson).HasColumnType("jsonb");
        builder.Property(value => value.OriginalSnapshotVersion).HasConversion<long?>().HasColumnType("bigint");
        builder.Property(value => value.SubjectUserIds).HasColumnType("uuid[]");
        builder.HasIndex(value => value.SubjectUserIds).HasMethod("gin");
    }
}
