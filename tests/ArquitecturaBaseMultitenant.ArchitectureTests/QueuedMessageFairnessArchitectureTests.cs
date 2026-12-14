using System.Reflection;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Models.Messaging;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Messaging;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Queues;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.ArchitectureTests;

/// <summary>
/// ADR 0080 §6 (KAN-669): cada mensaje durable declara cómo se reparte entre organizaciones. Un <c>Bounded</c> escribe por qué
/// ya llega acotado; un <c>PerOrganizationTurn</c> es un <c>IOrganizationTurnMessage</c> que lleva solo <c>TenantId</c> y <c>TurnId</c> (el id
/// de su marca de turno vigente) y su módulo registra el trabajo del turno; los
/// que todavía van por ítem aunque una organización los manda en ráfaga (<c>PerItemUntilTurn</c>) son una lista que solo baja
/// (KAN-705); y solo las tablas de los ítems de un turno suman columnas de reintento, fuera de las que ya existían.
/// </summary>
public sealed class QueuedMessageFairnessArchitectureTests
{
    /// <summary>Lo que todavía va por ítem (KAN-705). Solo baja: al pasar uno a turno, se saca de acá.</summary>
    private static readonly HashSet<string> PerItemUntilTurnBaseline =
    [
        "whatsapp.resend-lost-flow-reply",
        "files.delete-stored-files",
        "forms.read-document",
        "forms.auto-load-document",
        "forms.extract-document",
        "forms.prepare-published-document-rereads",
        "whatsapp.prepare-form-document",
    ];

    /// <summary>
    /// Las tablas con columnas de intento anteriores a la 0080, que no son ítems de un turno: el outbox (KAN-422, el precedente),
    /// el trabajo de publicación de Formularios y los envíos de WhatsApp. Solo baja.
    /// </summary>
    private static readonly HashSet<Type> RetryColumnBaseline = [typeof(OutboxMessage), typeof(FormPublicationWork), typeof(WhatsAppMessage)];

    private static readonly string[] RetryColumns = ["Attempts", "NextAttemptAtUtc"];

    [Fact]
    public void Every_contributed_message_declares_its_fairness_and_a_bounded_one_writes_why()
    {
        var violations = Catalog().All
            .Where(definition => definition.Fairness is null
                || definition.Fairness.Kind != QueuedMessageFairnessKind.PerOrganizationTurn
                && string.IsNullOrWhiteSpace(definition.Fairness.Reason))
            .Select(definition => definition.Identity)
            .ToArray();

        Assert.Empty(violations);
    }

    [Fact]
    public void The_messages_still_sent_per_item_only_go_down()
    {
        var perItem = Catalog().All
            .Where(definition => definition.Fairness?.Kind == QueuedMessageFairnessKind.PerItemUntilTurn)
            .Select(definition => definition.Identity)
            .ToHashSet();

        Assert.Subset(PerItemUntilTurnBaseline, perItem);
    }

    [Fact]
    public void A_per_organization_turn_carries_only_its_tenant_and_turn_id_and_its_module_registers_the_turn_work()
    {
        var registrations = QueuedMessageShapeTests.BuildApplicationAndModuleServices();
        var turns = Catalog().All.Where(IsTurn).ToArray();

        Assert.NotEmpty(turns);
        foreach (var definition in turns)
        {
            Assert.True(typeof(IOrganizationTurnMessage).IsAssignableFrom(definition.MessageType), definition.Identity);
            // Con varios carriles por organización (KAN-706), el sobre lleva además su carril, con 0 por omisión.
            var lanes = definition.Fairness!.LanesPerOrganization > 1;
            string[] payload = lanes
                ? [nameof(IOrganizationTurnMessage.Lane), nameof(IQueuedMessage.TenantId), nameof(IOrganizationTurnMessage.TurnId)]
                : [nameof(IQueuedMessage.TenantId), nameof(IOrganizationTurnMessage.TurnId)];
            Assert.Equal(payload, PayloadProperties(definition.MessageType));
            if (lanes)
                Assert.All(definition.MessageType.GetConstructors(), constructor => Assert.Contains(constructor.GetParameters(),
                    parameter => parameter.Name == nameof(IOrganizationTurnMessage.Lane) && parameter is { HasDefaultValue: true, DefaultValue: 0 }));
            // Un sobre de la versión anterior llega sin id: el campo se lee igual, con null (ADR 0060).
            Assert.All(definition.MessageType.GetConstructors(), constructor => Assert.Contains(constructor.GetParameters(),
                parameter => parameter.Name == nameof(IOrganizationTurnMessage.TurnId) && parameter is { HasDefaultValue: true, DefaultValue: null }));
            var work = typeof(IOrganizationTurnWork<>).MakeGenericType(definition.MessageType);
            Assert.Contains(registrations, descriptor => descriptor.ServiceType == work);
            Assert.NotEmpty(definition.Fairness!.ItemTypes);
        }
    }

