using System.Reflection;
using ArquitecturaBaseMultitenant.Domain.Common;

namespace ArquitecturaBaseMultitenant.ArchitectureTests;

/// <summary>
/// ADR 0076, ADR 0077 §5 y <c>docs/rules/trabajos-de-fondo.md</c> (KAN-459): prohíbe crear nuevas tablas o entidades de
/// trabajo/sondeo caseras (<c>*Work</c>) o agregar columnas de lease y próximo intento/chequeo fuera de la lista histórica
/// congelada. Todo trabajo nuevo va por RabbitMQ (<c>IQueuedMessage</c>) o Hangfire (<c>IScheduledJob</c>).
/// </summary>
public sealed class CustomWorkTableTests
{
    // Inventario histórico cerrado previo a KAN-459 (techo: puede achicarse al retirar un módulo o tabla, nunca crecer).
    private static readonly HashSet<string> FrozenHistoricalWorkTypes = new(StringComparer.Ordinal)
    {
        "ArquitecturaBaseMultitenant.Domain.Assistant.AssistantTurnBase",
        "ArquitecturaBaseMultitenant.Domain.Assistant.AssistantTurnWork",
        "ArquitecturaBaseMultitenant.Domain.Forms.FormPublicationWork",
        "ArquitecturaBaseMultitenant.Domain.Messaging.OutboxMessage",
        "ArquitecturaBaseMultitenant.Domain.WhatsApp.WhatsAppFlowBinding",
        "ArquitecturaBaseMultitenant.Domain.WhatsApp.WhatsAppMessage",
        "ArquitecturaBaseMultitenant.Infrastructure.Identity.ApplicationUser",
    };

    // ADR 0080 §3 (KAN-669): la tabla de los ítems de un mensaje PerOrganizationTurn lleva su intento y su próxima vez, y nada
    // más. QueuedMessageFairnessArchitectureTests exige que sean justo los ItemTypes de un turno declarado.
    private static readonly HashSet<string> OrganizationTurnItemTypes = new(StringComparer.Ordinal)
    {
        "ArquitecturaBaseMultitenant.Domain.WhatsApp.WhatsAppChatFileBase",
        "ArquitecturaBaseMultitenant.Domain.WhatsApp.WhatsAppChatFile",
        "ArquitecturaBaseMultitenant.Domain.WhatsApp.PlatformWhatsAppChatFile",
        // KAN-700: las acciones de las respuestas de Formularios, ítems del turno forms.execute-action.
        "ArquitecturaBaseMultitenant.Domain.Forms.FormActionExecution",
        // S1: un solo turno de sincronización para la bandeja y el proveedor por organización.
        "ArquitecturaBaseMultitenant.Domain.Helpdesk.HelpdeskRequest",
        // KAN-705 y KAN-706: la ráfaga pendiente del chat, ítem del turno whatsapp.run-assistant-turns.
        "ArquitecturaBaseMultitenant.Domain.WhatsApp.WhatsAppChat",
        // KAN-705 y KAN-706: el audio que espera su transcripción y el aviso que espera su copia, ítems de los turnos
        // whatsapp.transcribe-chat-audios y whatsapp.copy-form-action-notices.
        "ArquitecturaBaseMultitenant.Domain.WhatsApp.WhatsAppChatMessage",
    };

    [Fact]
    public void Domain_and_persisted_entities_do_not_introduce_new_custom_work_tables_or_polling_columns()
    {
        var violations = CheckedTypes()
            .SelectMany(FindWorkViolations)
            .Where(violation => !FrozenHistoricalWorkTypes.Contains(violation.OwnerFullName))
            .Where(violation => !(OrganizationTurnItemTypes.Contains(violation.OwnerFullName)
                && violation.Reason == "property NextAttemptAtUtc"))
            .Select(violation => $"{violation.OwnerFullName}: {violation.Reason}")
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal)
            .ToArray();

        Assert.Empty(violations);
    }

    [Fact]
    public void Detector_rejects_new_work_entity_names_and_lease_or_next_attempt_columns()
    {
        Assert.Contains(FindWorkViolations(typeof(SyntheticExportWork)),
            violation => violation.Reason == "type name ends with 'Work'");
        Assert.Contains(FindWorkViolations(typeof(SyntheticLeasedEntity)),
            violation => violation.Reason == "property LeaseExpiresAtUtc");
        Assert.Contains(FindWorkViolations(typeof(SyntheticLeasedEntity)),
            violation => violation.Reason == "property NextAttemptAtUtc");
        Assert.Contains(FindWorkViolations(typeof(SyntheticPrefixedPollingEntity)),
            violation => violation.Reason == "property SyncNextCheckAtUtc");
        Assert.Contains(FindWorkViolations(typeof(SyntheticPrefixedPollingEntity)),
            violation => violation.Reason == "property ProcessingLeaseUntilUtc");
        Assert.Empty(FindWorkViolations(typeof(CleanBusinessEntity)));
    }

    [Fact]
    public void New_work_types_are_not_in_the_frozen_historical_list()
    {
        Assert.DoesNotContain(typeof(SyntheticExportWork).FullName!, FrozenHistoricalWorkTypes);
        Assert.DoesNotContain(typeof(SyntheticLeasedEntity).FullName!, FrozenHistoricalWorkTypes);
    }

    private static IEnumerable<Type> CheckedTypes()
    {
        var domainTypes = typeof(Entity).Assembly.GetTypes()
            .Where(type => type is { IsClass: true }
                && type.FullName?.StartsWith("ArquitecturaBaseMultitenant.Domain.", StringComparison.Ordinal) == true);
        var mappedEntities = ArchitectureModel.EntityTypes().Select(entity => entity.ClrType);

        return domainTypes.Concat(mappedEntities).Distinct();
    }

    private static IEnumerable<(string OwnerFullName, string Reason)> FindWorkViolations(Type type)
    {
        var fullName = type.FullName ?? type.Name;
        if (type.Name.EndsWith("Work", StringComparison.Ordinal))
        {
            yield return (fullName, "type name ends with 'Work'");
        }

        foreach (var property in type.GetProperties(
                     BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.DeclaredOnly))
        {
            if (IsPollingOrLeaseProperty(property.Name))
            {
                yield return (fullName, $"property {property.Name}");
            }
        }
    }

    private static bool IsPollingOrLeaseProperty(string propertyName) =>
        propertyName.EndsWith("LeaseExpiresAtUtc", StringComparison.Ordinal)
        || propertyName.EndsWith("LeaseUntilUtc", StringComparison.Ordinal)
        || propertyName.EndsWith("NextAttemptAtUtc", StringComparison.Ordinal)
        || propertyName.EndsWith("NextCheckAtUtc", StringComparison.Ordinal);

    private sealed class SyntheticExportWork
    {
        public Guid Id { get; init; }
    }

    private sealed class SyntheticLeasedEntity
    {
        public DateTime? LeaseExpiresAtUtc { get; init; }

        public DateTime? NextAttemptAtUtc { get; init; }
    }

    private sealed class SyntheticPrefixedPollingEntity
    {
        public DateTime? SyncNextCheckAtUtc { get; init; }

        public DateTime? ProcessingLeaseUntilUtc { get; init; }
    }

    private sealed class CleanBusinessEntity
    {
        public Guid Id { get; init; }

        public DateTime CreatedAtUtc { get; init; }

        public DateTime? ExpiresAtUtc { get; init; }
    }
}
