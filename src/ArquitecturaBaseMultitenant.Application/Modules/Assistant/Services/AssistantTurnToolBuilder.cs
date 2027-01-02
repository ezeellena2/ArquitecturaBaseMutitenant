using System.Globalization;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Common.Exceptions;
using ArquitecturaBaseMultitenant.Application.Models.Capabilities;
using ArquitecturaBaseMultitenant.Domain.Capabilities;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Actions;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Tools;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Tools.Business;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using Microsoft.Extensions.AI;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Capabilities;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;

/// <summary>
/// Las herramientas de un turno: cuáles se ofrecen a quien pregunta y qué trae cada una, con las personas, el enlace y los permisos que el
/// turno anota después. Vuelve a autorizar antes y después de ejecutar.
/// </summary>
internal sealed class AssistantTurnToolBuilder(AssistantToolCatalog catalog, AssistantActionTools actions, AssistantConversationPolicy policy,
    IExecutionActorContext actors, AssistantReportBuilder reports, AssistantAuthoringTools authoring, AssistantTurnAuthoringResolver authoringFiles,
    AssistantScreenContextResolver context)
{
    /// <summary>
    /// Las herramientas del turno; con acciones selladas que se siguen ofreciendo, también las tres de las acciones (0068 §7), y con
    /// datasets que quien pregunta puede usar, <c>report</c> (ADR 0074, pilar 2).
    /// </summary>
    internal async Task<IReadOnlyList<AITool>> BuildAsync(bool offersActions, bool offersReports, CancellationToken ct,
        IReadOnlySet<string>? offeredAuthoring = null, IReadOnlySet<string>? offeredHomeHandoff = null,
        bool canContinueAuthoring = false, bool handoffAuthoringOnly = false, ISet<string>? topics = null,
        AssistantToolOffer? limit = null)
    {
        var culture = Culture();
        var tools = new List<AITool>();
        if (!handoffAuthoringOnly)
        {
            foreach (var tool in await catalog.ListAsync(ct))
            {
                if (limit?.Reads.Contains(tool.Key) == false) continue;
                var description = tool.Description(culture);
                if (tool.Key == HelpArticleReadSource.Help && actors.Actor is { } actor)
                {
                    var titles = await context.ResolveHelpTitlesAsync(null, actor.Access, actor.Channel, culture, ct, topics, limit?.Topics);
                    if (titles.Count > 0) description += "\n" + string.Join(" · ", titles);
                }
                tools.Add(AIFunctionFactory.CreateDeclaration(tool.Key, description, tool.Schema(culture)));
            }
        }
        if (offeredHomeHandoff is { Count: > 0 })
        {
            var live = await authoring.HomeOfferedAsync(ct);
            var keys = offeredHomeHandoff.Where(live.Contains).ToHashSet(StringComparer.Ordinal);
            if (keys.Contains(AssistantAuthoringTools.ProposeForm) || keys.Contains(AssistantAuthoringTools.ProposeCatalog))
                tools.Add(AssistantHomeAuthoringTool.Declare(culture, keys, canContinueAuthoring));
        }
        if (offersActions) tools.AddRange(AssistantActionTools.Keys.Select(key => Declare(key, "Tool." + key, AssistantActionTools.Schema(key))));
        if (offersReports) tools.Add(Declare(AssistantReportBuilder.ToolKey, "Tool." + AssistantReportBuilder.ToolKey, AssistantReportBuilder.Schema));
        if (offeredAuthoring is { Count: > 0 })
        {
            var allowed = await authoring.HomeOfferedAsync(ct);
            tools.AddRange(offeredAuthoring.Where(allowed.Contains).Select(key => Declare(key, "Tool." + key, AssistantAuthoringTools.Schema(key))));
        }
        return tools;
    }

    internal IReadOnlyList<AITool> Select(IReadOnlyList<AITool> offered, AssistantMessageResponse question,
        AssistantMessageResponse? previous, AssistantMessageResponse? reply, bool continuing, AssistantReportToolData? data,
        IReadOnlySet<string> availableActions)
    {
        var selected = AssistantToolSelectionPolicy.Select(offered, catalog, actors.Actor!.Access, Culture(), question, previous, continuing,
            data?.Datasets, reply, availableActions);
        // Por WhatsApp se cambia poco: con la guía puede decir en qué pantalla se hace lo demás, aunque no se lo pregunten así.
        return actors.Actor!.Channel != CapabilityChannel.WhatsApp ? selected
            : [.. offered.Where(tool => tool.Name == HelpArticleReadSource.Help || selected.Contains(tool))];
    }

    /// <summary>La lista precargada de los datasets que quien pregunta puede usar, como dato; null si no puede usar ninguno.</summary>
    internal async Task<AssistantReportToolData?> PreloadReportsAsync(CancellationToken ct, AssistantToolOffer? limit = null)
    {
        var allowed = await policy.AuthorizeAsync(ct);
        if (allowed.IsFailure) return null;
        var reportsNow = await reports.ListAsync(Culture(), ct);
        if (limit is null || reportsNow?.Datasets is not { } datasets) return reportsNow;
        var retained = datasets.Where(row => limit.Datasets.Contains(row.Dataset)).ToArray();
        return retained.Length == 0 ? null : reportsNow with { Datasets = retained };
    }
    /// <summary>La lista precargada del turno, como dato; null si de lo sellado ya no se ofrece nada.</summary>
    internal async Task<AssistantToolExecution?> PreloadActionsAsync(AssistantActionTurn turn, CancellationToken ct)
    {
        var allowed = await policy.AuthorizeAsync(ct);
        if (allowed.IsFailure) return null;
        var list = await actions.ListAsync(turn, Culture(), ct, preload: true);
        return list.Actions is { Count: 0 } ? null : new AssistantToolExecution(AssistantProviderJson.Serialize(list), []) { Action = list };
    }
    internal string Label(string key) => AssistantActionTools.Handles(key) || AssistantAuthoringTools.Handles(key)
        || key == AssistantReportBuilder.ToolKey ? "Tool." + key
        : catalog.Find(key)?.LabelKey ?? throw new InvalidOperationException("The tool is not in the server catalog.");

    internal string LabelText(string key)
    {
        var culture = Culture();
        if (AssistantActionTools.Handles(key) || AssistantAuthoringTools.Handles(key) || key == AssistantReportBuilder.ToolKey)
            return Resources.AssistantToolTexts.ResourceManager.GetString("Tool." + key, culture)
                ?? throw Invariant.Broken("The tool resource is missing.");
        var tool = catalog.Find(key) ?? throw Invariant.Broken("The tool is not in the server catalog.");
        return Resources.AssistantTexts.GetIn("Tool.Checking", culture)
            .Replace("{0}", tool.Subject(culture), StringComparison.Ordinal);
    }

    internal Task<Result<IReadOnlyList<AssistantAttachmentContent>>> ReadAttachmentsAsync(Guid conversationId,
        IReadOnlyList<Guid> ids, CancellationToken ct) => authoringFiles.ReadAttachmentsAsync(conversationId, ids, ct);

    internal Task<Result<StructuredAuthoringSpreadsheetInput?>> ReadSpreadsheetAsync(Guid conversationId,
        AssistantMessageResponse message, CancellationToken ct) => authoringFiles.ReadAsync(conversationId, message, ct);

    internal Task<Result<StructuredAuthoringSpreadsheetInput?>> ReadSpreadsheetAsync(Guid conversationId, Guid attachmentId,
        CancellationToken ct) => authoringFiles.ReadAsync(conversationId, attachmentId, ct);

    internal Task<Result<AssistantPreparedAuthoringExample?>> PrepareExampleAsync(Guid conversationId, AssistantMessageResponse message,
        bool includeTemplates, CancellationToken ct) => authoringFiles.PrepareExampleAsync(conversationId, message, includeTemplates, ct);

    internal async Task<Result<AssistantToolExecution>> ExecuteAuthoringAsync(string key, JsonElement arguments,
        AssistantSealedAuthoringTurn? turn, CancellationToken ct, StructuredAuthoringExampleOffer? example = null)
    {
        if (turn is null || !turn.Keys.Contains(key)) return AssistantErrors.QuickQueryNotAvailable;
        if (!(await authoring.HomeOfferedAsync(ct)).Contains(key)) return AssistantErrors.QuickQueryNotAvailable;
        StructuredAuthoringSpreadsheetInput? spreadsheet = null;
        if (key == AssistantAuthoringTools.ProposeCatalog)
        {
            var read = turn.ContinuedSpreadsheet is { } prior
                ? await ReadSpreadsheetAsync(turn.ConversationId, prior.AttachmentId, ct)
                : await ReadSpreadsheetAsync(turn.ConversationId, turn.Request, ct);
            if (read.IsFailure) return read.Error;
            spreadsheet = read.Value;
        }
        if (key == AssistantAuthoringTools.ProposeForm && example is not null)
        {
            var source = await authoringFiles.FindExampleAsync(turn.ConversationId, turn.Request, ct);
            if (source.IsFailure) return source.Error;
            if (source.Value != example.AttachmentId) return AssistantErrors.AttachmentNotFound;
        }
        var executed = await authoring.ExecuteAsync(key, arguments, turn.Keys, turn.AlreadyProposed, ct, spreadsheet, example);
        return (await authoring.HomeOfferedAsync(ct)).Contains(key) ? executed : AssistantErrors.QuickQueryNotAvailable;
    }
    internal async Task<bool> CanForwardAuthoringAsync(IReadOnlySet<string> keys, AssistantSealedAuthoringTurn? turn, CancellationToken ct)
    {
        if (turn is null || !keys.IsSubsetOf(turn.Keys)) return false;
        return keys.IsSubsetOf(await authoring.HomeOfferedAsync(ct));
    }

    /// <summary>Ejecuta una herramienta del turno; <paramref name="reported"/> dice si el mensaje ya tiene su reporte (uno por turno).</summary>
    internal async Task<Result<AssistantToolExecution>> ExecuteAsync(string key, JsonElement arguments, AssistantActionTurn? turn, bool reported,
        CancellationToken ct, AssistantToolOffer? offer = null)
    {
        var allowed = await policy.AuthorizeAsync(ct);
        if (allowed.IsFailure) return allowed.Error;
        if (key == AssistantReportBuilder.ToolKey) return await ExecuteReportAsync(arguments, reported, offer, ct);
        if (turn is not null && offer is not null) turn = turn with { Offered = turn.Offered.Where(offer.Actions.Contains).ToArray() };
        if (AssistantActionTools.Handles(key)) return await ExecuteActionToolAsync(key, arguments, turn, ct);
        return await ExecuteReadToolAsync(key, arguments, offer, ct);
    }

    private async Task<Result<AssistantToolExecution>> ExecuteReportAsync(JsonElement arguments, bool reported, AssistantToolOffer? offer,
        CancellationToken ct)
    {
        // ADR 0074, pilar 2: lo rechazado vuelve al modelo como dato; pasar el tiempo de la consulta corta el turno.
        var report = await reports.RunToolAsync(arguments, reported, Culture(), ct, offer?.Datasets);
        if (report.IsFailure) return report.Error;
        var allowed = await policy.AuthorizeAsync(ct);
        if (allowed.IsFailure) return allowed.Error;
        var reportSource = report.Value.Draft is { } draft && actors.Actor?.Access is { } reportAccess
            && reports.ScreenFor(draft.Dataset, draft.Version, reportAccess) is { } reportScreen
            ? new AssistantStoredSource(reportScreen) : null;
        var reportQueryKey = report.Value.Draft is { } acceptedDraft ? $"{acceptedDraft.Dataset}@{acceptedDraft.Version}" : null;
        return Execution(report.Value, reportSource, reportQueryKey);
    }

    private async Task<Result<AssistantToolExecution>> ExecuteActionToolAsync(string key, JsonElement arguments, AssistantActionTurn? turn, CancellationToken ct)
    {
        if (turn is null) return AssistantErrors.QuickQueryNotAvailable;
        // ADR 0068 §7: lo rechazado vuelve al modelo como dato, con la ruta de cada campo; no es un error que corte el turno.
        AssistantActionToolData result = key switch
        {
            AssistantActionTools.ListKey => await actions.ListAsync(turn, Culture(), ct),
            AssistantActionTools.ReadKey => await actions.ReadAsync(arguments, turn, Culture(), ct),
            _ => await actions.ProposeAsync(arguments, turn, ct),
        };
        var allowed = await policy.AuthorizeAsync(ct);
        if (allowed.IsFailure) return allowed.Error;
        return Execution(result);
    }

    private async Task<Result<AssistantToolExecution>> ExecuteReadToolAsync(string key, JsonElement arguments, AssistantToolOffer? offer,
        CancellationToken ct)
    {
        var tool = catalog.Find(key);
        if (tool is null || !await tool.IsAvailableAsync(ct)) return AssistantErrors.QuickQueryNotAvailable;
        var data = await tool.ExecuteAsync(arguments, ct, offer);
        // La consulta pasó su tiempo: la transacción del alcance quedó abortada y el turno se corta sin volver a leer en ella.
        if (data.IsFailure && data.Error.Code == Domain.Capabilities.ReportQueryErrors.TimeoutCode) return data.Error;
        var allowed = await policy.AuthorizeAsync(ct);
        if (allowed.IsFailure) return allowed.Error;
        if (!await tool.IsAvailableAsync(ct)) return AssistantErrors.QuickQueryNotAvailable;
        if (data.IsFailure && data.Error.Code == CapabilityErrors.CompanyRequiredCode
            && data.Error.Metadata?["choices"] is IReadOnlyList<CapabilityCompanyChoice> choices)
        {
            var projection = new CapabilityAssistantProjection(new { Code = CapabilityData.CompanyRequired, Choices = choices },
                Array.Empty<Guid>())
            { Choices = choices };
            var result = AssistantToolDataBuilder.Project(projection) with
            {
                Requirement = AssistantReadRequirement.Of(tool.Capability, choices.Select(option => option.Id).ToHashSet()),
            };
            return Execution(result, queryKey: $"{tool.Capability.Key}@{tool.Capability.Version}");
        }
        // KAN-101: con quien pregunta todavía autorizado, un error de validación o de algo que no existe es del pedido del
        // modelo y vuelve como dato para que lo corrija; perder el acceso, el permiso o el turno sigue cortándolo. Una empresa
        // fuera del alcance también corta: su «no encontrada» enmascara a propósito un permiso de empresa quitado en el medio.
        if (data.IsFailure)
            return data.Error.Type is ErrorType.Validation or ErrorType.NotFound
                && data.Error.Code != Domain.Tenancy.CompanyErrors.NotFoundCode
                ? Execution(new AssistantToolRejectionData(data.Error.Code) { Errors = (data.Error as ValidationError)?.Errors })
                : data.Error;
        var helpScreen = data.Value is AssistantHelpToolData { Articles: [{ Screen: { } screen }] } ? screen : null;
        var source = context.ResolveSource(tool.Capability, arguments, helpScreen);
        return Execution(data.Value, source, $"{tool.Capability.Key}@{tool.Capability.Version}");
    }

    /// <summary>
    /// Las personas que copia una herramienta al turno, por su proyección cerrada; null si la proyección no es conocida, y
    /// entonces el turno falla cerrado. Tool output is data only: it is never turned into a system/developer message.
    /// </summary>
    internal static Guid[]? SubjectsOf(AssistantToolData data) => data switch
    {
        // Quick's typed projection protocol carries account copies explicitly, including a proven empty set.
        AssistantQuickToolData quick => quick.SubjectCopies.Select(copy => copy.AccountId).Distinct().ToArray(),
        AssistantCapabilityProjectionToolData projection => projection.SubjectUserIds.Distinct().ToArray(),
        // Authored help and validation rejections: no account-name copies.
        AssistantHelpToolData or AssistantToolRejectionData => [],
        // 0068 §7 y §8: al proveedor van tipos de acción, campos y nombres de definiciones, nunca registros ni personas. Las
        // personas que nombra una propuesta aceptada (el destino y los Record de una persona) quedan como sujetos de su mensaje.
        AssistantActionToolData action => action.Resolution?.SubjectUserIds.Distinct().ToArray() ?? [],
        // ADR 0074, pilar 2: las personas que proyecta la dimensión sujeto quedan como sujetos del mensaje y del reporte.
        AssistantReportToolData report => report.Draft?.SubjectUserIds.Distinct().ToArray() ?? [],
        _ => null,
    };

    private static Result<AssistantToolExecution> Execution(AssistantToolData data,
        AssistantStoredSource? source = null, string? queryKey = null) => SubjectsOf(data) is { } subjects
        ? new AssistantToolExecution(AssistantProviderJson.Serialize(data), subjects)
        {
            Action = data as AssistantActionToolData,
            Report = (data as AssistantReportToolData)?.Draft,
            SubjectLabels = LabelsOf(data),
            SubjectMemberIds = MemberSubjectsOf(data),
            ScreenSource = source,
            QueryKey = queryKey,
            Choices = data.MessageChoices,
            Requirement = data.Requirement,
            AdditionalRequirements = data.AdditionalRequirements,
            DiscoveredTools = data.DiscoveredTools,
        }
        : AssistantErrors.QuickQueryNotAvailable;

    internal static Guid[] MemberSubjectsOf(AssistantToolData data) =>
        data.SubjectMemberIds.Where(id => id != Guid.Empty).Distinct().Order().ToArray();

    internal static IReadOnlyList<Domain.Assistant.AssistantSubjectLabel> LabelsOf(AssistantToolData data) => data switch
    {
        AssistantActionToolData action when action.SubjectLabels.Count > 0 => action.SubjectLabels,
        AssistantActionToolData action => action.Resolution?.SubjectLabels
            .Select(value => new Domain.Assistant.AssistantSubjectLabel(value.UserId, value.Label))
            .ToArray() ?? [],
        _ => data.SubjectLabels,
    };

    private CultureInfo Culture() => CultureInfo.GetCultureInfo(actors.Actor?.Culture ?? throw new InvalidOperationException("A worker actor is required."));
    private AIFunctionDeclaration Declare(string key, string descriptionKey, JsonElement schema) => AIFunctionFactory.CreateDeclaration(key,
        Resources.AssistantToolTexts.ResourceManager.GetString(descriptionKey, Culture())
            ?? throw new InvalidOperationException("The tool resource is missing."), schema);
}
