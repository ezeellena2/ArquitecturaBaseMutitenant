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
using ArquitecturaBaseMultitenant.Domain.Auditing;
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
        var speech = Options.Create(new AssistantSpeechOptions { ApiKey = "fixture-startup-1111" });
        var writer = CreateWriter(repository, reader, protector, speech);
        var service = new AssistantOperationsService(reader, writer, validator, uow, CreateModels(),
            Options.Create(new AssistantOptions()), speech,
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

    private const string Candidate = "fixture-new-2034";
    private const string Current = "fixture-current-2045";
    private const string Startup = "fixture-startup-2056";

    [Theory]
    [InlineData(AssistantKeyAction.Replace, Candidate, true)]
    [InlineData(AssistantKeyAction.Replace, Current, true)]
    [InlineData(AssistantKeyAction.Keep, Current, true)]
    [InlineData(AssistantKeyAction.Clear, Current, true)]
    [InlineData(AssistantKeyAction.Keep, Startup, false)]
    [InlineData(AssistantKeyAction.Replace, Startup, false)]
    [InlineData(AssistantKeyAction.Keep, Startup, true)]
    [InlineData(AssistantKeyAction.Clear, Startup, true)]
    [InlineData(AssistantKeyAction.Replace, Startup, true)]
    public async Task Speech_credentials_never_reach_the_security_event(AssistantKeyAction action, string credential, bool stored)
    {
        var audit = await SaveWithAuditAsync(action, $"Maintenance ({credential}) requested", stored);
        Assert.DoesNotContain(credential, audit.Reason, StringComparison.Ordinal);
        Assert.DoesNotContain(credential, audit.Changes, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_readable_speech_key_preserves_a_safe_reason_even_with_a_matching_suffix()
    {
        const string reason = "Maintenance ticket 2045";
        var audit = await SaveWithAuditAsync(AssistantKeyAction.Replace, reason);
        Assert.Equal(reason, audit.Reason);
    }

    [Fact]
    public async Task A_blank_startup_speech_key_preserves_a_safe_reason_with_spaces()
    {
        const string reason = "Cambio de modelo";
        var audit = await SaveWithAuditAsync(AssistantKeyAction.Keep, reason, stored: false, startupKey: " ");
        Assert.Equal(reason, audit.Reason);
    }

    [Fact]
    public async Task Replacing_an_unreadable_speech_key_succeeds_without_retaining_free_text()
    {
        var audit = await SaveWithAuditAsync(AssistantKeyAction.Replace, $"Private note ({Current})", unreadable: true);
        Assert.DoesNotContain(Current, audit.Reason, StringComparison.Ordinal);
        Assert.DoesNotContain("Private note", audit.Reason, StringComparison.Ordinal);
        Assert.DoesNotContain(Current, audit.Changes, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(AssistantKeyAction.Keep)]
    [InlineData(AssistantKeyAction.Clear)]
    [InlineData(AssistantKeyAction.Replace)]
    public async Task An_unreadable_previous_speech_key_precludes_any_free_text_in_the_event(AssistantKeyAction action)
    {
        const string note = "Maintenance ticket 711";
        var audit = await SaveWithAuditAsync(action, note, unreadable: true);
        Assert.DoesNotContain(note, audit.Reason, StringComparison.Ordinal);
        Assert.DoesNotContain(note, audit.Changes, StringComparison.Ordinal);
    }

    private static async Task<SecurityEvent> SaveWithAuditAsync(AssistantKeyAction action, string reason,
        bool stored = true, bool unreadable = false, string startupKey = Startup)
    {
        var row = AssistantPlatformSettings.CreateDefaults(CurrencyCode.Create(AssistantContractPolicy.BillingCurrency).Value);
        SetVersion(row, 10u);
        if (stored) row.ReplaceSpeechKey([1], Current[^4..]);
        var previous = AssistantOperationsResponse.Project(row.Version, new AssistantOperationPolicy(), false,
            stored, row.MaskedSpeechKeySuffix, row.HasSpeechKeyOverride, startupKey);
        var reader = InterfaceStub.Of<IAssistantOperationsReader>(new()
        {
            [nameof(IAssistantOperationsReader.ReadAsync)] = _ => Task.FromResult(previous),
            [nameof(IAssistantOperationsReader.Invalidate)] = _ => null,
        });
        var repository = InterfaceStub.Of<IAssistantSettingsRepository>(new()
        {
            [nameof(IAssistantSettingsRepository.GetPlatformAsync)] = _ => Task.FromResult<AssistantPlatformSettings?>(row),
            [nameof(IAssistantSettingsRepository.MarkUpdated)] = _ => null,
        });
        static bool IsReplacement(object? value) => value is byte[] bytes && bytes[0] == 2;
        var protector = InterfaceStub.Of<IAssistantSpeechKeyProtector>(new()
        {
            [nameof(IAssistantSpeechKeyProtector.ProtectSpeech)] = _ => new byte[] { 2 },
            [nameof(IAssistantSpeechKeyProtector.CanUnprotectSpeech)] = args => IsReplacement(args[0]) || !unreadable,
            [nameof(IAssistantSpeechKeyProtector.UnprotectSpeech)] = args => IsReplacement(args[0]) ? Candidate
                : unreadable ? throw new System.Security.Cryptography.CryptographicException() : Current,
        });
        var validator = InterfaceStub.Of<IRequestValidator>(new()
        {
            [nameof(IRequestValidator.ValidateAsync)] = _ => Task.FromResult<ValidationError?>(null),
        });
        var events = new List<SecurityEvent>();
        var speech = Options.Create(new AssistantSpeechOptions { ApiKey = startupKey });
        var writer = CreateWriter(repository, reader, protector, speech, events);
        var uow = new FakeUnitOfWork { OnCommit = () => SetVersion(row, 11u) };
        var service = new AssistantOperationsService(reader, writer, validator, uow, CreateModels(),
            Options.Create(new AssistantOptions()), speech,
            protector, NullLogger<AssistantOperationsService>.Instance, new FakeTimeProvider());
        var request = Valid() with
        {
            Version = row.Version,
            TurnTimeoutSeconds = 240,
            SpeechKeyAction = action,
            SpeechApiKey = action == AssistantKeyAction.Replace ? Candidate : null,
            Reason = reason,
        };
        Assert.True(new UpdateAssistantOperationsRequestValidator().Validate(request).IsValid);

        var result = await service.UpdateAsync(request, TestContext.Current.CancellationToken);

        Assert.True(result.IsSuccess);
        Assert.Equal(1, uow.Commits);
        Assert.Equal(unreadable && action == AssistantKeyAction.Keep, result.Value.IsSpeechKeyUnreadable);
        Assert.Equal(action == AssistantKeyAction.Replace || (action == AssistantKeyAction.Keep && previous.HasSpeechKey),
            result.Value.HasSpeechKey);
        if (action == AssistantKeyAction.Replace) Assert.Equal(Candidate[^4..], result.Value.MaskedSpeechKeySuffix);
        var audit = Assert.Single(events);
        Assert.Equal(SecurityEventType.PlatformSettingsChanged, audit.Type);
        Assert.False(string.IsNullOrWhiteSpace(audit.Reason));
        return audit;
    }

    private static AssistantOperationsWriter CreateWriter(IAssistantSettingsRepository repository,
        IAssistantOperationsReader reader, IAssistantSpeechKeyProtector? protector = null,
        IOptions<AssistantSpeechOptions>? speech = null, List<SecurityEvent>? captured = null)
    {
        var user = InterfaceStub.Of<ICurrentUser>(new()
        {
            ["get_" + nameof(ICurrentUser.Access)] = _ => Access.Platform,
            ["get_" + nameof(ICurrentUser.UserId)] = _ => (Guid?)Guid.CreateVersion7(),
        });
        var events = InterfaceStub.Of<ISecurityEventRepository>(new()
        {
            [nameof(ISecurityEventRepository.Add)] = args =>
            {
                captured?.Add((SecurityEvent)args[0]!);
                return null;
            },
        });
        var requestInfo = InterfaceStub.Of<IRequestInfo>(new()
        {
            ["get_" + nameof(IRequestInfo.IpAddress)] = _ => "127.0.0.1",
        });
        var audit = new AssistantSettingsAuditWriter(user, events, new FakeTimeProvider(), requestInfo);
        return new AssistantOperationsWriter(repository, CreateModels(), protector ?? CreateProtector(canUnprotect: true), audit, reader,
            speech ?? Options.Create(new AssistantSpeechOptions()));
    }

    private static IAssistantSpeechKeyProtector CreateProtector(bool canUnprotect) =>
        InterfaceStub.Of<IAssistantSpeechKeyProtector>(new()
        {
            [nameof(IAssistantSpeechKeyProtector.ProtectSpeech)] = args => System.Text.Encoding.UTF8.GetBytes((string)args[0]!),
            [nameof(IAssistantSpeechKeyProtector.CanUnprotectSpeech)] = _ => canUnprotect,
            [nameof(IAssistantSpeechKeyProtector.UnprotectSpeech)] = _ => canUnprotect
                ? Current : throw new System.Security.Cryptography.CryptographicException(),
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
