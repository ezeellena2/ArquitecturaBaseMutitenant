using ArquitecturaBaseMultitenant.Application.Common.Validation;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Configuration;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Validation;
using ArquitecturaBaseMultitenant.Application.UnitTests.TestDoubles;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Users;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.Assistant;

public sealed class AssistantOperationsTests
{
    [Fact]
    public async Task Saving_operations_before_general_creates_settings_with_the_general_defaults()
    {
        AssistantPlatformSettings? added = null;
        var repository = InterfaceStub.Of<IAssistantSettingsRepository>(new()
        {
            [nameof(IAssistantSettingsRepository.GetPlatformAsync)] = _ => Task.FromResult<AssistantPlatformSettings?>(null),
            [nameof(IAssistantSettingsRepository.Add)] = args =>
            {
                if (args[0] is AssistantPlatformSettings row) added = row;
                return null;
            },
        });
        var writer = CreateWriter(repository, InterfaceStub.Of<IAssistantOperationsReader>(new()
        {
            [nameof(IAssistantOperationsReader.ReadAsync)] = _ => Task.FromResult(AssistantOperationsResponse.Default),
        }));

        var result = await writer.UpdateAsync(Valid(), TestContext.Current.CancellationToken);

        Assert.True(result.IsSuccess);
        Assert.NotNull(added);
        var usd = CurrencyCode.Create(AssistantContractPolicy.BillingCurrency).Value;
        Assert.Equal(new Money(100m, usd), added.MonthlyOrganizationBudget);
        Assert.Equal(new Money(AssistantFeature.DefaultMonthlyPersonalBudget, usd), added.MonthlyPersonalBudget);
        Assert.Equal(nameof(AssistantEffort.Low), added.Effort);
        Assert.Equal(AssistantFeature.DefaultDailyMessageLimit, added.DailyMessageLimit);
        Assert.Equal(AssistantFeature.DefaultRetentionDays, added.RetentionDays);
        Assert.False(added.PersonalEnabled);
        Assert.Equal(AssistantAgentLimits.PlatformReplyLength, added.MaxReplyLength);
        Assert.Equal(AssistantAgentLimits.PlatformRepliesPerDay, added.MaxRepliesPerDay);
        Assert.Equal(AssistantAgentLimits.MaxCount, added.MaxFormOffersPerDay);
        Assert.Equal(AssistantTurnPlaces.DefaultPerOrganization, added.MaxConcurrentTurnsPerOrganization);
        Assert.Equal(AssistantTurnPlaces.DefaultPlatformKey, added.MaxConcurrentPlatformKeyTurns);
    }

    [Fact]
    public async Task Updating_operations_returns_the_saved_version_without_rereading_a_concurrent_write()
    {
        var existing = AssistantPlatformSettings.Create(false,
            new Money(100m, CurrencyCode.Create(AssistantContractPolicy.BillingCurrency).Value));
        SetVersion(existing, 10u);
        var invalidated = false;
        var readsAfterInvalidate = 0;
        var unreadableChecks = 0;
        var concurrent = AssistantOperationsResponse.Default with { Version = 99u, TurnTimeoutSeconds = 600 };

        var reader = InterfaceStub.Of<IAssistantOperationsReader>(new()
        {
            [nameof(IAssistantOperationsReader.ReadAsync)] = _ =>
            {
                if (invalidated) readsAfterInvalidate++;
                return Task.FromResult(invalidated ? concurrent : AssistantOperationsResponse.Default with { Version = 10u });
            },
            [nameof(IAssistantOperationsReader.IsSpeechKeyUnreadableAsync)] = _ =>
            {
                unreadableChecks++;
                return Task.FromResult(false);
            },
            [nameof(IAssistantOperationsReader.Invalidate)] = _ =>
            {
                invalidated = true;
                return null;
            },
        });
        var repository = InterfaceStub.Of<IAssistantSettingsRepository>(new()
        {
            [nameof(IAssistantSettingsRepository.GetPlatformAsync)] = _ => Task.FromResult<AssistantPlatformSettings?>(existing),
            [nameof(IAssistantSettingsRepository.MarkUpdated)] = _ => null,
        });
        var uow = new FakeUnitOfWork { OnCommit = () => SetVersion(existing, 42u) };
        var validator = InterfaceStub.Of<IRequestValidator>(new()
        {
            [nameof(IRequestValidator.ValidateAsync)] = _ => Task.FromResult<ValidationError?>(null),
        });
        var protector = CreateProtector(canUnprotect: true);
        var writer = CreateWriter(repository, reader, protector);
        var service = new AssistantOperationsService(reader, writer, validator, uow, CreateModels(),
            Options.Create(new AssistantOptions()), Options.Create(new AssistantSpeechOptions { ApiKey = "fixture-startup-1111" }),
            protector, NullLogger<AssistantOperationsService>.Instance, new FakeTimeProvider());

        var result = await service.UpdateAsync(Valid() with { Version = 10u, TurnTimeoutSeconds = 240 },
            TestContext.Current.CancellationToken);

        Assert.True(result.IsSuccess);
        Assert.True(invalidated);
        Assert.Equal(0, readsAfterInvalidate);
        Assert.Equal(0, unreadableChecks);
        Assert.Equal(42u, result.Value.Version);
        Assert.Equal(240, result.Value.TurnTimeoutSeconds);
        Assert.True(result.Value.HasSpeechKey);
        Assert.Equal("1111", result.Value.MaskedSpeechKeySuffix);
        Assert.False(result.Value.IsSpeechKeyUnreadable);
    }