    [Fact]
    public void Only_the_item_tables_of_a_turn_add_retry_columns()
    {
        var allowed = Catalog().All.Where(IsTurn).SelectMany(definition => definition.Fairness!.ItemTypes)
            .Concat(RetryColumnBaseline)
            .ToHashSet();
        var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseNpgsql("Host=localhost;Database=appdb").Options;
        using var context = new ApplicationDbContext(options, new EmptyTenantContext());

        var withRetryColumns = context.Model.GetEntityTypes()
            .Where(entity => entity.GetProperties().Any(property => RetryColumns.Contains(property.Name, StringComparer.Ordinal)))
            .Select(entity => entity.ClrType)
            .ToArray();

        Assert.Contains(typeof(WhatsAppChatFile), withRetryColumns);
        Assert.Contains(typeof(FormActionExecution), withRetryColumns);
        Assert.Contains(typeof(WhatsAppChat), withRetryColumns);
        Assert.Contains(typeof(WhatsAppChatMessage), withRetryColumns);
        Assert.Empty(withRetryColumns.Where(type => !allowed.Contains(type)).Select(type => type.FullName));
    }

    [Fact]
    public void The_declaration_rejects_an_unexplained_bound_and_a_stretch_that_the_queue_would_cut()
    {
        Assert.Throws<ArgumentException>(() => QueuedMessageFairness.Bounded(" "));
        Assert.Throws<InvalidOperationException>(() => QueuedMessageFairness.Bounded("Acotado.").WithLanesPerOrganization(2));
        Assert.Throws<ArgumentException>(() => QueuedMessageFairness.PerItemUntilTurn(""));
        Assert.Throws<ArgumentException>(() => QueuedMessageFairness.PerOrganizationTurn(5, TimeSpan.FromSeconds(20), []));
        Assert.Throws<ArgumentException>(() => QueuedMessageDefinition.For<TurnProbe>("files.turn-probe", [],
            fairness: QueuedMessageFairness.PerOrganizationTurn(5, TimeSpan.FromSeconds(30), [], typeof(WhatsAppChatFile))));

        var turn = QueuedMessageFairness.PerOrganizationTurn(5, TimeSpan.FromSeconds(20),
            [TimeSpan.FromSeconds(30), TimeSpan.FromMinutes(1)], typeof(WhatsAppChatFile));
        var nowUtc = new DateTime(2026, 12, 12, 12, 0, 0, DateTimeKind.Utc);
        Assert.Equal(nowUtc.AddSeconds(30), turn.NextAttemptAtUtc(1, nowUtc));
        Assert.Equal(nowUtc.AddMinutes(1), turn.NextAttemptAtUtc(2, nowUtc));
        Assert.Null(turn.NextAttemptAtUtc(3, nowUtc));
        Assert.Equal(["Extra", nameof(IQueuedMessage.TenantId)], PayloadProperties(typeof(WideTurnProbe)));
    }

    private static QueuedMessageCatalog Catalog()
    {
        using var provider = QueuedMessageShapeTests.BuildApplicationAndModuleServices().BuildServiceProvider();
        return new QueuedMessageCatalog(provider.GetServices<IQueuedMessageContributor>());
    }

    private static bool IsTurn(QueuedMessageDefinition definition) =>
        definition.Fairness?.Kind == QueuedMessageFairnessKind.PerOrganizationTurn;

    private static string[] PayloadProperties(Type messageType) =>
    [
        .. messageType.GetProperties(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
            .Where(property => property.Name != "EqualityContract")
            .Select(property => property.Name)
            .Order(StringComparer.Ordinal),
    ];

#pragma warning disable CA1812 // Solo los inspecciona el test.
    private sealed record TurnProbe(Guid? TenantId) : IQueuedMessage;

    private sealed record WideTurnProbe(Guid? TenantId, Guid Extra) : IQueuedMessage;

    private sealed class EmptyTenantContext : ITenantContext
    {
        public Guid? TenantId => null;

        public TenantKind? TenantKind => null;

        public Guid RequiredTenantId => throw new InvalidOperationException("No active tenant in architecture tests.");
    }
#pragma warning restore CA1812
}
