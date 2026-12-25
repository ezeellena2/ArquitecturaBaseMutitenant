using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;
using ArquitecturaBaseMultitenant.Application.UnitTests.TestDoubles;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using Microsoft.Extensions.Time.Testing;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.WhatsApp;

/// <summary>
/// El enlace interactivo de la vista oficial de Meta y el presupuesto de 30 s del canal (E14, B7, §6.5, §10, §14 y §16).
/// </summary>
public sealed class WhatsAppFlowPreviewLinkBuilderTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public void Build_adds_interactive_navigate_first_screen_viewer_language_and_double_escapes_percent_without_debug()
    {
        var catalogFieldId = Guid.Parse("11111111-1111-4111-8111-111111111111");
        var yesNoFieldId = Guid.Parse("22222222-2222-4222-8222-222222222222");
        var numberFieldId = Guid.Parse("33333333-3333-4333-8333-333333333333");
        var catalogId = Guid.Parse("aaaaaaaa-aaaa-4aaa-8aaa-aaaaaaaaaaaa");

        var version = new StructuredFormVersion(
            Guid.NewGuid(),
            Guid.NewGuid(),
            Number: 1,
            Prefix: "APP",
            Name: "Aplicación en lote",
            Audience: StructuredFormAudience.Employees,
            SubmitLabel: "Enviar",
            Questions:
            [
                new StructuredFormQuestion(catalogFieldId, StructuredQuestionType.Choice, "Producto", null, true, null, null, null, null, catalogId, null, []),
                new StructuredFormQuestion(yesNoFieldId, StructuredQuestionType.YesNo, "¿Llovió?", null, true, null, null, null, null, null, null, []),
                new StructuredFormQuestion(numberFieldId, StructuredQuestionType.Number, "Dosis", null, true, null, 2, null, null, null, null, []),
            ],
            Titles: [],
            ContentHash: new string('a', 64));

        var samples = new Dictionary<Guid, IReadOnlyList<StructuredSampleOption>>
        {
            [catalogFieldId] =
            [
                new StructuredSampleOption("2 4 D 100%", "Concentración %20 activa"),
            ],
        };

        var url = WhatsAppFlowPreviewLinkBuilder.Build(
            "https://business.facebook.com/wa/manage/flows/99887766/preview/?token=tok_1&debug=true",
            version,
            fieldMapJson: null,
            culture: "en",
            samples);

        Assert.NotNull(url);
        Assert.True(url!.Length <= WhatsAppFlowPreviewLinkBuilder.MaxEscapedUrlLength);
        Assert.DoesNotContain("debug", url, StringComparison.OrdinalIgnoreCase);

        var uri = new Uri(url);
        Assert.Equal("https", uri.Scheme);
        Assert.Equal("business.facebook.com", uri.Host);

        var query = ParseQueryRaw(uri.Query);
        Assert.Equal("tok_1", query["token"]);
        Assert.Equal("true", query["interactive"]);
        Assert.Equal("navigate", query["flow_action"]);
        Assert.False(query.ContainsKey("debug"));

        // Meta decodifica flow_action_payload dos veces: la primera pasa %5Cu0025 a \u0025 y la segunda no falla ni altera %20.
        var firstDecoded = Uri.UnescapeDataString(query["flow_action_payload"]);
        Assert.DoesNotContain("%", firstDecoded, StringComparison.Ordinal);
        Assert.Contains(@"\u0025", firstDecoded, StringComparison.Ordinal);

        var secondDecoded = Uri.UnescapeDataString(firstDecoded);
        using var payload = JsonDocument.Parse(secondDecoded);
        Assert.Equal("FORM", payload.RootElement.GetProperty("screen").GetString());

        var data = payload.RootElement.GetProperty("data");
        var productOptions = data.GetProperty(WhatsAppFlowBuilder.FieldKey(catalogFieldId));
        var option = Assert.Single(productOptions.EnumerateArray());
        Assert.Equal("o1", option.GetProperty("id").GetString());
        Assert.Equal("2 4 D 100%", option.GetProperty("title").GetString());
        Assert.Equal("Concentración %20 activa", option.GetProperty("description").GetString());

        // Textos del sistema en el idioma de quien mira (en).
        var yesNo = data.GetProperty("sys_yes_no");
        Assert.Equal("Yes", yesNo[0].GetProperty("title").GetString());
        Assert.Equal("No", yesNo[1].GetProperty("title").GetString());
    }

    [Fact]
    public void Build_trims_each_catalog_sample_list_uniformly_to_stay_within_6000_escaped_characters()
    {
        var fieldA = Guid.Parse("11111111-1111-4111-8111-111111111111");
        var fieldB = Guid.Parse("22222222-2222-4222-8222-222222222222");
        var catA = Guid.NewGuid();
        var catB = Guid.NewGuid();

        var version = new StructuredFormVersion(
            Guid.NewGuid(),
            Guid.NewGuid(),
            Number: 1,
            Prefix: "PED",
            Name: "Pedido",
            Audience: StructuredFormAudience.Both,
            SubmitLabel: "Enviar",
            Questions:
            [
                new StructuredFormQuestion(fieldA, StructuredQuestionType.Choice, "Insumo A", null, true, null, null, null, null, catA, null, []),
                new StructuredFormQuestion(fieldB, StructuredQuestionType.Choice, "Insumo B", null, true, null, null, null, null, catB, null, []),
            ],
            Titles: [],
            ContentHash: new string('b', 64));

        var longDetail = new string('x', 260) + " 50%";
        IReadOnlyList<StructuredSampleOption> twentyHeavy =
        [
            .. Enumerable.Range(1, 25).Select(i => new StructuredSampleOption($"Opción {i:00} 100%", longDetail)),
        ];

        var samples = new Dictionary<Guid, IReadOnlyList<StructuredSampleOption>>
        {
            [fieldA] = twentyHeavy,
            [fieldB] = twentyHeavy,
        };

        var url = WhatsAppFlowPreviewLinkBuilder.Build(
            "https://business.facebook.com/wa/manage/flows/123456/preview/?token=abcdef",
            version,
            fieldMapJson: null,
            culture: "es-AR",
            samples);

        Assert.NotNull(url);
        Assert.True(url!.Length <= WhatsAppFlowPreviewLinkBuilder.MaxEscapedUrlLength);

        var query = ParseQueryRaw(new Uri(url).Query);
        var payloadJson = Uri.UnescapeDataString(Uri.UnescapeDataString(query["flow_action_payload"]));
        using var payload = JsonDocument.Parse(payloadJson);
        var data = payload.RootElement.GetProperty("data");
        var countA = data.GetProperty(WhatsAppFlowBuilder.FieldKey(fieldA)).GetArrayLength();
        var countB = data.GetProperty(WhatsAppFlowBuilder.FieldKey(fieldB)).GetArrayLength();

        Assert.InRange(countA, 1, 19);
        Assert.Equal(countA, countB);
    }

    [Fact]
    public void Build_omits_empty_data_object_and_rejects_non_business_facebook_hosts()
    {
        var qShort = Guid.NewGuid();
        var staticVersion = new StructuredFormVersion(
            Guid.NewGuid(),
            Guid.NewGuid(),
            Number: 1,
            Prefix: "NOT",
            Name: "Nota",
            Audience: StructuredFormAudience.Employees,
            SubmitLabel: "Enviar",
            Questions:
            [
                new StructuredFormQuestion(qShort, StructuredQuestionType.ShortText, "Comentario", "Opcional", false, 80, null, null, null, null, null, []),
            ],
            Titles: [],
            ContentHash: new string('c', 64));

        var validUrl = WhatsAppFlowPreviewLinkBuilder.Build(
            "https://business.facebook.com/wa/manage/flows/12345/preview",
            staticVersion,
            fieldMapJson: null,
            culture: "es-AR",
            samples: new Dictionary<Guid, IReadOnlyList<StructuredSampleOption>>());

        Assert.NotNull(validUrl);
        var query = ParseQueryRaw(new Uri(validUrl!).Query);
        using var payload = JsonDocument.Parse(Uri.UnescapeDataString(query["flow_action_payload"]));
        Assert.Equal("FORM", payload.RootElement.GetProperty("screen").GetString());
        Assert.False(payload.RootElement.TryGetProperty("data", out _));

        Assert.Null(WhatsAppFlowPreviewLinkBuilder.Build(
            "https://evilfacebook.com/wa/manage/flows/12345/preview",
            staticVersion,
            null,
            "es-AR",
            null));
        Assert.Null(WhatsAppFlowPreviewLinkBuilder.Build(
            "http://business.facebook.com/wa/manage/flows/12345/preview",
            staticVersion,
            null,
            "es-AR",
            null));
    }

    [Fact]
    public async Task Channel_GetPreviewAsync_returns_PreviewUnavailable_after_30s_budget_and_propagates_caller_cancellation()
    {
        var clock = new FakeTimeProvider(new DateTimeOffset(2026, 12, 3, 20, 0, 0, TimeSpan.Zero));
        var versionId = Guid.NewGuid();
        var version = new StructuredFormVersion(
            Guid.NewGuid(),
            versionId,
            Number: 1,
            Prefix: "VIS",
            Name: "Visita",
            Audience: StructuredFormAudience.Both,
            SubmitLabel: "Enviar",
            Questions:
            [
                new StructuredFormQuestion(Guid.NewGuid(), StructuredQuestionType.ShortText, "Cliente", null, true, 80, null, null, null, null, null, []),
            ],
            Titles: [],
            ContentHash: new string('d', 64));
        var built = WhatsAppFlowBuilder.Build(version);

        var binding = new WhatsAppFlowBindingRow(
            Guid.NewGuid(),
            Guid.NewGuid(),
            versionId,
            "waba-1",
            "998877",
            "Visita · v1 · 12345678",
            WhatsAppFlowPublicationStep.Verify,
            WhatsAppFlowBindingState.Published,
            built.Profile,
            built.FlowJsonHash,
            built.FieldMapJson,
            null);

        var hangingClient = new HangingPreviewFlowClient(built.FlowJsonHash);
        var channel = new WhatsAppStructuredFormChannel(
            new SingleAccountChannelReader(),
            new PassThroughProtector(),
            hangingClient,
            new FixedBindingReader([binding]),
            new NoOpFlowPublicationService(),
            InterfaceStub.Of<IWhatsAppFlowSessionReader>([]),
            clock, resolution: null!);

        var request = new StructuredPreviewRequest(
            versionId,
            "es-AR",
            new Dictionary<Guid, IReadOnlyList<StructuredSampleOption>>(),
            version);

        // 1. Meta no responde en 30 s -> se cancela el token interno y devuelve 503 WhatsApp.Flow.PreviewUnavailable.
        var previewTask = channel.GetPreviewAsync(request, Ct);
        await hangingClient.WaitingInPreview.Task;
        clock.Advance(TimeSpan.FromSeconds(30));

        var timedOut = await previewTask;
        Assert.True(timedOut.IsFailure);
        Assert.Equal(WhatsAppErrors.FlowPreviewUnavailableCode, timedOut.Error.Code);

        // 2. Cerrar el diálogo cancela el token del llamador -> propaga OperationCanceledException.
        var hangingForCancel = new HangingPreviewFlowClient(built.FlowJsonHash);
        var cancelChannel = new WhatsAppStructuredFormChannel(
            new SingleAccountChannelReader(),
            new PassThroughProtector(),
            hangingForCancel,
            new FixedBindingReader([binding]),
            new NoOpFlowPublicationService(),
            InterfaceStub.Of<IWhatsAppFlowSessionReader>([]),
            clock, resolution: null!);
        using var dialogCts = new CancellationTokenSource();
        var cancelTask = cancelChannel.GetPreviewAsync(request, dialogCts.Token);
        await hangingForCancel.WaitingInPreview.Task;
        await dialogCts.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => cancelTask);

        // 3. Binding resuelto manualmente con «Salió» sin MetaFlowId -> NotFound (Forms lo traduce a Forms.Preview.NotAvailable).
        var manualBinding = binding with { MetaFlowId = null };
        var noIdChannel = new WhatsAppStructuredFormChannel(
            new SingleAccountChannelReader(),
            new PassThroughProtector(),
            hangingClient,
            new FixedBindingReader([manualBinding]),
            new NoOpFlowPublicationService(),
            InterfaceStub.Of<IWhatsAppFlowSessionReader>([]),
            clock, resolution: null!);
        var notAvailable = await noIdChannel.GetPreviewAsync(request, Ct);
        Assert.True(notAvailable.IsFailure);
        Assert.Equal(ErrorType.NotFound, notAvailable.Error.Type);
    }

    private static Dictionary<string, string> ParseQueryRaw(string rawQuery)
    {
        var map = new Dictionary<string, string>(StringComparer.Ordinal);
        var trimmed = rawQuery.TrimStart('?');
        if (trimmed.Length == 0) return map;
        foreach (var pair in trimmed.Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var eq = pair.IndexOf('=', StringComparison.Ordinal);
            if (eq < 0) map[pair] = string.Empty;
            else map[pair[..eq]] = pair[(eq + 1)..];
        }
        return map;
    }

    private sealed class SingleAccountChannelReader : IWhatsAppChannelReader
    {
        public Task<PagedResult<WhatsAppNumberResponse>> ListOrganizationAsync(WhatsAppNumberListRequest request, DateTime nowUtc, CancellationToken ct) => throw new NotSupportedException();
        public Task<WhatsAppNumberResponse?> FindOrganizationAsync(Guid id, DateTime nowUtc, CancellationToken ct) => throw new NotSupportedException();
        public Task<int> CountOrganizationAsync(WhatsAppNumberStatus? status, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<WhatsAppNumberPendingRow>> ListPaymentMissingAsync(int limit, CancellationToken ct) => throw new NotSupportedException();
        public Task<WhatsAppPlatformNumberRow?> FindPlatformAsync(DateTime nowUtc, CancellationToken ct) => throw new NotSupportedException();
        public Task<WhatsAppPlatformChannelRow?> FindPlatformStateAsync(CancellationToken ct) => throw new NotSupportedException();
        public Task<bool> IsActiveAsync(string phoneNumberId, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<Guid>> ListOrganizationIdsAsync(CancellationToken ct) => throw new NotSupportedException();
        public Task<WhatsAppDueWaitingNoticesRow> FindDueWaitingNoticeTargetsAsync(DateTime nowUtc, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<Guid>> ListOrganizationIdsWithDueBroadcastsAsync(DateTime nowUtc, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<Guid>> ListOrganizationIdsWithDueFlowDeprecationsAsync(DateTime nowUtc, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<WhatsAppTemplateAccountRow>> ListAccountNumbersAsync(string wabaId, CancellationToken ct) => throw new NotSupportedException();
        public Task<WhatsAppInboundChannel?> FindInboundAsync(Guid? channelId, string phoneNumberId, CancellationToken ct) => throw new NotSupportedException();
        public Task<WhatsAppSendingChannelRow?> FindSendingAsync(Guid? channelId, string phoneNumberId, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<WhatsAppTemplateAccountRow>> ListTemplateAccountsAsync(bool platform, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<WhatsAppTemplateAccountRow>>(
                [new WhatsAppTemplateAccountRow(Guid.NewGuid(), "waba-1", [1, 2, 3])]);
        public Task<IReadOnlyList<WhatsAppTemplateAccountRow>> ListPendingTemplateAccountsAsync(IReadOnlyCollection<Guid> organizationsWithMissing, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<Guid>> ListOrganizationsWithMissingTemplatesAsync(CancellationToken ct) => throw new NotSupportedException();
        public Task<bool> HasActiveAccountAsync(string wabaId, CancellationToken ct) => throw new NotSupportedException();
        public Task<WhatsAppWabaOwnerRow?> FindWabaOwnerAsync(string wabaId, CancellationToken ct) => throw new NotSupportedException();
    }

    private sealed class PassThroughProtector : IWhatsAppTokenProtector
    {
        public byte[] Protect(Guid channelId, string secret) => [1];
        public string Unprotect(Guid channelId, byte[] ciphertext) => "valid-token";
        public string? TryUnprotect(Guid channelId, byte[] ciphertext) => "valid-token";
    }

    private sealed class FixedBindingReader(IReadOnlyList<WhatsAppFlowBindingRow> rows) : IWhatsAppFlowBindingReader
    {
        public Task<IReadOnlyList<WhatsAppFlowBindingRow>> ListByPublicationAsync(Guid publicationId, CancellationToken ct) =>
            Task.FromResult(rows);
        public Task<IReadOnlyList<WhatsAppFlowBindingRow>> ListByVersionAsync(Guid versionId, CancellationToken ct) =>
            Task.FromResult(rows);
        public Task<IReadOnlySet<string>> ListPublishedWabaIdsAsync(Guid versionId, CancellationToken ct) =>
            Task.FromResult<IReadOnlySet<string>>(rows.Select(r => r.WabaId).ToHashSet(StringComparer.Ordinal));
        public Task<IReadOnlySet<Guid>> ListPublishedVersionIdsAsync(IReadOnlyCollection<Guid> versionIds, string wabaId, CancellationToken ct) =>
            Task.FromResult<IReadOnlySet<Guid>>(rows.Where(r => r.WabaId == wabaId && versionIds.Contains(r.VersionId)).Select(r => r.VersionId).ToHashSet());
        public Task<WhatsAppFlowBindingRow?> FindPublishedAsync(Guid versionId, string wabaId, CancellationToken ct) =>
            Task.FromResult(rows.FirstOrDefault(r => r.VersionId == versionId && r.WabaId == wabaId));
        public Task<WhatsAppFlowBindingRow?> FindByIdAsync(Guid bindingId, CancellationToken ct) =>
            Task.FromResult(rows.FirstOrDefault(r => r.Id == bindingId));

        public Task<IReadOnlyList<WhatsAppFlowRetirementCheckRow>> ListRetirementPageAsync(Guid? after, int limit, CancellationToken ct) =>
            throw new NotSupportedException();

        public Task<IReadOnlyList<WhatsAppFlowRetirementCheckRow>> ListUnmarkedAsync(IReadOnlyCollection<Guid> versionIds, CancellationToken ct) =>
            throw new NotSupportedException();

        public Task<IReadOnlyList<Guid>> ListOrganizationsWithOpenDeprecationAsync(Guid? after, int limit, CancellationToken ct) =>
            throw new NotSupportedException();

        public Task<IReadOnlyList<WhatsAppFlowRetirementRow>> ListRetirementAsync(IReadOnlyCollection<Guid> versionIds, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<WhatsAppFlowRetirementRow>>([]);
    }

    private sealed class NoOpFlowPublicationService : IWhatsAppFlowPublicationService
    {
        public Task<Result<IReadOnlyList<WhatsAppFlowBindingRow>>> PrepareAsync(Guid publicationId, StructuredFormVersion version, IReadOnlyList<string> wabaIds, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
        public Task<Result> BeginStepAsync(Guid bindingId, WhatsAppFlowPublicationStep step, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
        public Task<Result<WhatsAppFlowStepResult>> CompleteStepAsync(Guid bindingId, WhatsAppFlowStepCompletion completion, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
        public Task<Result> ResolveAsync(Guid publicationId, bool published, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }

    private sealed class HangingPreviewFlowClient(string expectedHash) : IWhatsAppFlowClient
    {
        public TaskCompletionSource WaitingInPreview { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Task<WhatsAppFlowAccountCheckResult> CheckWabaPhonesAsync(string wabaId, string token, CancellationToken ct) =>
            throw new NotSupportedException();
        public Task<WhatsAppFlowCreateResult> CreateAsync(string wabaId, string token, string flowName, CancellationToken ct) =>
            throw new NotSupportedException();
        public Task<WhatsAppFlowUploadResult> UploadFlowJsonAsync(string metaFlowId, string token, byte[] flowJsonUtf8, CancellationToken ct) =>
            throw new NotSupportedException();
        public Task<WhatsAppFlowPublishResult> PublishAsync(string metaFlowId, string token, CancellationToken ct) =>
            throw new NotSupportedException();
        public Task<WhatsAppFlowVerifyResult> VerifyAsync(string wabaId, string metaFlowId, string token, CancellationToken ct) =>
            Task.FromResult(new WhatsAppFlowVerifyResult(WhatsAppFlowHttpOutcome.Success, WhatsAppFlowRemoteStatus.Published, AssetSha256: expectedHash));
        public Task<WhatsAppFlowDeprecationOutcome> DeprecateAsync(string wabaId, string metaFlowId, string flowName, string token, CancellationToken ct) =>
            throw new NotSupportedException();
        public Task<WhatsAppFlowDeprecationCheck> CheckDeprecationAsync(string wabaId, string metaFlowId, string flowName, string token, CancellationToken ct) =>
            throw new NotSupportedException();

        public async Task<WhatsAppFlowPreviewResult> GetPreviewAsync(string metaFlowId, string token, CancellationToken ct)
        {
            WaitingInPreview.TrySetResult();
            await Task.Delay(Timeout.InfiniteTimeSpan, ct);
            return new WhatsAppFlowPreviewResult(WhatsAppFlowHttpOutcome.Uncertain);
        }
    }
}
