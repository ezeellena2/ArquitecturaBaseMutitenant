using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Domain.UnitTests.WhatsApp;

public sealed class WhatsAppFlowBindingTests
{
    private static readonly DateTime NowUtc = new(2026, 12, 3, 19, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void Create_and_step_transitions_enforce_in_flight_before_post_and_prevent_reopening_closed_binding()
    {
        var binding = WhatsAppFlowBinding.Create(
            Guid.NewGuid(),
            Guid.NewGuid(),
            "1234567890",
            "Visita · v1 · ab63a1f9",
            WhatsAppFlowLimits.Profile,
            new string('a', 64),
            """{"profile":"flow-static-7.3-r9","fields":[]}""",
            NowUtc);

        Assert.Equal(WhatsAppFlowPublicationStep.Create, binding.Step);
        Assert.Equal(WhatsAppFlowBindingState.Accepted, binding.State);
        Assert.Null(binding.MetaFlowId);

        Assert.True(binding.BeginStep(WhatsAppFlowPublicationStep.Create, NowUtc.AddSeconds(1)).IsSuccess);
        Assert.Equal(WhatsAppFlowBindingState.InFlight, binding.State);

        binding.RecordMetaFlowId("99887766", NowUtc.AddSeconds(2));
        binding.AdvanceTo(WhatsAppFlowPublicationStep.Upload, NowUtc.AddSeconds(2));
        Assert.Equal("99887766", binding.MetaFlowId);
        Assert.Equal(WhatsAppFlowPublicationStep.Upload, binding.Step);
        Assert.Equal(WhatsAppFlowBindingState.Accepted, binding.State);

        binding.MarkUncertain(WhatsAppFlowPublicationStep.Publish, WhatsAppErrors.FlowProviderRejectedCode, NowUtc.AddSeconds(3));
        Assert.Equal(WhatsAppFlowBindingState.Uncertain, binding.State);

        binding.MarkPublished(NowUtc.AddSeconds(4));
        Assert.Equal(WhatsAppFlowBindingState.Published, binding.State);
        Assert.Equal(NowUtc.AddSeconds(4), binding.PublishedAtUtc);
        Assert.Null(binding.ErrorCode);

        // Un binding ya publicado o fallido no vuelve a InFlight.
        Assert.True(binding.BeginStep(WhatsAppFlowPublicationStep.Publish, NowUtc.AddSeconds(5)).IsFailure);
    }
}
