using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Common.Validation;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.ReferenceData;
using ArquitecturaBaseMultitenant.Application.Models.Tenancy;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Configuration;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Validation;
using ArquitecturaBaseMultitenant.Application.Services.Features;
using ArquitecturaBaseMultitenant.Application.UnitTests.TestDoubles;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.Users;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.Assistant;

public sealed partial class AssistantSettingsTests
{
    [Fact]
    public async Task Authoring_selects_the_qualified_model_with_the_same_own_key_and_limits()
    {
        const string authoringModelId = "fixture-authoring";
        var fixture = new Fixture(authoringModelId);
        var authoringModel = fixture.Model with
        {
            Id = Guid.CreateVersion7(),
            ProviderModelId = authoringModelId,
            Technical = fixture.Model.Technical! with { MaxOutputTokens = AssistantTechnicalLimits.AuthoringMaxOutputTokens },
        };
        fixture.ExtraModels.Add(authoringModel);
        fixture.Organization = new(AssistantMode.OwnKey, fixture.Model.Id, AssistantEffort.Low, 8, fixture.Price, 30, true, "1234", 1);

        var ct = TestContext.Current.CancellationToken;
        var normal = await fixture.Policy.ResolveAsync(ct);
        var authoring = await fixture.Policy.ResolveAuthoringAsync(ct);
        Assert.Equal(fixture.Model.Id, normal.Value.Model.Id);
        Assert.Equal(authoringModel.Id, authoring.Value.Model.Id);
        Assert.Equal(AssistantMode.OwnKey, authoring.Value.Mode);
        Assert.Equal(normal.Value.DailyMessageLimit, authoring.Value.DailyMessageLimit);
        Assert.Equal(normal.Value.MonthlyBudget, authoring.Value.MonthlyBudget);
    }

    [Fact]
    public async Task Own_key_uses_live_platform_retention_without_changing_its_own_limits()
    {
        var fixture = new Fixture();
        fixture.Organization = new(AssistantMode.OwnKey, fixture.Model.Id, AssistantEffort.Low, 8, fixture.Price, 30, true, "1234", 1);
        fixture.Platform = fixture.Platform with { RetentionDays = 45, DailyMessageLimit = 70 };
        var resolved = await fixture.Policy.ResolveAsync(TestContext.Current.CancellationToken);
        Assert.True(resolved.IsSuccess);
        Assert.Equal(45, resolved.Value.RetentionDays);
        Assert.Equal(8, resolved.Value.DailyMessageLimit);
        Assert.Equal(fixture.Price, resolved.Value.MonthlyBudget);
    }

    [Fact]
    public void Budget_above_storage_capacity_is_rejected_by_both_validators()
    {
        var amount = new Money(1_000_000_000_000m, CurrencyCode.Create("USD").Value);
        var modelId = Guid.CreateVersion7();
        var normal = new Money(100m, amount.Currency);
        var organization = new UpdateOrganizationAssistantSettingsRequest(AssistantMode.OwnKey, modelId, AssistantEffort.Low, 50, normal, AssistantKeyAction.Keep, null, 1);
        var platform = new UpdatePlatformAssistantSettingsRequest(modelId, [modelId], AssistantEffort.Low, 50, normal, normal, false, 30, AssistantKeyAction.Keep, null, 1);
        var organizationValidator = new UpdateOrganizationAssistantSettingsRequestValidator();
        var platformValidator = new UpdatePlatformAssistantSettingsRequestValidator();
        Assert.True(organizationValidator.Validate(organization).IsValid);
        Assert.True(platformValidator.Validate(platform).IsValid);
        Assert.Contains(organizationValidator.Validate(organization with { MonthlyBudget = amount }).Errors, error => error.PropertyName == "MonthlyBudget");
        Assert.Contains(platformValidator.Validate(platform with { MonthlyOrganizationBudget = amount }).Errors, error => error.PropertyName == "MonthlyOrganizationBudget");
        Assert.Contains(platformValidator.Validate(platform with { MonthlyPersonalBudget = amount }).Errors, error => error.PropertyName == "MonthlyPersonalBudget");
        // ADR 0060: omitting monthlyPersonalBudget from an older client remains valid and preserves the configured value.
        Assert.True(platformValidator.Validate(platform with { MonthlyPersonalBudget = null }).IsValid);
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(1, true)]
    [InlineData(30, true)]
    [InlineData(31, false)]
    public void Home_conversations_are_kept_from_one_to_thirty_days(int days, bool valid)
    {
        var modelId = Guid.CreateVersion7();
        var budget = new Money(100m, CurrencyCode.Create("USD").Value);
        var request = new UpdatePlatformAssistantSettingsRequest(modelId, [modelId], AssistantEffort.Low, 50, budget, budget, false, days, AssistantKeyAction.Keep, null, 1);
        var result = new UpdatePlatformAssistantSettingsRequestValidator().Validate(request);
        Assert.Equal(valid, result.IsValid);
        if (!valid) Assert.Contains(result.Errors, error => error.PropertyName == "RetentionDays");
    }

