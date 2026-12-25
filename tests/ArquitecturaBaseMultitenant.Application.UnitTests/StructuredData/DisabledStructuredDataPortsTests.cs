using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Infrastructure;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.StructuredData;

/// <summary>
/// Comprueba las cuatro implementaciones apagadas de los puertos neutrales de datos estructurados (E14, §7 y B2),
/// su registro con <c>TryAdd</c> y que los modelos con valores o nombres no los impriman en <c>ToString</c> (§16).
/// </summary>
public sealed class DisabledStructuredDataPortsTests
{
    [Fact]
    public async Task Disabled_form_source_is_unavailable_and_returns_empty_results()
    {
        using var provider = BuildProvider();
        using var scope = provider.CreateScope();
        var source = scope.ServiceProvider.GetRequiredService<IStructuredFormSource>();
        var ct = TestContext.Current.CancellationToken;
        var recipient = StructuredRecipient.Member(Guid.NewGuid());
        var page = new PageProbe { Page = 2, PageSize = 15 };

        Assert.False(await source.IsAvailableAsync(ct));

        var list = await source.ListSendableAsync(recipient, page, ct);
        Assert.Empty(list.Items);
        Assert.Equal(2, list.Page);
        Assert.Equal(15, list.PageSize);
        Assert.Equal(0, list.TotalCount);

        var sendable = await source.FindSendableAsync(recipient, Guid.NewGuid(), Guid.NewGuid(), ct);
        Assert.Null(sendable);

        // Sin el módulo, ninguna versión está retirada y el canal no depreca nada (E17).
        var retired = await source.FilterRetiredAsync([Guid.NewGuid(), Guid.NewGuid()], ct);
        Assert.Empty(retired);
        Assert.Equal(StructuredRetiredVersions.None, await source.ListRetiredVersionsAsync(Guid.NewGuid(), null, 200, ct));
    }

    [Fact]
    public async Task Disabled_form_channel_allows_design_checks_and_rejects_channel_operations_as_unavailable()
    {
        using var provider = BuildProvider();
        using var scope = provider.CreateScope();
        var channel = scope.ServiceProvider.GetRequiredService<IStructuredFormChannel>();
        var ct = TestContext.Current.CancellationToken;
        var version = SampleVersion();

        Assert.False(channel.IsAvailable);
        Assert.False(await channel.HasConnectedNumberAsync(ct));
        Assert.False(await channel.HasAccountWithoutFlowAsync(version.VersionId, ct));

        var check = channel.Check(version);
        Assert.True(check.IsValid);
        Assert.Empty(check.Issues);

        var published = await channel.PublishAsync(new StructuredPublicationRequest(Guid.NewGuid(), version), ct);
        Assert.Equal(StructuredPublicationState.Failed, published.State);
        Assert.False(published.RequiresReview);
        Assert.Null(published.FlowName);
        Assert.NotNull(published.ErrorCode);
        Assert.Empty(published.Issues);
        Assert.Null(published.NextCheckAtUtc);

        var publication = await channel.GetPublicationAsync(Guid.NewGuid(), ct);
        Assert.Equal(StructuredPublicationState.Failed, publication.State);
        Assert.False(publication.RequiresReview);
        Assert.Null(publication.FlowName);
        Assert.Equal(published.ErrorCode, publication.ErrorCode);

        var resolved = await channel.ResolvePublicationAsync(Guid.NewGuid(), published: true, ct);
        Assert.True(resolved.IsFailure);
        Assert.Equal(ErrorType.ServiceUnavailable, resolved.Error.Type);

        var preview = await channel.GetPreviewAsync(
            new StructuredPreviewRequest(version.VersionId, "es-AR", new Dictionary<Guid, IReadOnlyList<StructuredSampleOption>>()),
            ct);
        Assert.True(preview.IsFailure);
        Assert.Equal(ErrorType.ServiceUnavailable, preview.Error.Type);

        // Sin canal no hay envíos abiertos ni Flows que retirar (E17).
        var retirement = await channel.GetRetirementAsync([version.VersionId, Guid.NewGuid()], ct);
        Assert.Empty(retirement);
    }

    [Fact]
    public async Task Disabled_record_sink_returns_definite_rejection_error_so_session_becomes_rejected()
    {
        using var provider = BuildProvider();
        using var scope = provider.CreateScope();
        var sink = scope.ServiceProvider.GetRequiredService<IStructuredRecordSink>();
        var ct = TestContext.Current.CancellationToken;
        var capture = new StructuredRecordCapture(
            "wamid.sample",
            Guid.NewGuid(),
            Guid.NewGuid(),
            StructuredRecipient.Contact(Guid.NewGuid()),
            new DateTime(2026, 12, 3, 16, 0, 0, DateTimeKind.Utc),
            []);

        var result = await sink.CaptureAsync(capture, ct);

        Assert.True(result.IsFailure);
        Assert.Equal(ErrorType.Conflict, result.Error.Type);
    }

