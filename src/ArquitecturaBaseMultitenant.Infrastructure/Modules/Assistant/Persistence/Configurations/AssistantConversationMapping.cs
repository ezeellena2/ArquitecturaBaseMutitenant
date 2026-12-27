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
    /// <summary>
    /// Lo que un turno deja con el mensaje en la organización (la propuesta o el reporte): su tabla privada, su clave con la
    /// organización, el borrado en cascada con su mensaje y uno por mensaje.
    /// </summary>
    internal static void ConfigureMessageItem<T>(EntityTypeBuilder<T> builder, string table) where T : Entity, IAssistantMessageItem
    {
        builder.ToTable(table, ArquitecturaBaseMultitenant.Infrastructure.Persistence.Schemas.Tenant);
        builder.HasKey(value => new { value.TenantId, value.Id });
        builder.HasOne<ArquitecturaBaseMultitenant.Domain.Tenancy.Tenant>().WithMany().HasForeignKey(value => value.TenantId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<AssistantMessage>().WithMany().HasForeignKey(value => new { value.TenantId, value.ConversationId, value.MessageId })
            .HasPrincipalKey(value => new { value.TenantId, value.ConversationId, value.Id }).OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(value => new { value.TenantId, value.ConversationId, value.MessageId }).IsUnique();
    }

    internal static void ConfigureMessage<T>(EntityTypeBuilder<T> builder) where T : AssistantMessageBase
    {
        builder.Property(value => value.Role).HasMaxLength(TextLimits.ShortName).IsRequired();
        builder.Property(value => value.Status).HasConversion<string>().HasMaxLength(TextLimits.ShortName).IsRequired();
        builder.Property(value => value.Text).HasMaxLength(TextLimits.LegalDocument);
        builder.Property(value => value.ToolKey).HasMaxLength(TextLimits.ShortName);
        builder.Property(value => value.ToolState).HasConversion<string>().HasMaxLength(TextLimits.ShortName);
        builder.Property(value => value.LinksJson).HasColumnType("jsonb");
        builder.Property(value => value.ContextJson).HasColumnType("jsonb");
        builder.Property(value => value.SubjectUserIds).HasColumnType("uuid[]");
        builder.Property(value => value.SubjectMemberIds).HasColumnType("uuid[]");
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