    [Fact]
    public async Task Updating_operations_reports_an_unreadable_kept_key_from_the_saved_row_without_rereading()
    {
        var existing = AssistantPlatformSettings.CreateDefaults(CurrencyCode.Create(AssistantContractPolicy.BillingCurrency).Value);
        existing.ReplaceSpeechKey([1, 2, 3], "9999");
        SetVersion(existing, 12u);
        var invalidated = false;
        var readsAfterInvalidate = 0;

        var reader = InterfaceStub.Of<IAssistantOperationsReader>(new()
        {
            [nameof(IAssistantOperationsReader.ReadAsync)] = _ =>
            {
                if (invalidated) readsAfterInvalidate++;
                return Task.FromResult(AssistantOperationsResponse.Default with { Version = 12u });
            },
            [nameof(IAssistantOperationsReader.Invalidate)] = _ =>
            {
                invalidated = true;
                return null;
            },
        });
        var repository = InterfaceStub.Of<IAssistantSettingsRepository>(new()
        {
            [nameof(IAssistantSettingsRepository.GetPlatformAsync)] = _ => Task.FromResult<AssistantPlatformSettings?>(existing),
            [nameof(IAssistantSettingsRepository.MarkUpdated)] = _ => null,
        });
        var uow = new FakeUnitOfWork { OnCommit = () => SetVersion(existing, 55u) };
        var validator = InterfaceStub.Of<IRequestValidator>(new()
        {
            [nameof(IRequestValidator.ValidateAsync)] = _ => Task.FromResult<ValidationError?>(null),
        });
        var protector = CreateProtector(canUnprotect: false);
        var writer = CreateWriter(repository, reader, protector);
        var service = new AssistantOperationsService(reader, writer, validator, uow, CreateModels(),
            Options.Create(new AssistantOptions()), Options.Create(new AssistantSpeechOptions()),
            protector, NullLogger<AssistantOperationsService>.Instance, new FakeTimeProvider());

        var result = await service.UpdateAsync(Valid() with { Version = 12u }, TestContext.Current.CancellationToken);

        Assert.True(result.IsSuccess);
        Assert.Equal(0, readsAfterInvalidate);
        Assert.Equal(55u, result.Value.Version);
        Assert.True(result.Value.HasSpeechKey);
        Assert.Equal("9999", result.Value.MaskedSpeechKeySuffix);
        Assert.True(result.Value.IsSpeechKeyUnreadable);
    }

    private static AssistantOperationsWriter CreateWriter(IAssistantSettingsRepository repository,
        IAssistantOperationsReader reader, IAssistantSpeechKeyProtector? protector = null)
    {
        var user = InterfaceStub.Of<ICurrentUser>(new()
        {
            ["get_" + nameof(ICurrentUser.Access)] = _ => Access.Platform,
            ["get_" + nameof(ICurrentUser.UserId)] = _ => (Guid?)Guid.CreateVersion7(),
        });
        var events = InterfaceStub.Of<ISecurityEventRepository>(new()
        {
            [nameof(ISecurityEventRepository.Add)] = _ => null,
        });
        var requestInfo = InterfaceStub.Of<IRequestInfo>(new()
        {
            ["get_" + nameof(IRequestInfo.IpAddress)] = _ => "127.0.0.1",
        });
        var audit = new AssistantSettingsAuditWriter(user, events, new FakeTimeProvider(), requestInfo);
        return new AssistantOperationsWriter(repository, CreateModels(), protector ?? CreateProtector(canUnprotect: true), audit, reader);
    }

    private static IAssistantSpeechKeyProtector CreateProtector(bool canUnprotect) =>
        InterfaceStub.Of<IAssistantSpeechKeyProtector>(new()
        {
            [nameof(IAssistantSpeechKeyProtector.ProtectSpeech)] = args => System.Text.Encoding.UTF8.GetBytes((string)args[0]!),
            [nameof(IAssistantSpeechKeyProtector.CanUnprotectSpeech)] = _ => canUnprotect,
        });

    private static IAssistantModelReader CreateModels()
    {
        var usd = CurrencyCode.Create(AssistantContractPolicy.BillingCurrency).Value;
        var zero = new Money(0m, usd);
        var speechModel = new AssistantModelPriceResponse(Guid.CreateVersion7(), "GPT-4o mini transcribe",
            AssistantProvider.OpenAI, "gpt-4o-mini-transcribe", new Money(0.01m, usd), new Money(0.02m, usd), true, 1,
            new AssistantModelTechnicalResponse(false, false, false, false, false, [], 0, 0, zero, zero, zero, null));
        return InterfaceStub.Of<IAssistantModelReader>(new()
        {
            [nameof(IAssistantModelReader.ListAllAsync)] = _ => Task.FromResult<IReadOnlyList<AssistantModelPriceResponse>>([speechModel]),
        });
    }

    private static void SetVersion(AssistantPlatformSettings row, uint version) =>
        typeof(AssistantPlatformSettings).GetProperty(nameof(AssistantPlatformSettings.Version))!
            .SetValue(row, version);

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