    [Theory]
    [InlineData(0, 50, "MaxConcurrentTurnsPerOrganization")]
    [InlineData(201, 50, "MaxConcurrentTurnsPerOrganization")]
    [InlineData(10, 0, "MaxConcurrentPlatformKeyTurns")]
    [InlineData(10, 2001, "MaxConcurrentPlatformKeyTurns")]
    [InlineData(1, 1, null)]
    [InlineData(200, 2000, null)]
    public void Queries_at_a_time_stay_within_their_range(int perOrganization, int platformKey, string? invalid)
    {
        // KAN-708: los dos topes de Plataforma de las consultas a la vez.
        var modelId = Guid.CreateVersion7();
        var budget = new Money(100m, CurrencyCode.Create("USD").Value);
        var request = new UpdatePlatformAssistantSettingsRequest(modelId, [modelId], AssistantEffort.Low, 50, budget, budget, false, 30, AssistantKeyAction.Keep, null, 1)
        { MaxConcurrentTurnsPerOrganization = perOrganization, MaxConcurrentPlatformKeyTurns = platformKey };
        var result = new UpdatePlatformAssistantSettingsRequestValidator().Validate(request);
        Assert.Equal(invalid is null, result.IsValid);
        if (invalid is not null) Assert.Contains(result.Errors, error => error.PropertyName == invalid);
    }

    [Fact]
    public void Provider_tariffs_preserve_subcent_values_but_reject_loss_of_six_digit_precision()
    {
        var currency = CurrencyCode.Create("USD").Value;
        var valid = new CreateAssistantModelRequest("Prueba", AssistantProvider.Anthropic, "fixture-model", new(0.125m, currency), new(2m, currency), true, Technical());
        var create = new CreateAssistantModelRequestValidator();
        Assert.True(create.Validate(valid).IsValid);
        Assert.False(create.Validate(valid with { InputPricePerMillion = new(0.1234567m, currency) }).IsValid);
        var update = new UpdateAssistantModelRequestValidator();
        Assert.False(update.Validate(new UpdateAssistantModelRequest("Prueba", AssistantProvider.Anthropic, "fixture-model", new(1m, currency), new(0.1234567m, currency), true, 1, Technical())).IsValid);
    }
    [Fact]
    public async Task Missing_key_returns_not_configured_and_later_live_settings_are_revalidated()
    {
        var fixture = new Fixture();
        fixture.Platform = fixture.Platform with { HasKey = false };
        Assert.Equal(AssistantErrors.SettingsNotConfigured, (await fixture.Policy.ResolveAsync(TestContext.Current.CancellationToken)).Error);
        fixture.Platform = fixture.Platform with { HasKey = true };
        Assert.True((await fixture.Policy.ResolveAsync(TestContext.Current.CancellationToken)).IsSuccess);
        fixture.Platform = fixture.Platform with { AllowedModelIds = [] };
        Assert.Equal(AssistantErrors.ModelNotAllowed, (await fixture.Policy.ResolveAsync(TestContext.Current.CancellationToken)).Error);
    }

    [Fact]
    public async Task Own_key_revocation_recipient_loss_and_key_loss_never_fall_back_to_platform_funding()
    {
        var fixture = new Fixture();
        fixture.Organization = new(AssistantMode.OwnKey, fixture.Model.Id, AssistantEffort.Low, 8, fixture.Price, 30, true, "1234", 1);
        var initial = await fixture.Policy.ResolveAsync(TestContext.Current.CancellationToken);
        Assert.Equal(AssistantMode.OwnKey, initial.Value.Mode);
        Assert.Equal(8, initial.Value.DailyMessageLimit);
        fixture.AllowOwn = false;
        Assert.Equal(AssistantErrors.SettingsOwnKeyNotAllowed, (await fixture.Policy.ResolveAsync(TestContext.Current.CancellationToken)).Error);
        fixture.AllowOwn = true;
        fixture.Recipient = false;
        Assert.Equal(AssistantErrors.SettingsAlertRecipientRequired, (await fixture.Policy.ResolveAsync(TestContext.Current.CancellationToken)).Error);
        fixture.Recipient = true;
        fixture.Organization = fixture.Organization with { HasKey = false };
        Assert.Equal(AssistantErrors.SettingsNotConfigured, (await fixture.Policy.ResolveAsync(TestContext.Current.CancellationToken)).Error);
    }

