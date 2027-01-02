using System.Globalization;
using System.Resources;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Common.Validation;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.AssistantActions;
using ArquitecturaBaseMultitenant.Application.Models.Capabilities;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Resources;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Domain.Results;
using FluentValidation;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Services;

/// <summary>
/// Responder, decir si se arregló, sumarse y borrar un pedido que ya existe. Solo propone, con las capacidades de la ficha. Las tres
/// primeras dejan un mensaje y se confirman con un botón. Borrar se confirma siempre en la pantalla.
/// </summary>
internal sealed class HelpdeskThreadActionSource(HelpdeskThreadResolver threads, IExecutionActorContext actors,
    IEnumerable<IValidator<HelpdeskReplyRequest>> replies, IEnumerable<IValidator<HelpdeskConfirmationRequest>> confirmations,
    IEnumerable<IValidator<HelpdeskJoinRequest>> joins) : IAssistantActionPreparationSource
{
    private const string Target = "target";
    private const string Request = "request";
    private const string Text = "text";
    private const string Fixed = "fixed";
    private const string Membership = "membership";
    private const string Resolution = "resolution";

    private static readonly CapabilityExposure Participants = CapabilityExposure.Organization
        .Without(CapabilityChannel.Mcp, "Es la voz de quien participa en el pedido. Una integración no participa.");

    private static readonly AssistantActionField RequestInput = new()
    { Name = Request, Type = AssistantActionFieldType.Choice, Required = true, RouteParameter = "id" };

    private static readonly AssistantActionDefinition Reply = Message("helpdesk.reply", "POST api/organization/helpdesk/requests/{id}/replies",
        [RequestInput, new() { Name = Text, Type = AssistantActionFieldType.LongText, Required = true, MaxLength = TextLimits.LongText }]);

    private static readonly AssistantActionDefinition Confirm = Message("helpdesk.confirm", "POST api/organization/helpdesk/requests/{id}/confirmation",
        [RequestInput, new() { Name = Fixed, Type = AssistantActionFieldType.Boolean, Required = true },
            new() { Name = Text, Type = AssistantActionFieldType.LongText, MaxLength = TextLimits.LongText }]);

    private static readonly AssistantActionDefinition Join = Message("helpdesk.join", "POST api/organization/helpdesk/requests/{id}/joins",
        [RequestInput, new() { Name = Text, Type = AssistantActionFieldType.LongText, MaxLength = TextLimits.LongText }]);

    private static readonly AssistantActionDefinition Remove = new()
    {
        Id = "helpdesk.remove",
        Version = 1,
        Kind = AssistantActionKind.Remove,
        Requirement = AssistantActionRequirement.Organization(Permissions.Helpdesk.Request),
        Module = HelpdeskFeature.Key,
        SaveRoute = "DELETE api/organization/helpdesk/requests/{id}",
        Screen = "business.helpdesk.detail",
        Confirmation = AssistantActionConfirmation.RemoveConfirmation,
        ConfirmIn = AssistantActionConfirmIn.Screen,
        Exposure = CapabilityExposure.Organization.Without(CapabilityChannel.Mcp, "Borrar un pedido no se puede deshacer y lo confirma una persona en la pantalla."),
        Target = new("GET api/organization/helpdesk/requests/{id}"),
    };

    public IReadOnlyList<AssistantActionDefinition> Definitions => [Reply, Confirm, Join, Remove];
    public ResourceManager Texts => HelpdeskTexts.ResourceManager;

    private static AssistantActionDefinition Message(string id, string route, IReadOnlyList<AssistantActionField> fields) => new()
    {
        Id = id,
        Version = 1,
        Kind = AssistantActionKind.Create,
        // Responder también admite la lectura total, pero toda persona activa ya tiene Pedir ayuda por su membresía.
        Requirement = AssistantActionRequirement.Organization(Permissions.Helpdesk.Request),
        Module = HelpdeskFeature.Key,
        SaveRoute = route,
        Screen = "business.helpdesk.detail",
        Confirmation = AssistantActionConfirmation.Page,
        ConfirmIn = AssistantActionConfirmIn.Chat,
        Exposure = Participants,
        Fields = fields,
    };

    private bool InChat => actors.Actor?.Channel == CapabilityChannel.WhatsApp;

    private static HelpdeskThreadUse UseOf(AssistantActionDefinition action) => action.Id switch
    {
        "helpdesk.reply" => HelpdeskThreadUse.Reply,
        "helpdesk.confirm" => HelpdeskThreadUse.Confirm,
        "helpdesk.join" => HelpdeskThreadUse.Join,
        _ => HelpdeskThreadUse.Remove,
    };

    public async Task<Result<PagedResult<AssistantActionChoiceRow>>> ListChoicesAsync(AssistantActionChoiceRequest request, CancellationToken cancellationToken)
    {
        if (request.Field != Request) return AssistantActionInputs.Invalid(request.Field, ValidationError.ErrorCode);
        var rows = await threads.SearchAsync(UseOf(request.Action), request.Search, cancellationToken);
        var culture = CultureInfo.CurrentUICulture;
        return AssistantActionInputs.PageOf(rows.Select(row => new AssistantActionChoiceRow(row.Id.ToString("D"),
            Label(row.Number, InChat && row.IsPrivate ? HelpdeskTexts.Get("Request.PrivateTitle", culture) : row.Title))), null, request.Page);
    }

    public Task<Result<IReadOnlyList<AssistantActionField>>> ReadTargetFieldsAsync(AssistantActionDefinition action, string target,
        CancellationToken cancellationToken) => Task.FromResult(Result.Failure<IReadOnlyList<AssistantActionField>>(RequestErrors.InvalidRequest));

    public async Task<Result<AssistantActionResolution>> ResolveAsync(AssistantActionDraft draft, CancellationToken cancellationToken)
    {
        var action = draft.Action;
        if (draft.CompanyId is not null || draft.Values.Any(value => action.Fields.All(field => field.Name != value.Field))
            || draft.Values.DistinctBy(value => value.Field).Count() != draft.Values.Count) return RequestErrors.InvalidRequest;
        var remove = action == Remove;
        var chosen = draft.Values.FirstOrDefault(value => value.Field == Request)?.Value;
        var written = !remove ? chosen is { ValueKind: JsonValueKind.String } text ? text.GetString() : null
            : draft.TargetId?.ToString("D") ?? draft.Target;
        var at = remove ? Target : Request;
        if (!AssistantActionInputs.IsWritten(written)) return AssistantActionInputs.Invalid(at, ValidationError.ErrorCode);

        var values = new List<AssistantActionResolvedValue>();
        foreach (var field in action.Fields.Where(field => field.Name != Request))
        {
            if (draft.Values.FirstOrDefault(value => value.Field == field.Name) is not { } input || IsBlank(input.Value)) continue;
            if (!field.Accepts(input.Value)) return AssistantActionInputs.Invalid(field.Name, ValidationError.ErrorCode);
            values.Add(new(field.Name, input.Value, input.Value, null));
        }
        // Al confirmar que se arregló, Soporte recibe solo eso: lo demás no se muestra como si también saliera.
        if (values.Any(value => value is { Field: Fixed, Written.ValueKind: JsonValueKind.True })) values.RemoveAll(value => value.Field == Text);

        var found = await threads.ResolveAsync(UseOf(action), written, cancellationToken);
        if (found.IsFailure) return AssistantActionInputs.Invalid(at, found.Error.Code);
        var thread = found.Value;
        if (chosen is { } choice) values.Insert(0, new(Request, choice, JsonSerializer.SerializeToElement(thread.Id.ToString("D")), null));
        var resolution = new AssistantActionResolution(action, remove ? thread.Id : null, remove ? thread.Detail.Version : null, values);
        var review = Describe(resolution, thread);
        return resolution with { NeedsScreen = review.NeedsScreen, References = review.References };
    }

    public async Task<Result<AssistantActionReview>> ReviewAsync(AssistantActionResolution resolution, CancellationToken cancellationToken)
    {
        var use = UseOf(resolution.Action);
        if ((resolution.TargetId ?? AssistantActionInputs.IdOf(AssistantActionInputs.ResolvedOf(resolution, Request))) is not { } id
            || await threads.FindAsync(id, cancellationToken) is not { } thread) return HelpdeskRequestErrors.NotFound;
        // Que el pedido ya no esté es la prueba de que se borró: uno que sigue y no se puede borrar se muestra igual, con su versión.
        return use == HelpdeskThreadUse.Remove || thread.Allows(use) ? Describe(resolution, thread) : HelpdeskRequestErrors.NotFound;
    }

    async Task<Result<AssistantActionSaveRequest>> IAssistantActionPreparationSource.PrepareSaveAsync(AssistantActionResolution resolution,
        uint? expectedVersion, bool writing, CancellationToken cancellationToken)
    {
        if (expectedVersion is not null || writing && resolution.Action == Remove) return RequestErrors.InvalidRequest;
        if ((resolution.TargetId ?? AssistantActionInputs.IdOf(AssistantActionInputs.ResolvedOf(resolution, Request))) is not { } id)
            return HelpdeskRequestErrors.NotFound;
        var text = AssistantActionInputs.ResolvedOf(resolution, Text)?.GetString();
        switch (UseOf(resolution.Action))
        {
            case HelpdeskThreadUse.Reply:
                return await CheckAsync(id, new HelpdeskReplyRequest(text), replies, cancellationToken);
            case HelpdeskThreadUse.Confirm:
                var answer = AssistantActionInputs.ResolvedOf(resolution, Fixed)?.GetBoolean();
                // La resolución y la versión son las que se mostraron. Si ya hay otra, el servicio la rechaza.
                return await CheckAsync(id, new HelpdeskConfirmationRequest(answer, Shown(resolution, Resolution)?.Id ?? Guid.Empty, text),
                    confirmations, cancellationToken);
            case HelpdeskThreadUse.Join:
                return await CheckAsync(id, new HelpdeskJoinRequest(text, Shown(resolution, Request)?.Version), joins, cancellationToken);
            default:
                return new AssistantActionSaveRequest(id);
        }
    }

    private static async Task<Result<AssistantActionSaveRequest>> CheckAsync<T>(Guid id, T body, IEnumerable<IValidator<T>> validators,
        CancellationToken ct) where T : class
    {
        var failure = await RequestValidator.ValidateAsync(body, validators, ct);
        return failure is null ? new AssistantActionSaveRequest(new HelpdeskThreadActionRequest(id, body))
            : AssistantActionInputs.OnActionFields(failure, JsonNamingPolicy.CamelCase.ConvertName);
    }

    private static AssistantActionReference? Shown(AssistantActionResolution resolution, string kind) =>
        resolution.References.FirstOrDefault(reference => reference.Kind == kind);

    private static bool IsBlank(JsonElement value) => value.ValueKind == JsonValueKind.Null
        || (value.ValueKind == JsonValueKind.String && string.IsNullOrWhiteSpace(value.GetString()));

    private AssistantActionReview Describe(AssistantActionResolution resolution, HelpdeskThread thread)
    {
        var culture = CultureInfo.CurrentUICulture;
        var detail = thread.Detail;
        // Lo privado no se muestra en un chat que lee otra persona: va el aviso con el enlace, sin ningún valor.
        var hidden = detail.Request.IsPrivate && InChat;
        var title = hidden || (detail.Request.IsPrivate && !thread.Own) ? HelpdeskTexts.Get("Request.PrivateTitle", culture) : detail.Request.Title;
        var label = Label(detail.Request.Number, title);
        var remove = resolution.Action == Remove;
        var views = resolution.Values.Select(value => new AssistantActionValueView(value.Field, value.Resolved!.Value, value.Field switch
        {
            Request => label,
            Fixed => HelpdeskTexts.Get(value.Resolved.Value.GetBoolean() ? "Proposal.Fixed" : "Proposal.StillHappening", culture),
            _ => null,
        }, null)).ToArray();
        var use = UseOf(resolution.Action);
        AssistantActionReference[] references = use switch
        {
            HelpdeskThreadUse.Confirm => [new(Membership, thread.Member.PeriodId, 1), new(Resolution, detail.Resolution ?? Guid.Empty, 1)],
            HelpdeskThreadUse.Join => [new(Membership, thread.Member.PeriodId, 1), new(Request, thread.Id, detail.Version)],
            _ => [new(Membership, thread.Member.PeriodId, 1)],
        };
        var length = AssistantActionInputs.ResolvedOf(resolution, Text)?.GetString()?.Length ?? 0;
        return new AssistantActionReview(remove ? new(thread.Id, label, detail.Version, HelpdeskTexts.Get("Proposal.Removal", culture)) : null, views)
        {
            NeedsScreen = hidden || remove || length > AssistantActionLimits.TextLength,
            IsPrivate = detail.Request.IsPrivate,
            References = references,
            Effect = hidden ? HelpdeskTexts.Get("Proposal.PrivateThread", culture) : null,
        };
    }

    private static string Label(string? number, string title) => number is null ? title : $"{number} · {title}";
}
