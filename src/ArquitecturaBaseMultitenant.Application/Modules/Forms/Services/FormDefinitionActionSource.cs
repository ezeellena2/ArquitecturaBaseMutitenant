using System.Resources;
using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.AssistantActions;
using ArquitecturaBaseMultitenant.Application.Models.Capabilities;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Resources;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

/// <summary>
/// Las acciones de un formulario (E17, ADR 0068): darlo de baja, en su diálogo (<c>FRM-Dar-De-Baja</c>), y borrarlo, en su
/// confirmación, con el requisito de cada ruta. Solo lee, con el lector de formularios, y no tienen campos: la pantalla muestra
/// el formulario y lo que pasa en WhatsApp, y guarda sin cuerpo. Copiar no es una acción, porque nace en borrador, y reactivar es
/// publicar, que la IA nunca hace (0057).
/// <list type="bullet">
/// <item>El destino es un formulario por su nombre, buscado con el lector entre los activos y los dados de baja; con varios
/// parecidos vuelve al modelo con <see cref="FormDefinitionErrors.AmbiguousCode"/>.</item>
/// <item>Lo que la pantalla no ofrece vuelve al modelo con su código: dar de baja uno en borrador
/// (<see cref="FormDefinitionErrors.NotPublished"/>) o ya dado de baja (<see cref="FormDefinitionErrors.AlreadyDeactivated"/>), y
/// borrar uno con respuestas (<see cref="FormDefinitionErrors.HasRecords"/>). Los envíos abiertos y una publicación en curso
/// los sigue diciendo la ruta.</item>
/// <item>Una propuesta guardada deja de resolver cuando ya no se le aplica (dado de baja o borrado): así se sabe que se guardó.</item>
/// </list>
/// </summary>
internal sealed class FormDefinitionActionSource(IFormReader forms) : IAssistantActionSource
{
    private const string TargetPath = "target";
    private const string Module = "forms";

    private static readonly AssistantActionTarget FormTarget = new("GET api/organization/forms/{id}");

    public static IReadOnlyList<AssistantActionDefinition> Actions { get; } =
    [
        new()
        {
            Id = "forms.deactivate",
            Version = 1,
            Kind = AssistantActionKind.Other,
            Requirement = AssistantActionRequirement.Organization(Permissions.Forms.Publish),
            Module = Module,
            SaveRoute = "POST api/organization/forms/{id}/deactivation",
            Confirmation = AssistantActionConfirmation.Dialog,
            ConfirmIn = AssistantActionConfirmIn.Screen,
            Exposure = CapabilityExposure.Organization.Without(CapabilityChannel.Mcp,
                "Dar de baja un formulario afecta canales publicados y requiere revisión en la app."),
            Screen = "business.forms",
            // Deja de ofrecerse en WhatsApp, y sus Flows se deprecan en Meta cuando vencen los envíos abiertos.
            Effect = AssistantActionEffect.ChangesWhatsApp,
            Target = FormTarget,
        },
        new()
        {
            Id = "forms.remove",
            Version = 1,
            Kind = AssistantActionKind.Remove,
            Requirement = AssistantActionRequirement.Organization(Permissions.Forms.Manage),
            Module = Module,
            SaveRoute = "DELETE api/organization/forms/{id}",
            Confirmation = AssistantActionConfirmation.RemoveConfirmation,
            ConfirmIn = AssistantActionConfirmIn.Screen,
            Exposure = CapabilityExposure.Organization.Without(CapabilityChannel.Mcp,
                "Borrar un formulario es definitivo y requiere confirmación en la app."),
            Screen = "business.forms",
            // Si llegó a publicarse, sus Flows se deprecan en Meta.
            Effect = AssistantActionEffect.ChangesWhatsApp,
            Target = FormTarget,
        },
    ];

    // Los dos lugares donde la lista muestra un formulario: los activos («Todos») y los dados de baja.
    private static readonly FormStatusFilter[] SearchedStatuses = [FormStatusFilter.All, FormStatusFilter.Deactivated];

    public IReadOnlyList<AssistantActionDefinition> Definitions => Actions;

    // Sus textos (Action.forms.*) son del módulo y se van con él.
    public ResourceManager Texts => FormsTexts.ResourceManager;

    // Ninguna de sus acciones tiene campos.
    public Task<Result<PagedResult<AssistantActionChoiceRow>>> ListChoicesAsync(AssistantActionChoiceRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return Task.FromResult(Result.Failure<PagedResult<AssistantActionChoiceRow>>(Invalid(request.Field, ValidationError.ErrorCode)));
    }

