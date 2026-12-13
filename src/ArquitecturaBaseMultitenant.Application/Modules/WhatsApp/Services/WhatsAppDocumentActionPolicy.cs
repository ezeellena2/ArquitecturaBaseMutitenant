using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Conversations;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Resources;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Users;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

internal sealed class WhatsAppDocumentActionPolicy(ICurrentUser user, IPermissionService permissions,
    WhatsAppAttendancePolicy attendance, IFeatureService features)
{
    internal async Task<bool> CanReadAsync(WhatsAppInbox? inbox, CancellationToken ct) =>
        inbox is { } actual && user.Access == Access.Business && user.UserId is { } member &&
        await features.IsEnabledAsync("forms", ct) &&
        await permissions.HasPermissionAsync(member, Permissions.Forms.RecordsRead, ct) &&
        await attendance.CanAttendAsync(member, actual, ct);

    internal static WhatsAppDocumentActionReasonKind? Reason(string kind) => kind switch
    {
        nameof(WhatsAppDocumentActionReasonKind.DocumentProposed) => WhatsAppDocumentActionReasonKind.DocumentProposed,
        nameof(WhatsAppDocumentActionReasonKind.DocumentAskedAmbiguous) => WhatsAppDocumentActionReasonKind.DocumentAskedAmbiguous,
        nameof(WhatsAppDocumentActionReasonKind.DocumentAskedUnknown) => WhatsAppDocumentActionReasonKind.DocumentAskedUnknown,
        _ => null,
    };

    internal static WhatsAppDocumentAction Tag(WhatsAppDocumentActionReasonKind reason) =>
        reason == WhatsAppDocumentActionReasonKind.DocumentProposed ? WhatsAppDocumentAction.Proposed : WhatsAppDocumentAction.Asked;

    internal static WhatsAppAssistantActionResponse Explain(WhatsAppAssistantAction action, WhatsAppDocumentActionReasonKind reason)
    {
        var proposed = Tag(reason) == WhatsAppDocumentAction.Proposed;
        return new(null, proposed ? ConversationActionKind.OfferForm : ConversationActionKind.AskButtons,
            null, [], null, action.DecidedAtUtc)
        {
            DocumentReason = reason switch
            {
                WhatsAppDocumentActionReasonKind.DocumentProposed => new()
                {
                    Recognized = WhatsAppTexts.Get("Document.ReasonRecognized"),
                    Read = WhatsAppTexts.Get("Document.ReasonRead"),
                    Verified = WhatsAppTexts.Get("Document.ReasonVerified"),
                },
                WhatsAppDocumentActionReasonKind.DocumentAskedAmbiguous => new()
                {
                    Uncertain = WhatsAppTexts.Get("Document.ReasonAmbiguous"),
                },
                _ => new() { Uncertain = WhatsAppTexts.Get("Document.ReasonUnknown") },
            },
        };
    }
}
