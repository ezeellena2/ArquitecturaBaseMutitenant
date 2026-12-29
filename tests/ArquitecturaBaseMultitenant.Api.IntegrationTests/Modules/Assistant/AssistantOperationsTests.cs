using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Assistant;

[Collection(ApiTestGroup.Name)]
public sealed class AssistantOperationsTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Saving_operations_before_general_keeps_general_defaults_and_allows_audio_transcription()
    {
        await using var factory = new ApiFactory();
        await factory.InitializeAsync();
        using var operatorClient = AssistantTestData.Client(factory);
        var operatorAccount = await AccountJourney.RegisterAsync(factory, operatorClient, Ct);
        await PlatformOperators.GrantAsync(factory.Services, operatorAccount.UserId, PlatformOperators.All, Ct);
        await AccountJourney.AuthorizeAsync(operatorClient, "platform", Ct);

        using var admin = new DesignTimeApplicationDbContextFactory().CreateDbContext([]);
        admin.Database.SetConnectionString(factory.AdminConnectionString);
        await admin.Database.ExecuteSqlAsync($"""DELETE FROM platform."AssistantPlatformSettings" """, Ct);

        var generalBefore = await operatorClient.GetFromJsonAsync<PlatformAssistantSettingsResponse>(
            "/api/platform/assistant/settings", AssistantTestData.HttpJson, Ct);
        Assert.NotNull(generalBefore);
        Assert.Equal(0u, generalBefore.Version);

        var operationsBefore = await operatorClient.GetFromJsonAsync<AssistantOperationsResponse>(
            "/api/platform/assistant/operations", AssistantTestData.HttpJson, Ct);
        Assert.NotNull(operationsBefore);
        Assert.Equal(0u, operationsBefore.Version);

        using var saveOperations = await operatorClient.PutAsJsonAsync("/api/platform/assistant/operations",
            Body(operationsBefore) with
            {
                SpeechKeyAction = AssistantKeyAction.Replace,
                SpeechApiKey = "fixture-transcription-secret-5555",
            }, AssistantTestData.HttpJson, Ct);
        Assert.Equal(HttpStatusCode.OK, saveOperations.StatusCode);

        var generalAfter = await operatorClient.GetFromJsonAsync<PlatformAssistantSettingsResponse>(
            "/api/platform/assistant/settings", AssistantTestData.HttpJson, Ct);
        Assert.NotNull(generalAfter);
        Assert.NotEqual(0u, generalAfter.Version);
        Assert.Equal(generalBefore.MonthlyOrganizationBudget, generalAfter.MonthlyOrganizationBudget);
        Assert.Equal(generalBefore.MonthlyPersonalBudget, generalAfter.MonthlyPersonalBudget);
        Assert.Equal(generalBefore.Effort, generalAfter.Effort);
        Assert.Equal(generalBefore.DailyMessageLimit, generalAfter.DailyMessageLimit);
        Assert.Equal(generalBefore.RetentionDays, generalAfter.RetentionDays);
        Assert.Equal(generalBefore.PersonalEnabled, generalAfter.PersonalEnabled);
        Assert.Equal(generalBefore.MaxReplyLength, generalAfter.MaxReplyLength);
        Assert.Equal(generalBefore.MaxRepliesPerDay, generalAfter.MaxRepliesPerDay);
        Assert.Equal(generalBefore.MaxFormOffersPerDay, generalAfter.MaxFormOffersPerDay);
        Assert.Equal(generalBefore.MaxConcurrentTurnsPerOrganization, generalAfter.MaxConcurrentTurnsPerOrganization);
        Assert.Equal(generalBefore.MaxConcurrentPlatformKeyTurns, generalAfter.MaxConcurrentPlatformKeyTurns);
        Assert.Equal(new Money(100m, CurrencyCode.Create(AssistantContractPolicy.BillingCurrency).Value), generalAfter.MonthlyOrganizationBudget);

        // Con el presupuesto mensual en $100 USD (y no $0), una organización puede subir un audio para transcribir.
        using var owner = AssistantTestData.Client(factory);
        var ownerAccount = await AccountJourney.RegisterAsync(factory, owner, Ct);
        var organization = await OrganizationJourney.StageAsync(factory, ownerAccount, "Audio sin General", Ct);
        await AccountJourney.AuthorizeAsync(owner, "business", Ct, organization);
        await AssistantTestData.EnableAsync(factory, organization);
        await AssistantExecutionActorTests.AcceptNoticeAsync(owner, "/api/organization/assistant/notice");

        using var content = new MultipartFormDataContent();
        content.Add(new StringContent(Guid.NewGuid().ToString("D")), "requestId");
        var bytes = new ByteArrayContent(AssistantAudioTests.Webm(7));
        bytes.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
        content.Add(bytes, "file", "grabacion.bin");
        using var upload = new HttpRequestMessage(HttpMethod.Post, "/api/organization/assistant/audio") { Content = content };
        upload.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString("D"));
        using var uploadResponse = await owner.SendAsync(upload, Ct);
        Assert.Equal(HttpStatusCode.Accepted, uploadResponse.StatusCode);
    }

    [Fact]
    public async Task Saved_policy_is_live_across_scopes_credential_is_write_only_and_stale_version_is_rejected()
    {
        await using var factory = new ApiFactory();
        await factory.InitializeAsync();
        var evaluated = factory.Services.GetRequiredService<IAssistantProviderCatalog>().InitialModels[0].ProviderModelId;
        using var host = factory.WithWebHostBuilder(builder => builder.UseSetting("Speech:OpenAI:ApiKey", "fixture-startup-key-1111")
            .UseSetting("Assistant:Channel:ProviderModelId", evaluated));
        using var client = host.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        var account = await AccountJourney.RegisterAsync(factory, client, Ct);
        await PlatformOperators.GrantAsync(factory.Services, account.UserId, PlatformOperators.All, Ct);
        await AccountJourney.AuthorizeAsync(client, "platform", Ct);
        var original = await client.GetFromJsonAsync<AssistantOperationsResponse>("/api/platform/assistant/operations", AssistantTestData.HttpJson, Ct);
        Assert.NotNull(original);
        Assert.True(original.HasSpeechKey);
        Assert.False(original.HasStoredPolicy);
        // Evaluado por tarea: solo WhatsApp tiene un modelo calificado en el arranque de esta prueba.
        Assert.NotNull(original.EvaluatedChannelModelId);
        Assert.Null(original.EvaluatedAuthoringModelId);
        Assert.Null(original.EvaluatedDocumentModelId);
        const string key = "fixture-transcription-secret-7890";
        var body = Body(original) with { SpeechKeyAction = AssistantKeyAction.Replace, SpeechApiKey = key, TurnTimeoutSeconds = 240 };
        using var response = await client.PutAsJsonAsync("/api/platform/assistant/operations", body, AssistantTestData.HttpJson, Ct);
        var text = await response.Content.ReadAsStringAsync(Ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.DoesNotContain(key, text, StringComparison.Ordinal);
        var saved = JsonSerializer.Deserialize<AssistantOperationsResponse>(text, AssistantTestData.HttpJson)!;
        Assert.True(saved.HasSpeechKey);
        Assert.True(saved.HasStoredPolicy);
        Assert.Equal(original.EvaluatedChannelModelId, saved.EvaluatedChannelModelId);
        Assert.False(saved.IsSpeechKeyUnreadable);
        Assert.Equal("7890", saved.MaskedSpeechKeySuffix);
        Assert.Equal(240, saved.TurnTimeoutSeconds);
        Assert.NotEqual(original.Version, saved.Version);

        using (var separate = factory.Services.CreateScope())
        {
            var reader = separate.ServiceProvider.GetRequiredService<IAssistantOperationsReader>();
            Assert.Equal(240, (await reader.ReadAsync(Ct)).TurnTimeoutSeconds);
            var row = await separate.ServiceProvider.GetRequiredService<ApplicationDbContext>().Set<AssistantPlatformSettings>().AsNoTracking().SingleAsync(Ct);
            Assert.NotNull(row.EncryptedSpeechApiKey);
            Assert.DoesNotContain(key, Encoding.UTF8.GetString(row.EncryptedSpeechApiKey), StringComparison.Ordinal);
            var evidence = await separate.ServiceProvider.GetRequiredService<ApplicationDbContext>().SecurityEvents.AsNoTracking()
                .Where(item => item.ActorId == account.UserId).Select(item => item.Changes).ToArrayAsync(Ct);
            Assert.All(evidence, item => Assert.DoesNotContain("7890", item, StringComparison.Ordinal));
            // El primer guardado se compara con lo que regía al arrancar: entra en vigencia y cambian la duración del turno y la clave.
            using var changes = JsonDocument.Parse(Assert.Single(evidence, item => item.Contains("assistant.turnTimeoutSeconds", StringComparison.Ordinal)));
            Assert.Equal(original.TurnTimeoutSeconds, changes.RootElement.GetProperty("assistant.turnTimeoutSeconds").GetProperty("before").GetInt32());
            Assert.Equal(["assistant.operationsInForce", "assistant.speechKeyChanged", "assistant.turnTimeoutSeconds"],
                changes.RootElement.EnumerateObject().Select(item => item.Name).Order(StringComparer.Ordinal));
        }
        using var stale = await client.PutAsJsonAsync("/api/platform/assistant/operations", Body(original), AssistantTestData.HttpJson, Ct);
        Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);

        using var clear = await client.PutAsJsonAsync("/api/platform/assistant/operations", Body(saved) with { SpeechKeyAction = AssistantKeyAction.Clear }, AssistantTestData.HttpJson, Ct);
        Assert.Equal(HttpStatusCode.OK, clear.StatusCode);
        var cleared = await clear.Content.ReadFromJsonAsync<AssistantOperationsResponse>(AssistantTestData.HttpJson, Ct);
        Assert.False(cleared!.HasSpeechKey);
        Assert.Null(cleared.MaskedSpeechKeySuffix);
    }

    [Fact]
    public async Task An_unreadable_speech_key_is_reported_without_failing_and_saved_settings_block_the_schema_rollback()
    {
        await using var factory = ApiFactory.ForSchemaMigration();
        await factory.InitializeAsync();
        using var client = AssistantTestData.Client(factory);
        var account = await AccountJourney.RegisterAsync(factory, client, Ct);
        await PlatformOperators.GrantAsync(factory.Services, account.UserId, PlatformOperators.All, Ct);
        await AccountJourney.AuthorizeAsync(client, "platform", Ct);
        const string uri = "/api/platform/assistant/operations";
        var original = await client.GetFromJsonAsync<AssistantOperationsResponse>(uri, AssistantTestData.HttpJson, Ct);
        using var stored = await client.PutAsJsonAsync(uri, Body(original!) with
        { SpeechKeyAction = AssistantKeyAction.Replace, SpeechApiKey = "fixture-transcription-secret-7890" }, AssistantTestData.HttpJson, Ct);
        Assert.Equal(HttpStatusCode.OK, stored.StatusCode);
        using var admin = new DesignTimeApplicationDbContextFactory().CreateDbContext([]);
        admin.Database.SetConnectionString(factory.AdminConnectionString);
        byte[] damaged = [1, 2, 3];
        Assert.Equal(1, await admin.Database.ExecuteSqlAsync($"""UPDATE platform."AssistantPlatformSettings" SET "EncryptedSpeechApiKey" = {damaged}""", Ct));

        var unreadable = await client.GetFromJsonAsync<AssistantOperationsResponse>(uri, AssistantTestData.HttpJson, Ct);
        Assert.True(unreadable!.IsSpeechKeyUnreadable);
        using var replaced = await client.PutAsJsonAsync(uri, Body(unreadable) with
        { SpeechKeyAction = AssistantKeyAction.Replace, SpeechApiKey = "fixture-transcription-secret-4321" }, AssistantTestData.HttpJson, Ct);
        Assert.Equal(HttpStatusCode.OK, replaced.StatusCode);
        var repaired = await replaced.Content.ReadFromJsonAsync<AssistantOperationsResponse>(AssistantTestData.HttpJson, Ct);
        Assert.False(repaired!.IsSpeechKeyUnreadable);

        var refusal = await Assert.ThrowsAsync<PostgresException>(() =>
            admin.GetService<IMigrator>().MigrateAsync("20261222231257_FormCatalogContinuity", Ct));
        Assert.Equal(PostgresErrorCodes.RaiseException, refusal.SqlState);
        Assert.Equal("Cannot lose assistant operation settings", refusal.MessageText);
    }

    [Fact]
    public async Task Business_identity_cannot_read_or_write_platform_operations()
    {
        await using var factory = new ApiFactory();
        await factory.InitializeAsync();
        using var client = AssistantTestData.Client(factory);
        await AccountJourney.RegisterAsync(factory, client, Ct);
        using var read = await client.GetAsync("/api/platform/assistant/operations", Ct);
        Assert.Equal(HttpStatusCode.Forbidden, read.StatusCode);
        using var write = await client.PutAsJsonAsync("/api/platform/assistant/operations", Body(AssistantOperationsResponse.Default), AssistantTestData.HttpJson, Ct);
        Assert.Equal(HttpStatusCode.Forbidden, write.StatusCode);
    }

    [Fact]
    public async Task An_operator_without_the_configuration_permission_cannot_read_or_change_operations()
    {
        await using var factory = new ApiFactory();
        await factory.InitializeAsync();
        using var client = AssistantTestData.Client(factory);
        var account = await AccountJourney.RegisterAsync(factory, client, Ct);
        await PlatformOperators.GrantAsync(factory.Services, account.UserId, PlatformOperators.Reduced, Ct);
        await AccountJourney.AuthorizeAsync(client, "platform", Ct);
        using var read = await client.GetAsync("/api/platform/assistant/operations", Ct);
        Assert.Equal(HttpStatusCode.Forbidden, read.StatusCode);
        using var write = await client.PutAsJsonAsync("/api/platform/assistant/operations", Body(AssistantOperationsResponse.Default), AssistantTestData.HttpJson, Ct);
        Assert.Equal(HttpStatusCode.Forbidden, write.StatusCode);
    }

    private static UpdateAssistantOperationsRequest Body(AssistantOperationsResponse value) => new()
    {
        Version = value.Version,
        AuthoringModelId = value.AuthoringModelId,
        ChannelModelId = value.ChannelModelId,
        DocumentModelId = value.DocumentModelId,
        SpeechModel = value.SpeechModel,
        TurnTimeoutSeconds = value.TurnTimeoutSeconds,
        ProviderTimeoutSeconds = value.ProviderTimeoutSeconds,
        UploadConcurrencyLimit = value.UploadConcurrencyLimit,
        UploadQueueLimit = value.UploadQueueLimit,
        UploadQueuePerOrganization = value.UploadQueuePerOrganization,
        UploadBodyTimeoutSeconds = value.UploadBodyTimeoutSeconds,
        SpeechKeyAction = AssistantKeyAction.Keep,
        Reason = "Verify live assistant operations",
    };
}
