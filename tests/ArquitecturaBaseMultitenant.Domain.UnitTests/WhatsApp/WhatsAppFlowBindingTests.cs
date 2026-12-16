using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Domain.UnitTests.WhatsApp;

public sealed class WhatsAppFlowBindingTests
{
    private static readonly DateTime NowUtc = new(2026, 12, 3, 19, 0, 0, DateTimeKind.Utc);

    private static WhatsAppFlowBinding CreateBinding() =>
        WhatsAppFlowBinding.Create(
            Guid.NewGuid(),
            Guid.NewGuid(),
            "1234567890",
            "Visita · v1 · ab63a1f9",
            WhatsAppFlowLimits.Profile,
            new string('a', 64),
            """{"profile":"flow-static-7.3-r9","fields":[]}""",
            NowUtc);

    [Theory]
    [InlineData(WhatsAppFlowPublicationStep.Create, WhatsAppFlowPublicationStep.Upload)]
    [InlineData(WhatsAppFlowPublicationStep.Upload, WhatsAppFlowPublicationStep.Publish)]
    [InlineData(WhatsAppFlowPublicationStep.Publish, WhatsAppFlowPublicationStep.Verify)]
    public void A_stale_copy_cannot_repeat_an_in_flight_uncertain_or_advanced_post(
        WhatsAppFlowPublicationStep step, WhatsAppFlowPublicationStep next)
    {
        var binding = CreateBinding();
        binding.AdvanceTo(step, NowUtc);
        Assert.True(binding.BeginStep(step, NowUtc.AddSeconds(1)).IsSuccess);

        Assert.True(binding.BeginStep(step, NowUtc.AddSeconds(2)).IsFailure);
        Assert.Equal(NowUtc.AddSeconds(1), binding.UpdatedAtUtc);
        binding.MarkUncertain(step, WhatsAppErrors.FlowProviderRejectedCode, NowUtc.AddSeconds(3));
        Assert.True(binding.BeginStep(step, NowUtc.AddSeconds(4)).IsFailure);
        Assert.Equal(WhatsAppFlowBindingState.Uncertain, binding.State);
        Assert.Equal(WhatsAppErrors.FlowProviderRejectedCode, binding.ErrorCode);

        binding.AdvanceTo(next, NowUtc.AddSeconds(5));
        Assert.True(binding.BeginStep(step, NowUtc.AddSeconds(6)).IsFailure);
        Assert.Equal(WhatsAppFlowBindingState.Accepted, binding.State);
        Assert.Equal(next, binding.Step);
    }

    [Fact]
    public void Legacy_validation_can_start_upload_only_once()
    {
        var binding = CreateBinding();
        binding.AdvanceTo(WhatsAppFlowPublicationStep.Validate, NowUtc);
        Assert.True(binding.BeginStep(WhatsAppFlowPublicationStep.Upload, NowUtc.AddSeconds(1)).IsSuccess);
        Assert.True(binding.BeginStep(WhatsAppFlowPublicationStep.Upload, NowUtc.AddSeconds(2)).IsFailure);
    }

    [Fact]
    public void Create_and_step_transitions_enforce_in_flight_before_post_and_prevent_reopening_closed_binding()
    {
        var binding = CreateBinding();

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