    [Fact]
    public async Task Active_compatible_is_independent_of_platform_allow_list_and_revoked_model_is_blocked()
    {
        var fixture = new Fixture();
        fixture.Platform = fixture.Platform with { AllowedModelIds = [] };
        fixture.Organization = new(AssistantMode.OwnKey, fixture.Model.Id, AssistantEffort.Low, 50, fixture.Price, 30, true, "1234", 1);
        Assert.True((await fixture.Policy.ResolveAsync(TestContext.Current.CancellationToken)).IsSuccess);
        fixture.Model = fixture.Model with { IsActive = false };
        Assert.Equal(AssistantErrors.ModelNotAllowed, (await fixture.Policy.ResolveAsync(TestContext.Current.CancellationToken)).Error);
        fixture.Model = fixture.Model with { IsActive = true, ProviderModelId = "unknown-reference", Technical = null };
        Assert.Equal(AssistantErrors.ModelNotAllowed, (await fixture.Policy.ResolveAsync(TestContext.Current.CancellationToken)).Error);
    }

    // B13 (0064 §6 y §7): la clave ilegible y el proveedor desconocido frenan antes de reservar, y cada uno ve lo que arregla.
    [Theory]
    [InlineData(AssistantMode.PlatformKey)]
    [InlineData(AssistantMode.OwnKey)]
    public async Task An_unreadable_saved_key_stops_the_turn_before_reserving_without_calling_the_provider(AssistantMode mode)
    {
        var ct = TestContext.Current.CancellationToken;
        Fixture Funded(AssistantMode? unreadable)
        {
            var fixture = new Fixture();
            if (mode == AssistantMode.OwnKey) fixture.Organization = new(AssistantMode.OwnKey, fixture.Model.Id, AssistantEffort.Low, 8, fixture.Price, 30, true, "1234", 1);
            if (unreadable is { } funding) fixture.Unreadable.Add(funding);
            return fixture;
        }
        Assert.True((await Funded(null).Policy.ResolveAsync(ct)).IsSuccess);
        Assert.Equal(AssistantErrors.ProviderKeyUnreadable, (await Funded(mode).Policy.ResolveAsync(ct)).Error);
        // The other funding's key is not probed: an organization's own key never decides the platform's.
        var other = mode == AssistantMode.OwnKey ? AssistantMode.PlatformKey : AssistantMode.OwnKey;
        Assert.True((await Funded(other).Policy.ResolveAsync(ct)).IsSuccess);
    }

    [Fact]
    public async Task A_provider_this_version_does_not_know_pauses_its_own_key_organization_and_every_platform_key_user()
    {
        var ct = TestContext.Current.CancellationToken;
        var own = new Fixture();
        own.Organization = new(AssistantMode.OwnKey, own.Model.Id, AssistantEffort.Low, 8, own.Price, 30, true, "1234", 1);
        own.Providers[own.Model.Id] = "FutureProvider";
        Assert.Equal(AssistantErrors.ProviderUnsupportedProvider, (await own.Policy.ResolveAsync(ct)).Error);
        Assert.True((await own.Builder.BuildAsync(ct)).UnsupportedProvider);

        // With the platform key the saved provider is the default model's: an organization that chose a known model also pauses.
        var platform = new Fixture();
        var future = Guid.CreateVersion7();
        platform.Platform = platform.Platform with { DefaultModelId = future, AllowedModelIds = [platform.Model.Id, future] };
        platform.Organization = new(AssistantMode.PlatformKey, platform.Model.Id, AssistantEffort.Low, 50, null, 30, false, null, 1);
        platform.Providers[future] = "FutureProvider";
        Assert.Equal(AssistantErrors.ProviderUnsupportedProvider, (await platform.Policy.ResolveAsync(ct)).Error);
        var organization = await platform.Builder.BuildAsync(ct);
        Assert.False(organization.UnsupportedProvider);
        Assert.Equal(AssistantErrors.ProviderPlatformUnavailableCode, organization.ProviderIssue);
        Assert.True((await platform.Builder.BuildPlatformAsync(ct)).UnsupportedProvider);
        Assert.False((await new Fixture().Builder.BuildPlatformAsync(ct)).UnsupportedProvider);
    }

