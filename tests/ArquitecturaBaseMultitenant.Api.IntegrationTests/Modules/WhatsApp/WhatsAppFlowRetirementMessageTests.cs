using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Models.Messaging;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Infrastructure.Queues;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.WhatsApp;

/// <summary>El mensaje del retiro mientras conviven dos versiones (ADR 0060): cada una entiende el de la otra.</summary>
[Collection(ApiTestGroup.Name)]
public sealed class WhatsAppFlowRetirementMessageTests(ApiFactory factory)
{
    private const string Contract = FlowRetirementWorld.Contract;

    [Fact]
    public void An_old_message_means_the_whole_organization_and_a_new_one_keeps_everything_it_says()
    {
        var reader = new DispatchMessageReader(factory.Services.GetRequiredService<QueuedMessageCatalog>());
        var organizationId = Guid.CreateVersion7();

        var old = reader.Read(Contract, 1, "whatsapp", organizationId, JsonSerializer.SerializeToUtf8Bytes(new { TenantId = organizationId }));
        Assert.Equal(new CheckWhatsAppFlowDeprecation(organizationId, WhatsAppFlowDeprecationSignal.Organization), old.Message);

        CheckWhatsAppFlowDeprecation[] current =
        [
            new(organizationId, WhatsAppFlowDeprecationSignal.Form, Guid.CreateVersion7(), Guid.CreateVersion7()),
            new(organizationId, WhatsAppFlowDeprecationSignal.Due, DueUtc: FlowRetirementWorld.UtcNow),
        ];
        Assert.All(current, message => Assert.Equal(message,
            reader.Read(Contract, 1, "whatsapp", organizationId, JsonSerializer.SerializeToUtf8Bytes(message)).Message));

        var platform = new CheckWhatsAppFlowDeprecation(null, After: Guid.CreateVersion7());
        Assert.Equal(platform, reader.Read(Contract, 1, "whatsapp", null, JsonSerializer.SerializeToUtf8Bytes(platform)).Message);
    }

    [Fact]
    public void A_copy_of_the_previous_version_reads_a_new_message_as_its_whole_organization()
    {
        var previous = new DispatchMessageReader(new QueuedMessageCatalog([new PreviousVersion()]));
        var organizationId = Guid.CreateVersion7();
        var message = new CheckWhatsAppFlowDeprecation(organizationId, WhatsAppFlowDeprecationSignal.Due, Guid.CreateVersion7(), Guid.CreateVersion7(),
            FlowRetirementWorld.UtcNow);

        var read = previous.Read(Contract, 1, "whatsapp", organizationId, JsonSerializer.SerializeToUtf8Bytes(message));

        Assert.Equal(new PreviousCheck(organizationId), read.Message);
    }

    /// <summary>El mensaje como lo declara la versión anterior.</summary>
    private sealed record PreviousCheck(Guid? TenantId) : IQueuedMessage;

    private sealed class PreviousVersion : IQueuedMessageContributor
    {
        public IEnumerable<QueuedMessageDefinition> Messages { get; } =
            [QueuedMessageDefinition.For<PreviousCheck>(Contract, [TimeSpan.FromSeconds(5)], requiresKeyRing: true, queue: "whatsapp")];
    }
}
