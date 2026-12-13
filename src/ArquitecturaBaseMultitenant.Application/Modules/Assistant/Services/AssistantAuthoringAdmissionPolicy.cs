using ArquitecturaBaseMultitenant.Application.Models.Request;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Tools.Business;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;

internal sealed class AssistantAuthoringAdmissionPolicy(IAssistantAttachmentRepository attachments, AssistantAuthoringTools tools,
    IAssistantConfigurationPolicy configuration, AssistantHomeAuthoringPolicy homeAuthoring)
{
    internal Task<IReadOnlySet<string>> OfferHomeAuthoringAsync(ExecutionActor actor, CancellationToken ct) => homeAuthoring.OfferAsync(actor, ct);

    internal async Task<Result<AssistantAuthoringAdmission?>> ResolveAsync(ExecutionActor actor, Guid conversationId,
        IReadOnlyList<Guid> attachmentIds, AssistantAuthoringKind? kind, CancellationToken ct)
    {
        if (kind is not null && (actor.Access != Access.Business || actor.TenantId is null)) return AccessErrors.Wrong;
        var hasSpreadsheet = false;
        var hasWord = false;
        if (attachmentIds.Count > 0)
        {
            var rows = await attachments.ListAsync(actor.OwnerUserId, actor.Access, conversationId, attachmentIds, ct);
            if (rows.Count != attachmentIds.Count) return AssistantErrors.AttachmentNotFound;
            hasSpreadsheet = rows.Any(row => AssistantAuthoringSpreadsheetPolicy.SafeFileName(row.MediaType) is not null);
            hasWord = rows.Any(row => row.MediaType == FileMediaTypes.WordOpenXml);
            if (rows.Count != 1 && (hasSpreadsheet || hasWord || kind == AssistantAuthoringKind.Form
                && rows.Any(row => StructuredAuthoringExampleMedia.Supports(row.MediaType)))) return AssistantErrors.AttachmentTooMany;
        }

        if (kind is null && !hasSpreadsheet && !hasWord) return Result.Success<AssistantAuthoringAdmission?>(null);
        if (kind == AssistantAuthoringKind.Form && hasSpreadsheet || kind == AssistantAuthoringKind.Catalog && hasWord)
            return AssistantErrors.AttachmentUnsupportedType;
        var required = (hasWord ? AssistantAuthoringKind.Form : kind) switch
        {
            AssistantAuthoringKind.Form => AssistantAuthoringTools.ProposeForm,
            AssistantAuthoringKind.Catalog or null => AssistantAuthoringTools.ProposeCatalog,
            _ => null,
        };
        if (required is null) return AccessErrors.Wrong;

        var keys = await tools.HomeOfferedAsync(ct);
        if (!keys.Contains(required)) return kind is null ? AssistantErrors.AttachmentUnsupportedType : AccessErrors.Wrong;
        var model = await configuration.ResolveAuthoringAsync(ct);
        if (model.IsFailure) return model.Error;
        var offered = kind is null && !hasWord ? keys : keys.Where(key => key == required
            || key is AssistantAuthoringTools.ReadForms or AssistantAuthoringTools.ReadCatalogs).ToHashSet(StringComparer.Ordinal);
        return new AssistantAuthoringAdmission(model.Value, offered);
    }
}

internal sealed record AssistantAuthoringAdmission(AssistantRuntimeConfiguration Configuration, IReadOnlySet<string> Keys);
