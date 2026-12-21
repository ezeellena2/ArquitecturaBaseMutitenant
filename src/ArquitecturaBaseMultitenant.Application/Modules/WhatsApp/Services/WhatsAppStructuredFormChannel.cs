using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

/// <summary>
/// Implementación WhatsApp de <see cref="IStructuredFormChannel"/> (E14, §6.4, §7, §14 y B6): comprueba límites puros en UTF-16, publica
/// cada versión sellada en todas las cuentas WABA vigentes commiteando <c>InFlight</c> antes de cada POST y verifica sin repetir ante dudas.
/// Dice también, de cada versión, sus envíos abiertos y en qué va el retiro de sus Flows (E17, B12).
/// </summary>
internal sealed class WhatsAppStructuredFormChannel(
    IWhatsAppAccountReader channels,
    IWhatsAppTokenProtector protector,
    IWhatsAppFlowClient client,
    IWhatsAppFlowBindingReader bindingReader,
    IWhatsAppFlowPublicationService publicationService,
    IWhatsAppFlowSessionReader sessionReader,
    TimeProvider clock,
    ITenantContext? tenantContext = null,
    IMessageQueue? messageQueue = null) : IStructuredFormChannel
{
    public static readonly TimeSpan PreviewTimeout = TimeSpan.FromSeconds(30);
    private const string PreviewNotAvailableCode = "StructuredData.Preview.NotAvailable";

    public bool IsAvailable => true;

    public async Task<bool> HasConnectedNumberAsync(CancellationToken ct)
    {
        var accounts = await channels.ListTemplateAccountsAsync(platform: false, ct);
        return accounts.Count > 0;
    }

    public async Task<bool> HasAccountWithoutFlowAsync(Guid versionId, CancellationToken ct)
    {
        var accounts = await channels.ListTemplateAccountsAsync(platform: false, ct);
        if (accounts.Count == 0) return false;

        var publishedWabas = await bindingReader.ListPublishedWabaIdsAsync(versionId, ct);
        return accounts.Any(account => !publishedWabas.Contains(account.WabaId));
    }

    public StructuredFormCheck Check(StructuredFormVersion version)
    {
        var check = WhatsAppFlowBuilder.CheckPublishedProfile(version);
        var dependentLists = version.Questions.Select((question, index) => (question, index))
            .Where(item => item.question.Filters?.Any(filter => filter.SourceFieldId is not null) == true)
            .Select(item => new StructuredFormIssue(item.question.FieldId, null, null, $"questions.{item.index}",
                WhatsAppErrors.FlowDependentListNotSupportedCode)).ToArray();

        var extraLocations = version.Questions.Select((question, index) => (question, index))
            .Where(item => item.question.Type == StructuredQuestionType.Location).Skip(1)
            .Select(item => new StructuredFormIssue(item.question.FieldId, null, null, $"questions.{item.index}",
                WhatsAppErrors.FlowTooManyLocationsCode));
        return check with { Issues = [.. check.Issues, .. dependentLists, .. extraLocations] };
    }

    public async Task<StructuredPublicationResult> PublishAsync(StructuredPublicationRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);

        var accounts = await channels.ListTemplateAccountsAsync(platform: false, ct);
        if (accounts.Count == 0) return await WithoutAccountsAsync(request.PublicationId, ct);

        var distinctAccounts = accounts.DistinctBy(row => row.WabaId, StringComparer.Ordinal).ToDictionary(row => row.WabaId, StringComparer.Ordinal);
        var built = WhatsAppFlowBuilder.BuildPublishedProfile(request.Version);
        var flowName = WhatsAppFlowBuilder.BuildFlowName(request.Version.Name, request.Version.Number, request.PublicationId);

        var prepared = await publicationService.PrepareAsync(request.PublicationId, request.Version, [.. distinctAccounts.Keys], ct);
        if (prepared.IsFailure)
        {
            return new StructuredPublicationResult(StructuredPublicationState.Failed, false, flowName, prepared.Error.Code, []);
        }

        var outcomes = new List<BindingExecutionOutcome>(prepared.Value.Count);
        WhatsAppBuiltFlow? earlierProfile = null;
        WhatsAppBuiltFlow? priorPrefill = null;
        foreach (var binding in prepared.Value)
        {
            if (!distinctAccounts.TryGetValue(binding.WabaId, out var account)
                || protector.TryUnprotect(account.ChannelId, account.EncryptedToken) is not { Length: > 0 } token)
            {
                outcomes.Add(await WithoutAccountAsync(binding, ct));
                continue;
            }

            if (binding.Profile == WhatsAppFlowLimits.DocumentProfile && built.Profile != binding.Profile)
            {
                await publicationService.CompleteStepAsync(binding.Id,
                    new WhatsAppFlowStepCompletion(binding.Step, WhatsAppFlowBindingState.Failed, ErrorCode: WhatsAppErrors.FlowProviderRejectedCode), ct);
                outcomes.Add(new BindingExecutionOutcome(WhatsAppFlowBindingState.Failed, true, false, WhatsAppErrors.FlowProviderRejectedCode, []));
                continue;
            }

            var wireFlow = binding.Profile == built.Profile ? built : binding.Profile == WhatsAppFlowLimits.PrefillProfile
                ? priorPrefill ??= WhatsAppFlowBuilder.BuildPublishedProfile(request.Version with { ReadsDocuments = false, DocumentAttachmentFieldId = null })
                : earlierProfile ??= WhatsAppFlowBuilder.Build(request.Version);
            outcomes.Add(await ExecuteBindingAsync(binding, token, wireFlow, ct));
        }

        return AggregateOutcomes(flowName, outcomes);
    }

    public async Task<StructuredPublicationResult> GetPublicationAsync(Guid publicationId, CancellationToken ct)
    {
        var bindings = await bindingReader.ListByPublicationAsync(publicationId, ct);
        if (bindings.Count == 0)
        {
            return new StructuredPublicationResult(StructuredPublicationState.Failed, false, null, WhatsAppErrors.FlowProviderRejectedCode, []);
        }

        var flowName = bindings[0].FlowName;
        var accounts = (await channels.ListTemplateAccountsAsync(platform: false, ct))
            .DistinctBy(row => row.WabaId, StringComparer.Ordinal)
            .ToDictionary(row => row.WabaId, StringComparer.Ordinal);

        var outcomes = new List<BindingExecutionOutcome>(bindings.Count);
        foreach (var binding in bindings)
        {
            if (binding.State == WhatsAppFlowBindingState.Published)
            {
                outcomes.Add(new BindingExecutionOutcome(WhatsAppFlowBindingState.Published, false, false, null, []));
                continue;
            }

            if (binding.State == WhatsAppFlowBindingState.Failed)
            {
                outcomes.Add(new BindingExecutionOutcome(WhatsAppFlowBindingState.Failed, false, false, binding.ErrorCode, []));
                continue;
            }

            // §6.4 y lección 2: nunca repite un POST ni adopta un Create incierto por nombre.
            if (string.IsNullOrWhiteSpace(binding.MetaFlowId))
            {
                await publicationService.CompleteStepAsync(binding.Id,
                    new WhatsAppFlowStepCompletion(binding.Step, WhatsAppFlowBindingState.Uncertain, ErrorCode: binding.ErrorCode), ct);
                outcomes.Add(new BindingExecutionOutcome(WhatsAppFlowBindingState.Uncertain, RequiresReview: true, IsPending: false, binding.ErrorCode, []));
                continue;
            }

            // Sin la cuenta o sin su token la consulta no puede decidir nunca: pasa a revisión en lugar de repetirse para siempre (§6.4).
            if (!accounts.TryGetValue(binding.WabaId, out var account)
                || protector.TryUnprotect(account.ChannelId, account.EncryptedToken) is not { Length: > 0 } token)
            {
                outcomes.Add(new BindingExecutionOutcome(WhatsAppFlowBindingState.Uncertain, RequiresReview: true, IsPending: false,
                    WhatsAppErrors.FlowAccountUnavailableCode, []));
                continue;
            }

            outcomes.Add(await VerifyBindingAsync(binding, token, WhatsAppFlowBuilder.ReadSealedChildTargets(binding), ct));
        }

        return AggregateOutcomes(flowName, outcomes);
    }

    public Task<Result> ResolvePublicationAsync(Guid publicationId, bool published, CancellationToken ct) =>
        publicationService.ResolveAsync(publicationId, published, ct);

    public Task ScheduleRetirementCheckAsync(CancellationToken ct) =>
        messageQueue is not null && tenantContext?.TenantId is { } tenantId && tenantId != Guid.Empty
            ? messageQueue.SendAsync(new CheckWhatsAppFlowDeprecation(tenantId), ct)
            : Task.CompletedTask;

    /// <summary>
    /// De cada versión pedida con un Flow publicado, sumado entre sus WABA: los envíos abiertos, el último vencimiento y en qué va su
    /// deprecación. Dos consultas por pedido, fuera de toda transacción; un deprecado ya no tiene sesiones y no se le preguntan.
    /// </summary>
    public async Task<IReadOnlyList<StructuredRetirementState>> GetRetirementAsync(IReadOnlyCollection<Guid> versionIds,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(versionIds);
        if (versionIds.Count == 0) return [];
        var bindings = await bindingReader.ListRetirementAsync(versionIds, ct);
        if (bindings.Count == 0) return [];

        Guid[] live = [.. bindings.Where(row => row.DeprecationState != WhatsAppFlowDeprecationState.Deprecated).Select(row => row.BindingId)];
        var open = live.Length == 0
            ? new Dictionary<Guid, WhatsAppFlowOpenSessionsRow>()
            : (await sessionReader.ListOpenSessionsAsync(live, clock.GetUtcNow().UtcDateTime, ct)).ToDictionary(row => row.BindingId);
        return [.. bindings.GroupBy(row => row.VersionId).Select(version => RetirementOf(version.Key, [.. version], open))];
    }

    private static StructuredRetirementState RetirementOf(Guid versionId, WhatsAppFlowRetirementRow[] bindings,
        Dictionary<Guid, WhatsAppFlowOpenSessionsRow> open)
    {
        WhatsAppFlowOpenSessionsRow[] sessions = [.. bindings.Select(row => open.GetValueOrDefault(row.BindingId)).OfType<WhatsAppFlowOpenSessionsRow>()];
        var deprecated = bindings.All(row => row.DeprecationState == WhatsAppFlowDeprecationState.Deprecated);
        return new StructuredRetirementState(
            versionId,
            sessions.Sum(row => row.OpenSends),
            sessions.Length == 0 ? null : sessions.Max(row => row.LastExpiresAtUtc),
            DeprecationOf(bindings),
            deprecated ? bindings.Max(row => row.DeprecatedAtUtc) : null);
    }

    // Las WABA de una versión se suman con la regla del núcleo, la misma con que Forms suma las versiones de un formulario.
    private static StructuredDeprecationState? DeprecationOf(WhatsAppFlowRetirementRow[] bindings) =>
        StructuredRetirementRules.Combine(bindings.Select(row => StructuredOf(row.DeprecationState)));

    private static StructuredDeprecationState? StructuredOf(WhatsAppFlowDeprecationState? state) => state switch
    {
        null => null,
        WhatsAppFlowDeprecationState.Pending => StructuredDeprecationState.Pending,
        WhatsAppFlowDeprecationState.Uncertain => StructuredDeprecationState.Uncertain,
        WhatsAppFlowDeprecationState.Deprecated => StructuredDeprecationState.Deprecated,
        WhatsAppFlowDeprecationState.NeedsAttention => StructuredDeprecationState.NeedsAttention,
        _ => throw new ArgumentOutOfRangeException(nameof(state), state, "Unknown deprecation state."),
    };

    public async Task<Result<StructuredPreview>> GetPreviewAsync(StructuredPreviewRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        ct.ThrowIfCancellationRequested();

        using var timeoutCts = new CancellationTokenSource(PreviewTimeout, clock);
        using var linkedCts = CancellationTokenSource.CreateLinkedTokenSource(ct, timeoutCts.Token);
        var linkedCt = linkedCts.Token;

        try
        {
            var publishedBindings = await ListPublishedBindingsAsync(request.VersionId, linkedCt);
            if (publishedBindings.Length == 0)
            {
                return Error.NotFound(PreviewNotAvailableCode, "This version has no official preview.");
            }

            var accounts = (await channels.ListTemplateAccountsAsync(platform: false, linkedCt))
                .DistinctBy(row => row.WabaId, StringComparer.Ordinal)
                .ToDictionary(row => row.WabaId, StringComparer.Ordinal);
            if (accounts.Count == 0)
                return Error.NotFound(PreviewNotAvailableCode, "This version has no official preview.");

            foreach (var binding in publishedBindings)
            {
                if (!accounts.TryGetValue(binding.WabaId, out var account)
                    || protector.TryUnprotect(account.ChannelId, account.EncryptedToken) is not { Length: > 0 } token)
                {
                    continue;
                }

                var verified = await client.VerifyAsync(binding.WabaId, binding.MetaFlowId!, token, linkedCt);
                if (verified.Outcome != WhatsAppFlowHttpOutcome.Success
                    || verified.RemoteStatus != WhatsAppFlowRemoteStatus.Published
                    || !string.Equals(verified.AssetSha256, binding.FlowJsonHash, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                var preview = await client.GetPreviewAsync(binding.MetaFlowId!, token, linkedCt);
                if (preview.Outcome != WhatsAppFlowHttpOutcome.Success
                    || preview.PreviewUrl is null
                    || preview.ExpiresAtUtc is not { } expiresAtUtc)
                {
                    continue;
                }

                var link = WhatsAppFlowPreviewLinkBuilder.Build(
                    preview.PreviewUrl,
                    request.Version,
                    binding.FieldMap,
                    request.Culture,
                    request.Samples);
                if (link is not null)
                {
                    return new StructuredPreview(link, DateTime.SpecifyKind(expiresAtUtc, DateTimeKind.Utc));
                }
            }

            return WhatsAppErrors.FlowPreviewUnavailable;
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            return WhatsAppErrors.FlowPreviewUnavailable;
        }
    }

    private async Task<WhatsAppFlowBindingRow[]> ListPublishedBindingsAsync(Guid versionId, CancellationToken ct)
    {
        var bindings = await bindingReader.ListByVersionAsync(versionId, ct);
        return bindings
            .Where(row => row.State == WhatsAppFlowBindingState.Published && !string.IsNullOrWhiteSpace(row.MetaFlowId))
            .ToArray();
    }

    private async Task<BindingExecutionOutcome> ExecuteBindingAsync(
        WhatsAppFlowBindingRow binding,
        string token,
        WhatsAppBuiltFlow built,
        CancellationToken ct)
    {
        if (binding.State == WhatsAppFlowBindingState.Published)
        {
            return new BindingExecutionOutcome(WhatsAppFlowBindingState.Published, false, false, null, []);
        }

        if (binding.State == WhatsAppFlowBindingState.Failed)
        {
            return new BindingExecutionOutcome(WhatsAppFlowBindingState.Failed, false, false, binding.ErrorCode, []);
        }

        // Si quedó InFlight o Uncertain por un corte o una duda previa, solo se verifica y nunca se repite un POST (§6.4, lección 1).
        if (binding.State is WhatsAppFlowBindingState.InFlight or WhatsAppFlowBindingState.Uncertain)
        {
            if (string.IsNullOrWhiteSpace(binding.MetaFlowId))
            {
                await publicationService.CompleteStepAsync(binding.Id,
                    new WhatsAppFlowStepCompletion(binding.Step, WhatsAppFlowBindingState.Uncertain, ErrorCode: binding.ErrorCode), ct);
                return new BindingExecutionOutcome(WhatsAppFlowBindingState.Uncertain, RequiresReview: true, IsPending: false, binding.ErrorCode, []);
            }

            return await VerifyBindingAsync(binding, token, built.ChildTargets, ct);
        }

        var metaFlowId = binding.MetaFlowId;
        var currentStep = binding.Step;

        if (currentStep == WhatsAppFlowPublicationStep.Create && string.IsNullOrWhiteSpace(metaFlowId))
        {
            // Antes del Create no hubo ningún POST: una lectura que falla o queda en duda (un 5xx, un 429 o un plazo vencido) no deja
            // nada que verificar ni que revisar, así que termina fallida y se vuelve a publicar sin riesgo (§14).
            var accountCheck = await client.CheckWabaPhonesAsync(binding.WabaId, token, ct);
            if (accountCheck.Outcome is WhatsAppFlowHttpOutcome.DefinitiveFailure or WhatsAppFlowHttpOutcome.Uncertain)
            {
                var code = accountCheck.ErrorCode ?? WhatsAppErrors.FlowAccountUnavailableCode;
                await publicationService.CompleteStepAsync(binding.Id,
                    new WhatsAppFlowStepCompletion(WhatsAppFlowPublicationStep.Create, WhatsAppFlowBindingState.Failed, ErrorCode: code), ct);
                return new BindingExecutionOutcome(WhatsAppFlowBindingState.Failed, false, false, code, []);
            }

            // Antes de cada POST se commitea InFlight en su propia UoW.
            var beginCreate = await publicationService.BeginStepAsync(binding.Id, WhatsAppFlowPublicationStep.Create, ct);
            if (beginCreate.IsFailure)
                return StepUnavailable(beginCreate.Error);

            var createResult = await client.CreateAsync(binding.WabaId, token, binding.FlowName, ct);
            if (createResult.Outcome == WhatsAppFlowHttpOutcome.DefinitiveFailure)
            {
                var code = createResult.ErrorCode ?? WhatsAppErrors.FlowProviderRejectedCode;
                await publicationService.CompleteStepAsync(binding.Id,
                    new WhatsAppFlowStepCompletion(WhatsAppFlowPublicationStep.Create, WhatsAppFlowBindingState.Failed, ErrorCode: code), ct);
                return new BindingExecutionOutcome(WhatsAppFlowBindingState.Failed, false, false, code, []);
            }

            if (createResult.Outcome != WhatsAppFlowHttpOutcome.Success || string.IsNullOrWhiteSpace(createResult.MetaFlowId))
            {
                // Create incierto sin MetaFlowId: nunca se adopta por nombre -> RequiresReview.
                await publicationService.CompleteStepAsync(binding.Id,
                    new WhatsAppFlowStepCompletion(WhatsAppFlowPublicationStep.Create, WhatsAppFlowBindingState.Uncertain, ErrorCode: createResult.ErrorCode), ct);
                return new BindingExecutionOutcome(WhatsAppFlowBindingState.Uncertain, RequiresReview: true, IsPending: false, createResult.ErrorCode, []);
            }

            metaFlowId = createResult.MetaFlowId;
            var recordedCreate = await publicationService.CompleteStepAsync(binding.Id,
                new WhatsAppFlowStepCompletion(WhatsAppFlowPublicationStep.Create, WhatsAppFlowBindingState.Accepted,
                    NextStep: WhatsAppFlowPublicationStep.Upload, MetaFlowId: metaFlowId), ct);
            if (recordedCreate.IsFailure)
            {
                await publicationService.CompleteStepAsync(binding.Id,
                    new WhatsAppFlowStepCompletion(WhatsAppFlowPublicationStep.Create, WhatsAppFlowBindingState.Failed,
                        ErrorCode: recordedCreate.Error.Code), ct);
                return new BindingExecutionOutcome(WhatsAppFlowBindingState.Failed, false, false, recordedCreate.Error.Code, []);
            }
            currentStep = WhatsAppFlowPublicationStep.Upload;
        }

        if (currentStep is WhatsAppFlowPublicationStep.Upload or WhatsAppFlowPublicationStep.Validate)
        {
            var beginUpload = await publicationService.BeginStepAsync(binding.Id, WhatsAppFlowPublicationStep.Upload, ct);
            if (beginUpload.IsFailure)
                return StepUnavailable(beginUpload.Error);

            var uploadResult = await client.UploadFlowJsonAsync(metaFlowId!, token, built.FlowJsonUtf8, ct);
            if (uploadResult.Outcome == WhatsAppFlowHttpOutcome.ValidationFailed)
            {
                return await FailValidationAsync(binding, WhatsAppFlowPublicationStep.Validate, built.ChildTargets, uploadResult.ValidationPointers, ct);
            }

            if (uploadResult.Outcome == WhatsAppFlowHttpOutcome.DefinitiveFailure)
            {
                var code = uploadResult.ErrorCode ?? WhatsAppErrors.FlowProviderRejectedCode;
                await publicationService.CompleteStepAsync(binding.Id,
                    new WhatsAppFlowStepCompletion(WhatsAppFlowPublicationStep.Upload, WhatsAppFlowBindingState.Failed, ErrorCode: code), ct);
                return new BindingExecutionOutcome(WhatsAppFlowBindingState.Failed, false, false, code, []);
            }

            if (uploadResult.Outcome != WhatsAppFlowHttpOutcome.Success)
            {
                await publicationService.CompleteStepAsync(binding.Id,
                    new WhatsAppFlowStepCompletion(WhatsAppFlowPublicationStep.Upload, WhatsAppFlowBindingState.Uncertain, ErrorCode: uploadResult.ErrorCode), ct);
                return new BindingExecutionOutcome(WhatsAppFlowBindingState.Uncertain, false, false, uploadResult.ErrorCode, []);
            }

            await publicationService.CompleteStepAsync(binding.Id,
                new WhatsAppFlowStepCompletion(WhatsAppFlowPublicationStep.Upload, WhatsAppFlowBindingState.Accepted,
                    NextStep: WhatsAppFlowPublicationStep.Publish), ct);
            currentStep = WhatsAppFlowPublicationStep.Publish;
        }

        if (currentStep == WhatsAppFlowPublicationStep.Publish)
        {
            var beginPublish = await publicationService.BeginStepAsync(binding.Id, WhatsAppFlowPublicationStep.Publish, ct);
            if (beginPublish.IsFailure)
                return StepUnavailable(beginPublish.Error);

            var publishResult = await client.PublishAsync(metaFlowId!, token, ct);
            if (publishResult.Outcome == WhatsAppFlowHttpOutcome.ValidationFailed)
            {
                return await FailValidationAsync(binding, WhatsAppFlowPublicationStep.Publish, built.ChildTargets, publishResult.ValidationPointers, ct);
            }

            if (publishResult.Outcome == WhatsAppFlowHttpOutcome.DefinitiveFailure)
            {
                var code = publishResult.ErrorCode ?? WhatsAppErrors.FlowProviderRejectedCode;
                await publicationService.CompleteStepAsync(binding.Id,
                    new WhatsAppFlowStepCompletion(WhatsAppFlowPublicationStep.Publish, WhatsAppFlowBindingState.Failed, ErrorCode: code), ct);
                return new BindingExecutionOutcome(WhatsAppFlowBindingState.Failed, false, false, code, []);
            }

            if (publishResult.Outcome != WhatsAppFlowHttpOutcome.Success)
            {
                await publicationService.CompleteStepAsync(binding.Id,
                    new WhatsAppFlowStepCompletion(WhatsAppFlowPublicationStep.Publish, WhatsAppFlowBindingState.Uncertain, ErrorCode: publishResult.ErrorCode), ct);
                return await VerifyBindingAsync(binding with { MetaFlowId = metaFlowId, Step = WhatsAppFlowPublicationStep.Publish }, token, built.ChildTargets, ct);
            }

            await publicationService.CompleteStepAsync(binding.Id,
                new WhatsAppFlowStepCompletion(WhatsAppFlowPublicationStep.Publish, WhatsAppFlowBindingState.Accepted,
                    NextStep: WhatsAppFlowPublicationStep.Verify), ct);
        }

        return await VerifyBindingAsync(binding with { MetaFlowId = metaFlowId, Step = WhatsAppFlowPublicationStep.Verify }, token, built.ChildTargets, ct);
    }

    // Otra copia ya tomó el paso o lo completó. La próxima consulta relee el estado durable sin repetir el POST.
    private static BindingExecutionOutcome StepUnavailable(Error error) =>
        error.Type == ErrorType.Conflict
            ? new BindingExecutionOutcome(WhatsAppFlowBindingState.InFlight, false, true, null, [])
            : new BindingExecutionOutcome(WhatsAppFlowBindingState.Failed, false, false, error.Code, []);

    private async Task<BindingExecutionOutcome> FailValidationAsync(WhatsAppFlowBindingRow binding, WhatsAppFlowPublicationStep step,
        IReadOnlyList<WhatsAppFlowChildTarget> childTargets, IReadOnlyList<string> pointers, CancellationToken ct)
    {
        var issues = WhatsAppFlowBuilder.MapValidationPointers(childTargets, pointers,
            reportUnlocated: WhatsAppFlowLimits.IsLogicProfile(binding.Profile));
        var code = issues.Any(issue => issue.Code == WhatsAppErrors.FlowValidationFailedCode)
            || !WhatsAppFlowLimits.IsLogicProfile(binding.Profile)
            ? WhatsAppErrors.FlowValidationFailedCode
            : WhatsAppErrors.FlowValidationUnlocatedCode;
        await publicationService.CompleteStepAsync(binding.Id,
            new WhatsAppFlowStepCompletion(step, WhatsAppFlowBindingState.Failed, ErrorCode: code), ct);
        return new BindingExecutionOutcome(WhatsAppFlowBindingState.Failed, false, false, code, issues);
    }

    private async Task<BindingExecutionOutcome> VerifyBindingAsync(
        WhatsAppFlowBindingRow binding,
        string token,
        IReadOnlyList<WhatsAppFlowChildTarget> childTargets,
        CancellationToken ct)
    {
        var verified = await client.VerifyAsync(binding.WabaId, binding.MetaFlowId!, token, ct);

        if (verified.Outcome == WhatsAppFlowHttpOutcome.ValidationFailed)
        {
            return await FailValidationAsync(binding, WhatsAppFlowPublicationStep.Verify, childTargets, verified.ValidationPointers ?? [], ct);
        }

        if (verified.Outcome == WhatsAppFlowHttpOutcome.DefinitiveFailure)
        {
            var code = verified.ErrorCode ?? WhatsAppErrors.FlowProviderRejectedCode;
            await publicationService.CompleteStepAsync(binding.Id,
                new WhatsAppFlowStepCompletion(WhatsAppFlowPublicationStep.Verify, WhatsAppFlowBindingState.Failed, ErrorCode: code), ct);
            return new BindingExecutionOutcome(WhatsAppFlowBindingState.Failed, false, false, code, []);
        }

        if (verified.Outcome == WhatsAppFlowHttpOutcome.Uncertain)
        {
            await publicationService.CompleteStepAsync(binding.Id,
                new WhatsAppFlowStepCompletion(binding.Step, WhatsAppFlowBindingState.Uncertain, ErrorCode: verified.ErrorCode), ct);
            return new BindingExecutionOutcome(WhatsAppFlowBindingState.Uncertain, false, false, verified.ErrorCode, []);
        }

        if (verified.RemoteStatus == WhatsAppFlowRemoteStatus.Published)
        {
            if (string.Equals(verified.AssetSha256, binding.FlowJsonHash, StringComparison.OrdinalIgnoreCase))
            {
                await publicationService.CompleteStepAsync(binding.Id,
                    new WhatsAppFlowStepCompletion(WhatsAppFlowPublicationStep.Verify, WhatsAppFlowBindingState.Published), ct);
                return new BindingExecutionOutcome(WhatsAppFlowBindingState.Published, false, false, null, []);
            }

            await publicationService.CompleteStepAsync(binding.Id,
                new WhatsAppFlowStepCompletion(WhatsAppFlowPublicationStep.Verify, WhatsAppFlowBindingState.Uncertain, ErrorCode: binding.ErrorCode), ct);
            return new BindingExecutionOutcome(WhatsAppFlowBindingState.Uncertain, RequiresReview: true, IsPending: false, binding.ErrorCode, []);
        }

        if (verified.RemoteStatus == WhatsAppFlowRemoteStatus.Pending)
        {
            await publicationService.CompleteStepAsync(binding.Id,
                new WhatsAppFlowStepCompletion(WhatsAppFlowPublicationStep.Verify, WhatsAppFlowBindingState.Uncertain), ct);
            return new BindingExecutionOutcome(WhatsAppFlowBindingState.Uncertain, RequiresReview: false, IsPending: true, null, []);
        }

        // Mismatch o quedó en DRAFT tras un paso incierto: requiere revisión humana sin repetir POST.
        await publicationService.CompleteStepAsync(binding.Id,
            new WhatsAppFlowStepCompletion(binding.Step, WhatsAppFlowBindingState.Uncertain, ErrorCode: binding.ErrorCode), ct);
        return new BindingExecutionOutcome(WhatsAppFlowBindingState.Uncertain, RequiresReview: true, IsPending: false, binding.ErrorCode, []);
    }

    private async Task<StructuredPublicationResult> WithoutAccountsAsync(Guid publicationId, CancellationToken ct)
    {
        var previous = await bindingReader.ListByPublicationAsync(publicationId, ct);
        if (previous.Count == 0)
            return new(StructuredPublicationState.Failed, false, null, WhatsAppErrors.TemplateNumberRequiredCode, []);

        // Otra copia pudo haber enviado un Flow antes de perder el lease. Una segunda cuenta pendiente
        // de iniciar no debe convertir esa duda en un rechazo definitivo al apagarse el módulo.
        if (previous.Any(NeedsVerification))
            return new(StructuredPublicationState.Uncertain, true, previous[0].FlowName, WhatsAppErrors.FlowAccountUnavailableCode, []);

        var outcomes = new List<BindingExecutionOutcome>(previous.Count);
        foreach (var binding in previous) outcomes.Add(await WithoutAccountAsync(binding, ct));
        return AggregateOutcomes(previous[0].FlowName, outcomes);
    }

    private async Task<BindingExecutionOutcome> WithoutAccountAsync(WhatsAppFlowBindingRow binding, CancellationToken ct)
    {
        if (binding.State is WhatsAppFlowBindingState.Published or WhatsAppFlowBindingState.Failed)
            return new(binding.State, false, false, binding.ErrorCode, []);
        if (NeedsVerification(binding))
            return new(WhatsAppFlowBindingState.Uncertain, true, false, WhatsAppErrors.FlowAccountUnavailableCode, []);

        await publicationService.CompleteStepAsync(binding.Id,
            new WhatsAppFlowStepCompletion(binding.Step, WhatsAppFlowBindingState.Failed, ErrorCode: WhatsAppErrors.FlowAccountUnavailableCode), ct);
        return new(WhatsAppFlowBindingState.Failed, false, false, WhatsAppErrors.FlowAccountUnavailableCode, []);
    }

    private static bool NeedsVerification(WhatsAppFlowBindingRow binding) =>
        binding.State is WhatsAppFlowBindingState.InFlight or WhatsAppFlowBindingState.Uncertain
        || binding.State == WhatsAppFlowBindingState.Accepted && binding.Step == WhatsAppFlowPublicationStep.Verify;

    private static StructuredPublicationResult AggregateOutcomes(string? flowName, IReadOnlyList<BindingExecutionOutcome> outcomes)
    {
        var failed = outcomes.FirstOrDefault(item => item.State == WhatsAppFlowBindingState.Failed);
        if (failed is not null)
        {
            return new StructuredPublicationResult(StructuredPublicationState.Failed, false, flowName, failed.ErrorCode, failed.Issues);
        }

        if (outcomes.All(item => item.State == WhatsAppFlowBindingState.Published))
        {
            return new StructuredPublicationResult(StructuredPublicationState.Published, false, flowName, null, []);
        }

        if (outcomes.Any(item => item.RequiresReview))
        {
            var reviewItem = outcomes.First(item => item.RequiresReview);
            return new StructuredPublicationResult(StructuredPublicationState.Uncertain, RequiresReview: true, flowName, reviewItem.ErrorCode, []);
        }

        if (outcomes.All(item => item.State == WhatsAppFlowBindingState.Published || item.IsPending))
        {
            return new StructuredPublicationResult(StructuredPublicationState.Pending, false, flowName, null, []);
        }

        var uncertain = outcomes.FirstOrDefault(item => item.State == WhatsAppFlowBindingState.Uncertain);
        return new StructuredPublicationResult(StructuredPublicationState.Uncertain, false, flowName, uncertain?.ErrorCode, []);
    }

    private sealed record BindingExecutionOutcome(
        WhatsAppFlowBindingState State,
        bool RequiresReview,
        bool IsPending,
        string? ErrorCode,
        IReadOnlyList<StructuredFormIssue> Issues);
}