    [Fact]
    public async Task Each_settings_screen_shows_the_issue_its_owner_fixes_according_to_who_pays()
    {
        var ct = TestContext.Current.CancellationToken;
        var fixture = new Fixture();
        fixture.Platform = fixture.Platform with { ProviderIssue = AssistantErrors.ProviderCredentialRejectedCode };
        // Platform key: the operator sees the rejected key; the organization only learns that the platform is on it.
        Assert.Equal(AssistantErrors.ProviderCredentialRejectedCode, (await fixture.Builder.BuildPlatformAsync(ct)).ProviderIssue);
        Assert.Equal(AssistantErrors.ProviderPlatformUnavailableCode, (await fixture.Builder.BuildAsync(ct)).ProviderIssue);
        // Own key: the owner sees the issue of their key, never the platform's.
        fixture.Organization = new(AssistantMode.OwnKey, fixture.Model.Id, AssistantEffort.Low, 8, fixture.Price, 30, true, "1234", 1, AssistantErrors.ProviderLimitedCode);
        Assert.Equal(AssistantErrors.ProviderLimitedCode, (await fixture.Builder.BuildAsync(ct)).ProviderIssue);
        fixture.Organization = fixture.Organization with { ProviderIssueCode = null };
        Assert.Null((await fixture.Builder.BuildAsync(ct)).ProviderIssue);
        // An unreadable key is probed when reading, for whoever configures it.
        var unreadable = new Fixture { Organization = fixture.Organization };
        unreadable.Unreadable.Add(AssistantMode.OwnKey);
        Assert.Equal(AssistantErrors.ProviderKeyUnreadableCode, (await unreadable.Builder.BuildAsync(ct)).ProviderIssue);
        var platformUnreadable = new Fixture();
        platformUnreadable.Unreadable.Add(AssistantMode.PlatformKey);
        Assert.Equal(AssistantErrors.ProviderKeyUnreadableCode, (await platformUnreadable.Builder.BuildPlatformAsync(ct)).ProviderIssue);
        Assert.Equal(AssistantErrors.ProviderPlatformUnavailableCode, (await platformUnreadable.Builder.BuildAsync(ct)).ProviderIssue);
        var healthy = new Fixture();
        Assert.Null((await healthy.Builder.BuildAsync(ct)).ProviderIssue);
        Assert.Null((await healthy.Builder.BuildPlatformAsync(ct)).ProviderIssue);
    }

    [Theory]
    [InlineData(AssistantErrors.ProviderCredentialRejectedCode, AssistantKeyFunding.PlatformKey, Access.Business, AssistantErrors.ProviderPlatformUnavailableCode)]
    [InlineData(AssistantErrors.ProviderLimitedCode, AssistantKeyFunding.PlatformKey, Access.Consumer, AssistantErrors.ProviderPlatformUnavailableCode)]
    [InlineData(AssistantErrors.ProviderKeyUnreadableCode, AssistantKeyFunding.PlatformKey, Access.Business, AssistantErrors.ProviderPlatformUnavailableCode)]
    [InlineData(AssistantErrors.ProviderUnsupportedProviderCode, AssistantKeyFunding.PlatformKey, Access.Consumer, AssistantErrors.ProviderPlatformUnavailableCode)]
    [InlineData(AssistantErrors.ProviderCredentialRejectedCode, AssistantKeyFunding.PlatformKey, Access.Platform, AssistantErrors.ProviderCredentialRejectedCode)]
    [InlineData(AssistantErrors.ProviderCredentialRejectedCode, AssistantKeyFunding.OwnKey, Access.Business, AssistantErrors.ProviderCredentialRejectedCode)]
    [InlineData(AssistantErrors.ProviderKeyUnreadableCode, AssistantKeyFunding.OwnKey, Access.Business, AssistantErrors.ProviderKeyUnreadableCode)]
    [InlineData(AssistantErrors.ProviderModelRejectedCode, AssistantKeyFunding.PlatformKey, Access.Business, AssistantErrors.ProviderModelRejectedCode)]
    [InlineData(AssistantErrors.ProviderRejectedCode, AssistantKeyFunding.PlatformKey, Access.Business, AssistantErrors.ProviderRejectedCode)]
    [InlineData(AssistantErrors.ProviderUncertainCode, AssistantKeyFunding.PlatformKey, Access.Consumer, AssistantErrors.ProviderUncertainCode)]
    [InlineData(AssistantErrors.ProviderUnavailableCode, AssistantKeyFunding.PlatformKey, Access.Business, AssistantErrors.ProviderUnavailableCode)]
    public void The_person_sees_the_failure_that_who_pays_lets_them_act_on(string code, AssistantKeyFunding funding, Access access, string shown) =>
        Assert.Equal(shown, AssistantProviderIssuePolicy.Shown(code, funding, access));

