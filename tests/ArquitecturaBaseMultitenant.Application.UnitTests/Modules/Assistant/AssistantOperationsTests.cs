using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Validation;
using ArquitecturaBaseMultitenant.Domain.Assistant;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.Assistant;

public sealed class AssistantOperationsTests
{
    [Fact]
    public void Operational_defaults_are_valid_and_credential_is_not_in_request_text()
    {
        Assert.True(new AssistantOperationPolicy().IsValid());
        var request = Valid() with { SpeechKeyAction = AssistantKeyAction.Replace, SpeechApiKey = "fixture-secret-only-not-real" };
        Assert.DoesNotContain(request.SpeechApiKey, request.ToString(), StringComparison.Ordinal);
        Assert.True(new UpdateAssistantOperationsRequestValidator().Validate(request).IsValid);
    }

    [Theory]
    [InlineData(29, 5)]
    [InlineData(901, 30)]
    [InlineData(180, 4)]
    [InlineData(180, 181)]
    public void Invalid_or_inconsistent_timeouts_are_rejected(int turn, int provider)
    {
        var request = Valid() with { TurnTimeoutSeconds = turn, ProviderTimeoutSeconds = provider };
        Assert.False(new UpdateAssistantOperationsRequestValidator().Validate(request).IsValid);
        Assert.False((new AssistantOperationPolicy { TurnTimeoutSeconds = turn, ProviderTimeoutSeconds = provider }).IsValid());
    }

    [Theory]
    [InlineData(0, 8, 2)]
    [InlineData(33, 8, 2)]
    [InlineData(4, -1, 2)]
    [InlineData(4, 8, 9)]
    public void Unsafe_upload_policies_are_rejected(int concurrency, int queue, int perOrganization)
    {
        var request = Valid() with { UploadConcurrencyLimit = concurrency, UploadQueueLimit = queue, UploadQueuePerOrganization = perOrganization };
        Assert.False(new UpdateAssistantOperationsRequestValidator().Validate(request).IsValid);
    }

    [Theory]
    [InlineData(AssistantKeyAction.Keep, "unexpected")]
    [InlineData(AssistantKeyAction.Clear, "unexpected")]
    [InlineData(AssistantKeyAction.Replace, null)]
    public void Credential_must_only_be_supplied_for_replacement(AssistantKeyAction action, string? key)
    {
        Assert.False(new UpdateAssistantOperationsRequestValidator().Validate(Valid() with { SpeechKeyAction = action, SpeechApiKey = key }).IsValid);
    }

    [Theory]
    [InlineData("clave con espacios")]
    [InlineData("clave\n")]
    [InlineData("clave\u200b")]
    [InlineData("clave…")]
    public void A_key_that_cannot_travel_in_the_header_is_rejected_before_saving(string key) =>
        Assert.False(new UpdateAssistantOperationsRequestValidator().Validate(Valid() with { SpeechKeyAction = AssistantKeyAction.Replace, SpeechApiKey = key }).IsValid);

    [Theory]
    [InlineData("gpt-4o-transcribe", true)]
    [InlineData("gpt-4o-mini-transcribe-2025-12-15", true)]
    [InlineData("whisper-1", false)]
    public void Only_transcription_models_billed_by_tokens_are_accepted(string model, bool accepted) =>
        Assert.Equal(accepted, new UpdateAssistantOperationsRequestValidator().Validate(Valid() with { SpeechModel = model }).IsValid);

    [Fact]
    public void Missing_version_reason_and_empty_model_id_are_rejected()
    {
        var validator = new UpdateAssistantOperationsRequestValidator();
        Assert.False(validator.Validate(Valid() with { Version = null }).IsValid);
        Assert.False(validator.Validate(Valid() with { Reason = "" }).IsValid);
        Assert.False(validator.Validate(Valid() with { AuthoringModelId = Guid.Empty }).IsValid);
    }

    private static UpdateAssistantOperationsRequest Valid() => new()
    {
        Version = 0,
        SpeechModel = "gpt-4o-mini-transcribe",
        TurnTimeoutSeconds = 180,
        ProviderTimeoutSeconds = 30,
        UploadConcurrencyLimit = 4,
        UploadQueueLimit = 8,
        UploadQueuePerOrganization = 2,
        UploadBodyTimeoutSeconds = 120,
        SpeechKeyAction = AssistantKeyAction.Keep,
        Reason = "Test operational policy",
    };
}
