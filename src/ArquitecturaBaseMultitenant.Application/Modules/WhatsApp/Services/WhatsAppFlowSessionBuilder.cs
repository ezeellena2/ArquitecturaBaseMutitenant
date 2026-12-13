using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Security;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Resources;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

/// <summary>Sesión durable y mensaje de outbox listos para persistirse en la misma transacción (E14, §6.6 y §6b.2).</summary>
internal sealed record WhatsAppBuiltFlowSession(WhatsAppFlowSession Session, WhatsAppOutboundMessage Outbound, string BodyText,
    WhatsAppOutboundMessage? LocationSkip = null)
{
    internal IReadOnlyList<WhatsAppStoredPrefillValue> AcceptedPrefill { get; init; } = [];
    public override string ToString() => nameof(WhatsAppBuiltFlowSession);
}

internal sealed record WhatsAppFlowReissue(DateTime ExpiresAtUtc, WhatsAppFlowLocationState? LocationState,
    string? ProtectedLocation, Guid? LocationAccountId)
{
    public override string ToString() => nameof(WhatsAppFlowReissue);
}

/// <summary>
/// Numera la oferta dinámica <c>o1..oN</c> (T18), la cifra con <see cref="IPayloadProtector"/> atada a la organización (T19), emite el
/// <c>flow_token</c> de 32 bytes conservando únicamente su SHA-256 y arma el payload interactivo de tipo Flow con textos del sistema en el
/// idioma del destinatario y sin <c>data</c> vacío (T6, T10 y T14).
/// </summary>
internal sealed class WhatsAppFlowSessionBuilder(
    IPayloadProtector protector,
    ISecureTokenGenerator tokens,
    ITenantContext tenantContext)
{
    private static readonly JsonSerializerOptions OfferJson = new(JsonSerializerDefaults.Web)
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    internal WhatsAppBuiltFlowSession Build(
        WhatsAppChat chat,
        StructuredRecipient recipient,
        Guid? sentByUserId,
        StructuredSendableForm sendable,
        WhatsAppFlowBindingRow binding,
        WhatsAppChannel channel,
        string culture,
        string? customText,
        DateTime nowUtc,
        int effectiveSessionHours,
        DateTime replyExpiresAtUtc,
        IReadOnlyList<StructuredCapturedValue>? prefill = null, Guid? sourceDocumentId = null,
        StructuredDocumentAttachment? attachment = null, WhatsAppFlowReissue? reissue = null)
    {
        var runtimeOptions = new Dictionary<Guid, IReadOnlyList<WhatsAppFlowRuntimeOption>>();
        var storedOffers = new List<WhatsAppStoredFieldOffer>();

        foreach (var question in sendable.Version.Questions)
        {
            if (question.CatalogId is null) continue;

            var offered = sendable.Offers.GetValueOrDefault(question.FieldId) ?? [];
            var runtimeList = new List<WhatsAppFlowRuntimeOption>(offered.Count);
            var storedList = new List<WhatsAppStoredOfferedOption>(offered.Count);

            for (var index = 0; index < offered.Count; index++)
            {
                var localId = $"o{index + 1}";
                var item = offered[index];
                runtimeList.Add(new WhatsAppFlowRuntimeOption(localId, item.Text, item.Detail, item.ItemRef.ItemId));
                storedList.Add(new WhatsAppStoredOfferedOption(
                    localId,
                    item.ItemRef.CatalogId,
                    item.ItemRef.ItemId,
                    item.Text,
                    item.Detail,
                    item.Code,
                    item.Value));
            }

            runtimeOptions[question.FieldId] = runtimeList;
            storedOffers.Add(new WhatsAppStoredFieldOffer(question.FieldId, storedList));
        }

        string? protectedOffer = null;
        string? offerHash = null;
        if (storedOffers.Count > 0)
        {
            var offerJson = JsonSerializer.Serialize(storedOffers, OfferJson);
            offerHash = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(offerJson)));
            protectedOffer = protector.Protect(offerJson, tenantContext.RequiredTenantId);
        }

        var runtimeData = WhatsAppFlowBuilder.BuildRuntimeData(sendable.Version, culture, runtimeOptions) ?? new JsonObject();
        if (sourceDocumentId is not null && binding.Profile != WhatsAppFlowLimits.DocumentProfile)
            throw new InvalidOperationException("A source document can only be offered using a document profile.");
        var retainsDocument = binding.Profile == WhatsAppFlowLimits.DocumentProfile && sendable.Version.DocumentAttachmentFieldId is not null;
        if (attachment is not null && (!retainsDocument || attachment.DocumentId != sourceDocumentId
            || attachment.AttachmentFieldId != sendable.Version.DocumentAttachmentFieldId))
            throw new InvalidOperationException("The retained document must match the attachment field of the published flow.");
        if (retainsDocument) WhatsAppFlowBuilder.SetRetainedDocumentData(runtimeData, attachment, culture);
        var acceptedPrefill = prefill is { Count: > 0 }
            ? WhatsAppFlowPrefillPolicy.Append(binding, sendable.Version, runtimeOptions, prefill, culture, runtimeData)
            : [];
        var dataJson = runtimeData.Count == 0 ? null : runtimeData.ToJsonString(OfferJson);

        var rawToken = tokens.Generate();
        var tokenHash = tokens.Hash(rawToken);
        var expiresAtUtc = reissue?.ExpiresAtUtc ?? nowUtc.AddHours(Math.Max(1, effectiveSessionHours));

        var session = recipient.Kind == StructuredRecipientKind.Member
            ? WhatsAppFlowSession.CreateForMember(
                chat.Id,
                recipient.UserId!.Value,
                sentByUserId,
                sendable.Version.VersionId,
                sendable.Version.Number,
                binding.Id,
                sendable.Version.Name,
                culture,
                tokenHash,
                nowUtc,
                expiresAtUtc,
                protectedOffer,
                offerHash)
            : WhatsAppFlowSession.CreateForCustomer(
                chat.Id,
                recipient.ContactId!.Value,
                sentByUserId,
                sendable.Version.VersionId,
                sendable.Version.Number,
                binding.Id,
                sendable.Version.Name,
                culture,
                tokenHash,
                nowUtc,
                expiresAtUtc,
                protectedOffer,
                offerHash);

        if (sourceDocumentId is { } documentId) session.SealSourceDocument(documentId, attachment?.AttachmentFieldId);

        if (acceptedPrefill.Count != 0)
            session.SetProtectedPrefill(protector.Protect(JsonSerializer.Serialize(acceptedPrefill, OfferJson), tenantContext.RequiredTenantId));

        var bodyText = string.IsNullOrWhiteSpace(customText)
            ? WhatsAppTexts.Get("Flow.DefaultMessage", culture).Replace("{0}", sendable.Version.Name, StringComparison.Ordinal)
            : customText.Trim();
        var flowCta = WhatsAppTexts.Get("Flow.OpenButton", culture);

        var hasMetaId = !string.IsNullOrWhiteSpace(binding.MetaFlowId);
        var flowPayload = new WhatsAppOutboundFlow(
            FlowId: hasMetaId ? binding.MetaFlowId : null,
            FlowName: hasMetaId ? null : binding.FlowName,
            FlowToken: rawToken,
            FlowCta: flowCta,
            Screen: WhatsAppFlowLimits.ScreenId,
            DataJson: dataJson);

        var outbound = new WhatsAppOutboundMessage(
            channel.PhoneNumberId,
            chat.WaId,
            string.Empty,
            string.Empty,
            [],
            Body: bodyText,
            ReplyExpiresAtUtc: replyExpiresAtUtc,
            ChannelId: channel.Id,
            Flow: flowPayload);
        outbound.Validate();

        if (reissue?.LocationState is not null)
            session.SealReplacementLocation(reissue.ProtectedLocation, reissue.LocationAccountId);
        if (reissue?.LocationAccountId is { } sourceAccount && acceptedPrefill.Count != 0)
            session.AttributeChatPrefillToAccount(sourceAccount);
        var built = reissue is null && sendable.Version.Questions.FirstOrDefault(question => question.Type == StructuredQuestionType.Location) is { } location
            ? BuildLocationRequest(session, outbound, location)
            : new WhatsAppBuiltFlowSession(session, outbound, bodyText);
        return built with { AcceptedPrefill = acceptedPrefill };
    }

    private WhatsAppBuiltFlowSession BuildLocationRequest(WhatsAppFlowSession session, WhatsAppOutboundMessage flow,
        StructuredFormQuestion location)
    {
        var organization = tenantContext.RequiredTenantId;
        var deferred = new WhatsAppWaitingLocation(location.FieldId, location.Required, flow with { OrganizationId = organization });
        session.RequestLocation(protector.Protect(WhatsAppFlowLocationPayload.Write(deferred), organization));
        var text = WhatsAppTexts.Get("Flow.LocationRequest", session.Culture).Replace("{0}", session.FormName, StringComparison.Ordinal);
        var request = flow with { Flow = null, LocationRequest = true, Body = text, OrganizationId = organization };
        var skip = location.Required ? null : request with
        {
            LocationRequest = false,
            Body = WhatsAppTexts.Get("Flow.LocationOptional", session.Culture),
            ReplyButtons = [new(WhatsAppFlowLocationReply.Create(session.Id), WhatsAppTexts.Get("Flow.LocationSkip", session.Culture))],
        };
        return new WhatsAppBuiltFlowSession(session, request, text, skip);
    }
}