    [Fact]
    public void Only_what_the_configuration_owner_fixes_is_recorded_in_their_settings()
    {
        Assert.Equal([AssistantErrors.ProviderCredentialRejectedCode, AssistantErrors.ProviderLimitedCode, AssistantErrors.ProviderModelRejectedCode,
            AssistantErrors.ProviderUnavailableCode], AssistantErrors.ProviderFailureCodes.Where(AssistantProviderIssuePolicy.IsRecorded));
        Assert.Null(AssistantProviderIssuePolicy.Shown(null, AssistantKeyFunding.PlatformKey, Access.Business));
        var row = AssistantOrganizationProviderIssue.Create();
        var at = new DateTime(2026, 11, 25, 3, 0, 0, DateTimeKind.Utc);
        Assert.True(row.Record(AssistantErrors.ProviderLimitedCode, at));
        Assert.False(row.Record(AssistantErrors.ProviderLimitedCode, at.AddMinutes(1)));
        Assert.Equal(at, row.AtUtc);
        Assert.True(row.Record(null, at));
        Assert.Null(row.AtUtc);
        var platform = AssistantPlatformProviderIssue.Create();
        Assert.Equal(AssistantPlatformSettings.SingletonId, platform.Id);
        Assert.True(platform.Record(AssistantErrors.ProviderCredentialRejectedCode, at));
        Assert.True(platform.Record(null, at));
        Assert.False(platform.Record(null, at));
        Assert.Throws<ArgumentException>(() => platform.Record(AssistantErrors.ProviderLimitedCode, DateTime.SpecifyKind(at, DateTimeKind.Unspecified)));
    }