    [Fact]
    public async Task Disabled_record_source_returns_empty_cards()
    {
        using var provider = BuildProvider();
        using var scope = provider.CreateScope();
        var source = scope.ServiceProvider.GetRequiredService<IStructuredRecordSource>();
        var ct = TestContext.Current.CancellationToken;

        var cards = await source.ReadAsync([Guid.NewGuid()], "es-AR", ct);

        Assert.Empty(cards);
    }

    [Fact]
    public async Task Disabled_ports_respect_argument_validation_and_cancellation()
    {
        using var provider = BuildProvider();
        using var scope = provider.CreateScope();
        var formSource = scope.ServiceProvider.GetRequiredService<IStructuredFormSource>();
        var formChannel = scope.ServiceProvider.GetRequiredService<IStructuredFormChannel>();
        var recordSink = scope.ServiceProvider.GetRequiredService<IStructuredRecordSink>();
        var recordSource = scope.ServiceProvider.GetRequiredService<IStructuredRecordSource>();

        await Assert.ThrowsAsync<ArgumentNullException>(() =>
            formSource.ListSendableAsync(null!, new PageProbe(), CancellationToken.None));
        await Assert.ThrowsAsync<ArgumentNullException>(() =>
            formSource.ListSendableAsync(StructuredRecipient.Member(Guid.NewGuid()), null!, CancellationToken.None));
        Assert.Throws<ArgumentNullException>(() => formChannel.Check(null!));
        await Assert.ThrowsAsync<ArgumentNullException>(() => formChannel.PublishAsync(null!, CancellationToken.None));
        await Assert.ThrowsAsync<ArgumentNullException>(() => formChannel.GetPreviewAsync(null!, CancellationToken.None));
        await Assert.ThrowsAsync<ArgumentNullException>(() => formSource.FilterRetiredAsync(null!, CancellationToken.None));
        await Assert.ThrowsAsync<ArgumentNullException>(() => formChannel.GetRetirementAsync(null!, CancellationToken.None));
        await Assert.ThrowsAsync<ArgumentNullException>(() => recordSink.CaptureAsync(null!, CancellationToken.None));
        await Assert.ThrowsAsync<ArgumentNullException>(() => recordSource.ReadAsync(null!, "es-AR", CancellationToken.None));
        await Assert.ThrowsAsync<ArgumentException>(() => recordSource.ReadAsync([], " ", CancellationToken.None));

        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => formSource.IsAvailableAsync(cts.Token));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => formChannel.HasConnectedNumberAsync(cts.Token));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => formSource.FilterRetiredAsync([], cts.Token));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => formSource.ListRetiredVersionsAsync(Guid.NewGuid(), null, 200, cts.Token));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => formChannel.GetRetirementAsync([], cts.Token));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            recordSink.CaptureAsync(
                new StructuredRecordCapture("wamid.1", Guid.NewGuid(), Guid.NewGuid(),
                    StructuredRecipient.Member(Guid.NewGuid()),
                    new DateTime(2026, 12, 3, 16, 0, 0, DateTimeKind.Utc), []),
                cts.Token));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => recordSource.ReadAsync([], "es-AR", cts.Token));
    }

    [Fact]
    public async Task TryAdd_preserves_an_existing_registration_and_allows_later_module_override()
    {
        var preRegistered = new ServiceCollection();
        preRegistered.AddScoped<IStructuredFormSource, ActiveFormSourceProbe>();
        preRegistered.AddStructuredData();
        await using (var provider = preRegistered.BuildServiceProvider())
        using (var scope = provider.CreateScope())
        {
            var source = scope.ServiceProvider.GetRequiredService<IStructuredFormSource>();
            Assert.IsType<ActiveFormSourceProbe>(source);
            Assert.True(await source.IsAvailableAsync(TestContext.Current.CancellationToken));
        }

        var postRegistered = new ServiceCollection();
        postRegistered.AddStructuredData();
        postRegistered.AddScoped<IStructuredFormSource, ActiveFormSourceProbe>();
        await using (var provider = postRegistered.BuildServiceProvider())
        using (var scope = provider.CreateScope())
        {
            var source = scope.ServiceProvider.GetRequiredService<IStructuredFormSource>();
            Assert.IsType<ActiveFormSourceProbe>(source);
        }
    }

    [Fact]
    public void Section_titles_use_start_index_and_models_with_values_or_names_redact_to_string()
    {
        var fieldId = Guid.NewGuid();
        var titleId = Guid.NewGuid();
        var choiceId = Guid.NewGuid();
        var catalogId = Guid.NewGuid();
        var itemId = Guid.NewGuid();
        var version = SampleVersion(fieldId, titleId, choiceId, start: 2);

        Assert.Equal(2, Assert.Single(version.Titles).Start);
        var issue = new StructuredFormIssue(FieldId: null, TitleId: titleId, ChoiceId: null, Path: "titles.0.text", Code: "WhatsApp.Flow.TextTooLong", Limit: 80, Length: 95);
        Assert.Equal(titleId, issue.TitleId);

        const string secret = "DatoSensibleSecreto-998877";
        object[] models =
        [
            new StructuredQuestionChoice(choiceId, secret),
            new StructuredFormQuestion(fieldId, StructuredQuestionType.ShortText, secret, secret, true, 80, null, null, null, null, null, []),
            new StructuredSectionTitle(titleId, secret, 0),
            version with { Name = secret, SubmitLabel = secret },
            new StructuredPublicationRequest(Guid.NewGuid(), version with { Name = secret }),
            new StructuredPublicationResult(StructuredPublicationState.Published, false, secret, null, []),
            new StructuredSampleOption(secret, secret),
            new StructuredPreviewRequest(version.VersionId, "es-AR", new Dictionary<Guid, IReadOnlyList<StructuredSampleOption>>
            {
                [fieldId] = [new StructuredSampleOption(secret, secret)],
            }),
            new StructuredPreview("https://business.facebook.com/wa/manage/flows/" + secret, new DateTime(2026, 12, 3, 17, 0, 0, DateTimeKind.Utc)),
            new StructuredOfferedOption(new StructuredCatalogItemRef(catalogId, itemId), secret, secret, secret, secret),
            new StructuredOptionCount(fieldId, secret, 3),
            new StructuredOfferProblem(fieldId, secret, "Forms.Offer.NoOptions"),
            new StructuredFormChoice(version.DefinitionId, version.VersionId, 1, secret, "VIS", 1, [], []),
            new StructuredSendableForm(version with { Name = secret }, new Dictionary<Guid, IReadOnlyList<StructuredOfferedOption>>(), []),
            new StructuredChosenOption(itemId, secret, catalogId, secret, secret, secret),
            new StructuredCapturedValue(fieldId, Text: secret),
            new StructuredRecordCapture(secret, version.DefinitionId, version.VersionId, StructuredRecipient.Member(Guid.NewGuid()),
                new DateTime(2026, 12, 3, 16, 0, 0, DateTimeKind.Utc), [new StructuredCapturedValue(fieldId, Text: secret)]),
            new StructuredRecordCardValue(fieldId, secret, StructuredQuestionType.ShortText, secret, [secret], secret, secret, secret),
            new StructuredRecordCard(Guid.NewGuid(), "VIS-000001", secret, true, [new StructuredRecordCardValue(fieldId, secret, StructuredQuestionType.ShortText, secret)]),
            new StructuredRecordReceipt(Guid.NewGuid(), 1, "VIS-000001",
                new StructuredRecordCard(Guid.NewGuid(), "VIS-000001", secret, false, null)),
        ];

        foreach (var model in models)
            Assert.DoesNotContain(secret, model.ToString()!, StringComparison.Ordinal);
    }

    private static ServiceProvider BuildProvider()
    {
        var services = new ServiceCollection();
        services.AddStructuredData();
        return services.BuildServiceProvider();
    }

    private static StructuredFormVersion SampleVersion(Guid? fieldId = null, Guid? titleId = null, Guid? choiceId = null, int start = 0) =>
        new(
            Guid.NewGuid(),
            Guid.NewGuid(),
            1,
            "VIS",
            "Visita a cliente",
            StructuredFormAudience.Customers,
            "Enviar",
            [
                new StructuredFormQuestion(
                    fieldId ?? Guid.NewGuid(),
                    StructuredQuestionType.Choice,
                    "Motivo",
                    null,
                    true,
                    null,
                    null,
                    null,
                    null,
                    null,
                    null,
                    [new StructuredQuestionChoice(choiceId ?? Guid.NewGuid(), "Consulta")]),
            ],
            [new StructuredSectionTitle(titleId ?? Guid.NewGuid(), "Datos de la visita", start)],
            new string('a', 64));

    private sealed class ActiveFormSourceProbe : IStructuredFormSource
    {
        public Task<bool> IsAvailableAsync(CancellationToken ct) => Task.FromResult(true);

        public Task<PagedResult<StructuredFormChoice>> ListSendableAsync(StructuredRecipient recipient, PagedRequest page, CancellationToken ct) =>
            Task.FromResult(PagedResult.Empty<StructuredFormChoice>(page));

        public Task<StructuredSendableForm?> FindSendableAsync(StructuredRecipient recipient, Guid definitionId, Guid versionId, CancellationToken ct) =>
            Task.FromResult<StructuredSendableForm?>(null);

        public Task<IReadOnlyList<Guid>> FilterRetiredAsync(IReadOnlyCollection<Guid> versionIds, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<Guid>>([]);

        public Task<StructuredRetiredVersions> ListRetiredVersionsAsync(Guid definitionId, Guid? after, int limit, CancellationToken ct) =>
            Task.FromResult(StructuredRetiredVersions.None);
    }

    private sealed record PageProbe : PagedRequest;
}
