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
        builder.HasBaseType((Type?)null);
        builder.ToTable(table, ArquitecturaBaseMultitenant.Infrastructure.Persistence.Schemas.Tenant);
        builder.HasKey(value => new { value.TenantId, value.Id });
        builder.HasOne<ArquitecturaBaseMultitenant.Domain.Tenancy.Tenant>().WithMany().HasForeignKey(value => value.TenantId).OnDelete(DeleteBehavior.Restrict);
        // Por nombre y no por la interfaz: con las columnas en una base común, EF las ataba a la interfaz y, al volver a nombrarlas
        // desde la clase, las recreaba y el índice perdía la unicidad.
        string[] message = [nameof(IAssistantMessageItem.TenantId), nameof(IAssistantMessageItem.ConversationId), nameof(IAssistantMessageItem.MessageId)];
        builder.HasOne<AssistantMessage>().WithMany().HasForeignKey(message)
            .HasPrincipalKey(value => new { value.TenantId, value.ConversationId, value.Id }).OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(message).IsUnique();
    }

    /// <summary>Lo mismo para un operador: la tabla en Plataforma, sin organización, con el borrado en cascada y uno por mensaje.</summary>
    internal static void ConfigurePlatformMessageItem<T>(EntityTypeBuilder<T> builder, string table,
        System.Linq.Expressions.Expression<Func<T, object?>> message) where T : Entity
    {
        builder.HasBaseType((Type?)null);
        builder.ToTable(table, ArquitecturaBaseMultitenant.Infrastructure.Persistence.Schemas.Platform);
        builder.HasKey(value => value.Id);
        builder.HasOne<PlatformAssistantMessage>().WithMany().HasForeignKey(message)
            .HasPrincipalKey(value => new { value.ConversationId, value.Id }).OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(message).IsUnique();
    }

    /// <summary>Las columnas de una propuesta, iguales en la organización y en Plataforma.</summary>
    internal static void ConfigureProposal<T>(EntityTypeBuilder<T> builder) where T : AssistantProposalBase
    {
        builder.Property(value => value.Kind).HasMaxLength(TextLimits.ShortName).IsRequired();
        builder.Property(value => value.ActionId).HasMaxLength(AssistantProposalBase.ActionIdLength);
        builder.Property(value => value.Values).HasColumnType("jsonb").IsRequired();
        builder.Property(value => value.SealedJson).HasColumnType("jsonb");
        builder.Property(value => value.BaseVersion).HasConversion<long?>().HasColumnType("bigint");
        builder.Property(value => value.State).HasConversion<string>().HasMaxLength(TextLimits.ShortName).IsRequired();
        builder.Property(value => value.AttemptKeys).HasColumnType("jsonb").IsRequired();
        builder.Property(value => value.AppliedLocation).HasMaxLength(AssistantProposalBase.AppliedLocationLength);
        builder.Ignore(value => value.ActionKey);
    }

    /// <summary>Las columnas de un reporte, iguales en la organización y en Plataforma.</summary>
    internal static void ConfigureReport<T>(EntityTypeBuilder<T> builder) where T : AssistantReportBase
    {
        builder.Property(value => value.Dataset).HasMaxLength(AssistantReportBase.DatasetLength).IsRequired();
        builder.Property(value => value.Query).HasColumnType("jsonb").IsRequired();
        builder.Property(value => value.SubjectUserIds).HasColumnType("uuid[]").IsRequired();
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
