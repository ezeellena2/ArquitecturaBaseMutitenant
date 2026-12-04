using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Security;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Resources;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

/// <summary>Sesión durable y mensaje de outbox listos para persistirse en la misma transacción (E14, §6.6 y §6b.2).</summary>
internal sealed record WhatsAppBuiltFlowSession(WhatsAppFlowSession Session, WhatsAppOutboundMessage Outbound, string BodyText)
{
    public override string ToString() => nameof(WhatsAppBuiltFlowSession);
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
        Guid sentByUserId,
        StructuredSendableForm sendable,
        WhatsAppFlowBindingRow binding,
        WhatsAppChannel channel,
        string culture,
        string? customText,
        DateTime nowUtc,
        int effectiveSessionHours,
        DateTime replyExpiresAtUtc)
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
                runtimeList.Add(new WhatsAppFlowRuntimeOption(localId, item.Text, item.Detail));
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

        var runtimeData = WhatsAppFlowBuilder.BuildRuntimeData(sendable.Version, culture, runtimeOptions);
        var dataJson = runtimeData?.ToJsonString(OfferJson);

        var rawToken = tokens.Generate();
        var tokenHash = tokens.Hash(rawToken);
        var expiresAtUtc = nowUtc.AddHours(Math.Max(1, effectiveSessionHours));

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

        var bodyText = string.IsNullOrWhiteSpace(customText)
            ? string.Format(CultureInfo.InvariantCulture, WhatsAppTexts.Get("Flow.DefaultMessage", culture), sendable.Version.Name)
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

        return new WhatsAppBuiltFlowSession(session, outbound, bodyText);
    }
}