    public async Task<Result<AssistantActionResolution>> ResolveAsync(AssistantActionDraft draft, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(draft);
        // La pantalla no muestra ningún valor: lo que el modelo agregue no entra.
        if (draft.Values.Count > 0)
            return new ValidationError(draft.Values.Select(value => value.Field).Distinct(StringComparer.Ordinal)
                .ToDictionary(field => field, _ => new[] { ValidationError.ErrorCode }, StringComparer.Ordinal));

        var found = await MatchTargetAsync(draft.Target, cancellationToken);
        if (found.IsFailure) return Invalid(TargetPath, found.Error.Code);
        var form = await forms.FindAsync(found.Value, cancellationToken);
        if (form is null) return Invalid(TargetPath, FormDefinitionErrors.NotFoundCode);
        if (Refusal(draft.Action, form) is { } refusal) return Invalid(TargetPath, refusal.Code);
        return new AssistantActionResolution(draft.Action, form.Id, form.Version, []);
    }

    // Sus campos son fijos: ninguna de sus acciones arma los campos desde su destino.
    public Task<Result<IReadOnlyList<AssistantActionField>>> ReadTargetFieldsAsync(AssistantActionDefinition action, string target,
        CancellationToken cancellationToken) =>
        Task.FromResult(Result.Failure<IReadOnlyList<AssistantActionField>>(ContractErrors.NotImplemented));

    /// <summary>
    /// Vuelve a leer por id el formulario, como está ahora: uno borrado, o al que la acción ya no se aplica (dado de baja, con
    /// respuestas), es <c>NotFound</c>, y la propuesta se ve «ya no disponible» por el destino.
    /// </summary>
    public async Task<Result<AssistantActionReview>> ReviewAsync(AssistantActionResolution resolution, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(resolution);
        return await FindTargetAsync(resolution, cancellationToken) is { } form
            ? new AssistantActionReview(new(form.Id, form.Name, form.Version), [])
            : FormDefinitionErrors.NotFound;
    }

    /// <summary>
    /// El formulario sigue y la acción todavía se le aplica. Las rutas no reciben cuerpo: los envíos abiertos y la publicación en
    /// curso los dice la ruta al guardar, con su 409.
    /// </summary>
    public async Task<Result> ValidateAsync(AssistantActionResolution resolution, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(resolution);
        return await FindTargetAsync(resolution, cancellationToken) is null
            ? Invalid(TargetPath, FormDefinitionErrors.NotFoundCode)
            : Result.Success();
    }

    // Lo busca el lector con su búsqueda, entre los activos y los dados de baja; igual gana y, si no hay, uno solo parecido.
    private async Task<Result<Guid>> MatchTargetAsync(string? text, CancellationToken cancellationToken)
    {
        if (!AssistantActionInputs.IsWritten(text)) return FormDefinitionErrors.NotFound;
        var found = new List<FormSummaryResponse>();
        foreach (var status in SearchedStatuses)
        {
            found.AddRange((await forms.ListAsync(new ListFormsRequest
            {
                Search = AssistantActionInputs.SearchOf(text),
                PageSize = AssistantActionLimits.Candidates,
                Status = status,
            }, cancellationToken)).Items);
        }

        var exact = found.Where(form => AssistantActionInputs.Same(form.Name, text)).ToArray();
        var candidates = exact.Length > 0 ? exact : [.. found.Where(form => AssistantActionInputs.Contains(form.Name, text))];
        if (candidates.Length == 1) return candidates[0].Id;
        // Con varios formularios parecidos no se elige uno: el modelo pregunta cuál.
        return candidates.Length == 0 ? FormDefinitionErrors.NotFound : FormDefinitionErrors.Ambiguous;
    }

    // El formulario de una propuesta guardada, por su id, si la acción todavía se le aplica.
    private async Task<FormStoredDetailRow?> FindTargetAsync(AssistantActionResolution resolution, CancellationToken cancellationToken) =>
        resolution.TargetId is { } id && await forms.FindAsync(id, cancellationToken) is { } form && Refusal(resolution.Action, form) is null
            ? form : null;

    // Lo que la pantalla no ofrece: dar de baja uno sin versión publicada o ya dado de baja, o borrar uno con respuestas.
    private static Error? Refusal(AssistantActionDefinition action, FormStoredDetailRow form) => action.Kind switch
    {
        AssistantActionKind.Remove => form.HasRecords ? FormDefinitionErrors.HasRecords : null,
        _ when form.DeactivatedAtUtc is not null => FormDefinitionErrors.AlreadyDeactivated,
        _ => form.ActiveVersion is null ? FormDefinitionErrors.NotPublished : null,
    };

    private static ValidationError Invalid(string path, string code) => AssistantActionInputs.Invalid(path, code);
}
