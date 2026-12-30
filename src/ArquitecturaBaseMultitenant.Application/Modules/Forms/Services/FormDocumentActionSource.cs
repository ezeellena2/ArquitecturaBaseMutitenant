using System.Globalization;
using System.Resources;
using ArquitecturaBaseMultitenant.Application.Common.Formatting;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.AssistantActions;
using ArquitecturaBaseMultitenant.Application.Models.Capabilities;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Resources;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

/// <summary>Acciones del asistente sobre documentos recibidos: descartar, volver a abrir y registrar en un formulario.</summary>
internal sealed class FormDocumentActionSource(IFormDocumentActionReader documents) : IAssistantActionWithoutFieldsSource
{
    private const string Route = "api/organization/forms/documents/{id}";
    private const string TargetField = "target";
    private const string DiscardId = "formdocuments.discard";
    private const string ReopenId = "formdocuments.reopen";
    internal const string ReopenActionKey = ReopenId + "@1";
    private const string RecordId = "formdocuments.record";
    internal const string DiscardActionKey = DiscardId + "@1";
    internal const string RecordActionKey = RecordId + "@1";

    private static IReadOnlyList<AssistantActionDefinition> Actions { get; } =
    [
        new()
        {
            Id = DiscardId,
            Version = 1,
            Kind = AssistantActionKind.Other,
            Requirement = AssistantActionRequirement.Organization(Permissions.Forms.RecordsRead),
            Module = "forms",
            SaveRoute = "POST " + Route + "/discard",
            Target = new("GET " + Route),
            Confirmation = AssistantActionConfirmation.RemoveConfirmation,
            ConfirmIn = AssistantActionConfirmIn.Screen,
            Exposure = CapabilityExposure.Organization.Without(CapabilityChannel.Mcp,
                "Las decisiones sobre documentos conservan a la persona que revisa en la app."),
            Screen = "business.forms.documents",
        },
        new()
        {
            Id = ReopenId,
            Version = 1,
            Kind = AssistantActionKind.Other,
            Requirement = AssistantActionRequirement.Organization(Permissions.Forms.RecordsRead),
            Module = "forms",
            SaveRoute = "POST " + Route + "/reopen",
            Target = new("GET " + Route),
            Confirmation = AssistantActionConfirmation.Dialog,
            ConfirmIn = AssistantActionConfirmIn.Chat,
            Exposure = CapabilityExposure.Organization.Without(CapabilityChannel.Mcp,
                "Las decisiones sobre documentos conservan a la persona que revisa en la app."),
            Screen = "business.forms.documents",
        },
        new()
        {
            Id = RecordId,
            Version = 1,
            Kind = AssistantActionKind.Other,
            Requirement = AssistantActionRequirement.Organization(Permissions.Forms.RecordsRead),
            Module = "forms",
            SaveRoute = "POST " + Route + "/record",
            Target = new("GET " + Route),
            Confirmation = AssistantActionConfirmation.Page,
            ConfirmIn = AssistantActionConfirmIn.Screen,
            Exposure = CapabilityExposure.Organization.Without(CapabilityChannel.Mcp,
                "Pasar un documento al formulario requiere revisar los datos leídos en la app."),
            Screen = "business.forms.documents",
            Effect = AssistantActionEffect.SendsMessage,
        },
    ];

    public IReadOnlyList<AssistantActionDefinition> Definitions => Actions;
    public ResourceManager Texts => FormsTexts.ResourceManager;

    public async Task<Result<AssistantActionResolution>> ResolveAsync(AssistantActionDraft draft, CancellationToken ct)
    {
        if (draft.Values.Count != 0)
            return AssistantActionInputs.Invalid(draft.Values[0].Field, ValidationError.ErrorCode);
        if (draft.CompanyId is not null) return InvalidTarget();

        var record = draft.Action.Key == RecordActionKey;
        var reopen = draft.Action.Key == ReopenActionKey;
        var target = draft.TargetId is { } id ? await documents.FindAsync(id, record, ct, reopen)
            : !draft.RequireExactReferences && draft.Target is { Length: <= TextLimits.FileDownloadName } name
                && AssistantActionInputs.IsWritten(name) ? await documents.FindNamedAsync(name.Trim(), record, ct, reopen) : null;
        return target is null ? InvalidTarget() : new AssistantActionResolution(draft.Action, target.Id, target.Version, []);
    }

    public async Task<Result<AssistantActionReview>> ReviewAsync(AssistantActionResolution resolution, CancellationToken ct) =>
        resolution.TargetId is { } id
        && await documents.FindAsync(id, resolution.Action.Key == RecordActionKey, ct, resolution.Action.Key == ReopenActionKey) is { } current
            ? new AssistantActionReview(new(current.Id, current.Label, current.Version, null), [])
            {
                Effect = current.ReopenDays is { } days ? DisplayFormatter.FormatResource(
                    FormsTexts.Get(days == 1 ? "Proposal.ReopenDay" : "Proposal.ReopenDays"), CultureInfo.CurrentCulture, days) : null,
                NeedsScreen = resolution.Action.Key == ReopenActionKey && current.ReopenDays is null,
            } : FormDocumentErrors.NotFound;

    async Task<Result<AssistantActionSaveRequest>> IAssistantActionPreparationSource.PrepareSaveAsync(AssistantActionResolution resolution,
        uint? expectedVersion, bool writing, CancellationToken ct)
    {
        var record = resolution.Action.Key == RecordActionKey;
        if (resolution.TargetId is not { } id || await documents.FindAsync(id, record, ct, resolution.Action.Key == ReopenActionKey) is not { } target)
            return writing ? FormDocumentErrors.NotFound : InvalidTarget();
        var version = expectedVersion ?? resolution.BaseVersion;
        if (version != target.Version) return RequestErrors.ConcurrencyConflict;

        object request = record
            ? new RecordFormDocumentActionRequest(id, target.Version)
            : resolution.Action.Key == ReopenActionKey ? new ReopenFormDocumentActionRequest(id, target.Version)
            : new DiscardFormDocumentActionRequest(id, target.Version);
        return new AssistantActionSaveRequest(request);
    }

    private static ValidationError InvalidTarget() => AssistantActionInputs.Invalid(TargetField, FormDocumentErrors.NotFound.Code);
}