    [Fact]
    public async Task Key_validation_receives_the_chosen_model_and_propagates_provider_model_rejection_without_opening_a_transaction()
    {
        var ct = TestContext.Current.CancellationToken;
        var fixture = new Fixture();
        var chosenModel = fixture.Model with { Id = Guid.CreateVersion7(), Name = "Elegido", ProviderModelId = "claude-chosen" };
        fixture.ExtraModels.Add(chosenModel);
        var clients = new RecordingChatClientFactory(AssistantErrors.ProviderModelRejected);
        var uow = new FakeUnitOfWork();
        var service = fixture.CreateService(clients, uow);

        var orgResult = await service.UpdateOrganizationAsync(new UpdateOrganizationAssistantSettingsRequest(
            AssistantMode.OwnKey, chosenModel.Id, AssistantEffort.Low, 20, fixture.Price, AssistantKeyAction.Replace, "isolated-own-key", 1), ct);
        Assert.True(orgResult.IsFailure);
        Assert.Equal(AssistantErrors.ProviderModelRejectedCode, orgResult.Error.Code);
        Assert.Equal(chosenModel.Id, clients.LastModelId);
        Assert.Equal(0, uow.Transactions);

        var platformResult = await service.UpdatePlatformAsync(new UpdatePlatformAssistantSettingsRequest(
            chosenModel.Id, [fixture.Model.Id, chosenModel.Id], AssistantEffort.Low, 50, fixture.Price, fixture.Price, false, 30, AssistantKeyAction.Replace, "isolated-platform-key", 1), ct);
        Assert.True(platformResult.IsFailure);
        Assert.Equal(AssistantErrors.ProviderModelRejectedCode, platformResult.Error.Code);
        Assert.Equal(chosenModel.Id, clients.LastModelId);
        Assert.Equal(0, uow.Transactions);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Explicit_task_selection_does_not_require_duplicate_chat_allowlisting_but_never_authorizes_ordinary_chat(bool stored)
    {
        var fixture = new Fixture(useOperational: true);
        fixture.Model = fixture.Model with
        {
            Technical = fixture.Model.Technical! with { MaxOutputTokens = AssistantTechnicalLimits.AuthoringMaxOutputTokens },
        };
        fixture.Platform = fixture.Platform with { AllowedModelIds = [] };
        fixture.Operations = new() { HasStoredPolicy = stored, AuthoringModelId = fixture.Model.Id };
        var ct = TestContext.Current.CancellationToken;

        var authoring = await fixture.Policy.ResolveAuthoringAsync(ct);
        var ordinary = await fixture.Policy.ResolveAsync(ct);

        Assert.Equal(stored, authoring.IsSuccess);
        if (!stored) Assert.Equal(AssistantErrors.ModelNotAllowed, authoring.Error);
        Assert.True(ordinary.IsFailure);
        Assert.Equal(AssistantErrors.ModelNotAllowed, ordinary.Error);
    }

    [Theory]
    [InlineData(false, false, true)]
    [InlineData(false, true, true)]
    [InlineData(true, false, true)]
    public async Task Tasks_without_an_explicit_model_use_the_general_model_even_before_the_first_save(
        bool stored, bool startup, bool available)
    {
        var fixture = new Fixture(useOperational: true);
        fixture.Model = fixture.Model with
        {
            Technical = fixture.Model.Technical! with { MaxOutputTokens = AssistantTechnicalLimits.AuthoringMaxOutputTokens },
        };
        fixture.Operations = new() { HasStoredPolicy = stored };

        var tasks = await fixture.ReadTasksAsync(startup ? fixture.Model.ProviderModelId : null, TestContext.Current.CancellationToken);

        Assert.Equal([available, available, available], tasks);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task Authoring_inherits_the_current_platform_or_B2B_model_without_a_task_override(bool ownKey, bool stored)
    {
        var fixture = new Fixture(useOperational: true);
        fixture.Model = fixture.Model with
        {
            Technical = fixture.Model.Technical! with { MaxOutputTokens = AssistantTechnicalLimits.AuthoringMaxOutputTokens },
        };
        var expected = fixture.Model;
        if (ownKey)
        {
            expected = fixture.Model with { Id = Guid.NewGuid(), ProviderModelId = "organization-model" };
            fixture.ExtraModels.Add(expected);
            fixture.Providers[expected.Id] = nameof(AssistantProvider.Anthropic);
            fixture.Organization = new(AssistantMode.OwnKey, expected.Id, AssistantEffort.Low, 8, fixture.Price, 30, true, "1234", 1);
        }
        fixture.Operations = new() { HasStoredPolicy = stored };
        var ct = TestContext.Current.CancellationToken;
        var ordinary = await fixture.Policy.ResolveAsync(ct);
        var authoring = await fixture.Policy.ResolveAuthoringAsync(ct);
        Assert.True(authoring.IsSuccess);
        Assert.Equal(expected.Id, authoring.Value.Model.Id);
        Assert.Equal(ordinary.Value.Mode, authoring.Value.Mode);
        Assert.Equal(ordinary.Value.MonthlyBudget, authoring.Value.MonthlyBudget);
        var inheritedTasks = await fixture.ReadTasksAsync(null, ct, expected.Id);
        Assert.Equal([true, true, true], inheritedTasks);

        var changed = expected with { Id = Guid.NewGuid(), ProviderModelId = "changed-model" };
        fixture.ExtraModels.Add(changed);
        fixture.Providers[changed.Id] = nameof(AssistantProvider.Anthropic);
        if (ownKey) fixture.Organization = fixture.Organization! with { ModelId = changed.Id };
        else fixture.Platform = fixture.Platform with { DefaultModelId = changed.Id, AllowedModelIds = [changed.Id] };
        Assert.Equal(changed.Id, (await fixture.Policy.ResolveAuthoringAsync(ct)).Value.Model.Id);
        var changedTasks = await fixture.ReadTasksAsync(null, ct, changed.Id);
        Assert.Equal([true, true, true], changedTasks);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Inheriting_a_model_never_bypasses_Platform_allowlisting(bool stored)
    {
        var fixture = new Fixture(useOperational: true);
        fixture.Model = fixture.Model with
        {
            Technical = fixture.Model.Technical! with { MaxOutputTokens = AssistantTechnicalLimits.AuthoringMaxOutputTokens },
        };
        fixture.Platform = fixture.Platform with { AllowedModelIds = [] };
        fixture.Operations = new() { HasStoredPolicy = stored };
        var ct = TestContext.Current.CancellationToken;
        Assert.Equal(AssistantErrors.ModelNotAllowed, (await fixture.Policy.ResolveAuthoringAsync(ct)).Error);
        var tasks = await fixture.ReadTasksAsync(null, ct);
        Assert.Equal([false, false, false], tasks);
    }

    [Fact]
    public async Task Incompatible_inherited_authoring_model_does_not_silently_select_another_model()
    {
        var fixture = new Fixture(useOperational: true);
        fixture.ExtraModels.Add(fixture.Model with
        {
            Id = Guid.NewGuid(),
            Technical = fixture.Model.Technical! with { MaxOutputTokens = AssistantTechnicalLimits.AuthoringMaxOutputTokens },
        });
        var ct = TestContext.Current.CancellationToken;
        Assert.True((await fixture.Policy.ResolveAsync(ct)).IsSuccess);
        Assert.Equal(AssistantErrors.ModelNotAllowed, (await fixture.Policy.ResolveAuthoringAsync(ct)).Error);
    }

    internal static AssistantModelTechnicalRequest Technical() => new(true, true, true, true, true,
        [AssistantEffort.Low, AssistantEffort.Medium, AssistantEffort.High], 100000, 4096,
        new(0.125m, CurrencyCode.Create("USD").Value), new(0.2m, CurrencyCode.Create("USD").Value), new(0.01m, CurrencyCode.Create("USD").Value), null);

    private sealed class Fixture : IAssistantSettingsReader, IAssistantModelReader, ITenantAdminReader, ITenantContext, ICurrentUser, IAssistantKeyProtector, IAssistantOperationsReader
    {
        public HashSet<AssistantMode> Unreadable { get; } = [];
        public Dictionary<Guid, string> Providers { get; } = [];
        public AssistantSettingsBuilder Builder { get; }
        public Money Price { get; } = new(100m, CurrencyCode.Create("USD").Value);
        public AssistantModelPriceResponse Model { get; set; }
        public List<AssistantModelPriceResponse> ExtraModels { get; } = [];
        public PlatformAssistantSettingsResponse Platform { get; set; }
        public AssistantOrganizationSettingsRow? Organization { get; set; }
        public bool AllowOwn { get; set; } = true;
        public bool Recipient { get; set; } = true;
        public AssistantConfigurationPolicy Policy { get; }
        public AssistantOperationsResponse Operations { get; set; } = AssistantOperationsResponse.Default;
        public Fixture(string? authoringModelId = null, bool useOperational = false)
        {
            Model = new(Guid.CreateVersion7(), "Fixture", AssistantProvider.Anthropic, "fixture-model", Price, Price, true, 1, AssistantModelReferenceBuilder.ToResponse(AssistantModelReferenceBuilder.ToDomain(Technical())));
            Platform = new(Model.Id, [Model.Id], AssistantEffort.Low, 50, Price, Price, false, 30, true, "0000", 1);
            var connection = new AssistantConnectionPolicy(this, this, this);
            var limits = new ModuleLimitResolver([new AssistantModuleLimitContributor(this)]);
            var options = Options.Create(new AssistantOptions { Authoring = new AssistantAuthoringOptions { ProviderModelId = authoringModelId } });
            Policy = new(this, this, this, this, this, connection, limits, new AssistantAuthoringModelPolicy(options, useOperational ? this : null));
            Builder = new(this, this, this, this, connection, limits, TestDoubles.InterfaceStub.Of<ArquitecturaBaseMultitenant.Application.Interfaces.Services.IFeatureService>([]), options);
        }
        public Task<AssistantOperationsResponse> ReadAsync(CancellationToken ct) => Task.FromResult(Operations);
        public Task<string?> ReadSpeechKeyAsync(CancellationToken ct) => Task.FromResult<string?>(null);
        public Task<bool> IsSpeechKeyUnreadableAsync(CancellationToken ct) => Task.FromResult(false);
        public void Invalidate() { }
        /// <summary>WhatsApp, documentos y armado por WhatsApp, con los modelos de arranque dados o sin ninguno.</summary>
        public async Task<bool[]> ReadTasksAsync(string? startupModelId, CancellationToken ct, Guid? expectedModelId = null)
        {
            var options = Options.Create(new AssistantOptions
            {
                Channel = new() { ProviderModelId = startupModelId, AuthoringQualifiedProviderModelId = startupModelId },
                Documents = new() { ProviderModelId = startupModelId },
            });
            var policy = new AssistantChannelModelPolicy(this, this, this, this, new AssistantConnectionPolicy(this, this, this),
                new ModuleLimitResolver([new AssistantModuleLimitContributor(this)]), options, new AssistantAuthoringModelPolicy(options, this));
            var results = new[] { await policy.ResolveAsync(ct), await policy.ResolveDocumentAsync(ct), await policy.ResolveAuthoringAsync(ct) };
            if (expectedModelId is { } id)
                foreach (var result in results)
                {
                    Assert.True(result.IsSuccess);
                    Assert.Equal(id, result.Value.Binding.ModelId);
                }
            return results.Select(result => result.IsSuccess).ToArray();
        }
        public Guid? UserId { get; } = Guid.CreateVersion7();
        public Access? Access => Domain.Users.Access.Business;
        public Guid? TenantId { get; } = Guid.CreateVersion7();
        public TenantKind? TenantKind => Domain.Tenancy.TenantKind.Business;
        public Guid RequiredTenantId => TenantId!.Value;
        public Task<bool> IsPersonalEnabledAsync(CancellationToken ct) => Task.FromResult(Platform.PersonalEnabled);
        public Task<PlatformAssistantSettingsResponse> FindPlatformAsync(CancellationToken ct) => Task.FromResult(Platform);
        public Task<AssistantOrganizationSettingsRow?> FindOrganizationAsync(CancellationToken ct) => Task.FromResult(Organization);
        public Task<AssistantPolicyResponse> FindPolicyAsync(Guid tenantId, CancellationToken ct) => Task.FromResult(new AssistantPolicyResponse(AllowOwn, 1));
        public Task<AssistantKeyMaterial> FindPlatformKeyAsync(CancellationToken ct) => Task.FromResult(new AssistantKeyMaterial([(byte)AssistantMode.PlatformKey], "0000", true));
        public Task<AssistantKeyMaterial> FindOrganizationKeyAsync(CancellationToken ct) => Task.FromResult(new AssistantKeyMaterial([(byte)AssistantMode.OwnKey], "1234", true));
        public Task<string?> FindProviderAsync(Guid modelId, CancellationToken ct) =>
            Task.FromResult(Providers.TryGetValue(modelId, out var provider) ? provider : modelId == Model.Id ? nameof(AssistantProvider.Anthropic) : null);
        public byte[] ProtectPlatform(string key) => throw new NotSupportedException();
        public string UnprotectPlatform(byte[] ciphertext) => throw new NotSupportedException();
        public byte[] ProtectOrganization(string key) => throw new NotSupportedException();
        public string UnprotectOrganization(byte[] ciphertext) => throw new NotSupportedException();
        public bool CanUnprotectPlatform(byte[] ciphertext) => !Unreadable.Contains((AssistantMode)ciphertext[0]);
        public bool CanUnprotectOrganization(byte[] ciphertext) => !Unreadable.Contains((AssistantMode)ciphertext[0]);
        public Task<IReadOnlyList<AssistantModelPriceResponse>> ListAllAsync(CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<AssistantModelPriceResponse>>([Model, .. ExtraModels]);
        public AssistantSettingsService CreateService(IChatClientFactory clients, IUnitOfWork unitOfWork)
        {
            var limits = new ModuleLimitResolver([new AssistantModuleLimitContributor(this)]);
            return new(this, Builder, null!, new AssistantSettingsSelectionPolicy(this), clients, new UsdCatalog(),
                unitOfWork, new PassingValidator(), new FakeTimeProvider(new DateTimeOffset(2026, 11, 28, 12, 0, 0, TimeSpan.Zero)),
                limits, this, NullLogger<AssistantSettingsService>.Instance);
        }
        public Task<PagedResult<AssistantModelPriceResponse>> ListAsync(AssistantModelListRequest request, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<ActiveTenantAdminEmail>> ListActiveVerifiedEmailRecipientsAsync(Guid tenantId, CancellationToken ct) => Task.FromResult<IReadOnlyList<ActiveTenantAdminEmail>>(Recipient ? [new(UserId!.Value, Email.Create("owner@example.test").Value)] : []);
        public Task<IReadOnlyList<Guid>> ListOwnedBusinessTenantIdsAsync(Guid userId, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<Guid>> ListOwnedOpenTenantIdsAsync(Guid userId, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<Guid>> ListOwnedWithEmailManagedByAsync(Guid managerTenantId, CancellationToken ct) => throw new NotSupportedException();
        public Task<int> CountOtherActiveOwnersAsync(Guid tenantId, Guid userId, CancellationToken ct) => throw new NotSupportedException();
    }

    private sealed class RecordingChatClientFactory(Result outcome) : IChatClientFactory
    {
        public Guid? LastModelId { get; private set; }
        public Task<Result<IChatClient>> CreateAsync(CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<Result> ValidateKeyAsync(string key, Guid modelId, CancellationToken cancellationToken)
        {
            LastModelId = modelId;
            return Task.FromResult(outcome);
        }
    }

    private sealed class PassingValidator : IRequestValidator
    {
        public Task<ValidationError?> ValidateAsync<TRequest>(TRequest request, CancellationToken cancellationToken) => Task.FromResult<ValidationError?>(null);
    }

    private sealed class UsdCatalog : ICurrencyCatalog
    {
        private static readonly CurrencyCatalogEntry Usd = new("USD", "840", 2, "US$", true, 1, []);
        public Task<IReadOnlyList<CurrencyCatalogEntry>> ListAsync(CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<CurrencyCatalogEntry>>([Usd]);
        public Task<CurrencyCatalogEntry?> FindAsync(string code, CancellationToken cancellationToken) => Task.FromResult<CurrencyCatalogEntry?>(code == "USD" ? Usd : null);
    }
}
