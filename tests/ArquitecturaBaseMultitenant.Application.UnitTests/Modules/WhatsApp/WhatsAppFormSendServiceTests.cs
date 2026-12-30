using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Identity;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Security;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Messaging;
using ArquitecturaBaseMultitenant.Application.Models.OrganizationUsers;
using ArquitecturaBaseMultitenant.Application.Models.Retention;
using ArquitecturaBaseMultitenant.Application.Models.Roles;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Models.Tenancy;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Resources;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Validation;
using ArquitecturaBaseMultitenant.Application.Services.Features;
using ArquitecturaBaseMultitenant.Application.UnitTests.TestDoubles;
using ArquitecturaBaseMultitenant.Domain.Authentication;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Messaging;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Users;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.WhatsApp;

public sealed partial class WhatsAppFormSendServiceTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task ListForms_hides_button_when_forms_unavailable_grays_with_reason_and_flags_unpublished_waba()
    {
        var harness = new Harness();

        harness.FormSource.Available = false;
        var hidden = await harness.Service.ListFormsAsync(WhatsAppInbox.Internal, harness.InternalChat.Id, new WhatsAppSendableFormListRequest(), Ct);
        Assert.True(hidden.IsSuccess);
        Assert.False(hidden.Value.Available);
        Assert.Null(hidden.Value.Reason);
        Assert.Empty(hidden.Value.Forms.Items);

        harness.FormSource.Available = true;
        harness.FormSource.Choices = [];
        var noForms = await harness.Service.ListFormsAsync(WhatsAppInbox.Internal, harness.InternalChat.Id, new WhatsAppSendableFormListRequest(), Ct);
        Assert.False(noForms.Value.Available);
        Assert.Equal(WhatsAppTexts.Get("WhatsApp.Chat.FormUnavailable"), noForms.Value.Reason);

        var versionWithFlow = Guid.NewGuid();
        var versionWithoutFlow = Guid.NewGuid();
        harness.Bindings.Rows.Add(new WhatsAppFlowBindingRow(
            Guid.NewGuid(), Guid.NewGuid(), versionWithFlow, harness.Channel.WabaId, "99112233", "Flow · v1 · aabbccdd",
            WhatsAppFlowPublicationStep.Verify, WhatsAppFlowBindingState.Published, WhatsAppFlowLimits.Profile,
            new string('a', 64), """{"profile":"flow-static-7.3-r9","fields":[]}""", null));

        harness.FormSource.Choices =
        [
            new StructuredFormChoice(Guid.NewGuid(), versionWithFlow, 1, "Con Flow", "CF", 2, [], []),
            new StructuredFormChoice(Guid.NewGuid(), versionWithoutFlow, 2, "Sin Flow", "SF", 0, [], [],
                AppOnly: true, PublishedWithoutNumber: true),
            new StructuredFormChoice(Guid.NewGuid(), Guid.NewGuid(), 1, "En la app", "APP", 0, [], [], AppOnly: true),
            new StructuredFormChoice(Guid.NewGuid(), versionWithFlow, 3, "Con tope", "CT", 1, [],
                [new StructuredOfferProblem(Guid.NewGuid(), "Fallas", FormOfferErrors.TooManyOptionsCode, null, 20)]),
        ];

        // Un envío pendiente (OutboxStatus.Pending) apaga el botón; uno «Sin confirmar» (240) no bloquea.
        harness.ConversationReader.HasPendingOutbound = true;
        var pendingBlocked = await harness.Service.ListFormsAsync(WhatsAppInbox.Internal, harness.InternalChat.Id, new WhatsAppSendableFormListRequest(), Ct);
        Assert.False(pendingBlocked.Value.Available);
        Assert.Equal(WhatsAppTexts.Get("WhatsApp.Chat.SendPending"), pendingBlocked.Value.Reason);

        harness.ConversationReader.HasPendingOutbound = false;
        var ready = await harness.Service.ListFormsAsync(WhatsAppInbox.Internal, harness.InternalChat.Id, new WhatsAppSendableFormListRequest(), Ct);
        Assert.True(ready.Value.Available);
        Assert.Null(ready.Value.Reason);
        Assert.Equal("en-US", ready.Value.Culture);
        Assert.Empty(Assert.IsType<WhatsAppSendableFormResponse>(ready.Value.Forms.Items[0]).OfferProblems);
        var app = Assert.IsType<WhatsAppAppOnlyFormResponse>(ready.Value.Forms.Items[2]);
        Assert.True(app.AppOnly);
        Assert.Equal("En la app", app.Name);
        var serialized = JsonSerializer.SerializeToElement<WhatsAppFormChoiceResponse>(app, JsonSerializerOptions.Web);
        Assert.Equal(["appOnly", "definitionId", "name", "prefix"],
            serialized.EnumerateObject().Select(property => property.Name).Order());
        var problem = Assert.Single(Assert.IsType<WhatsAppSendableFormResponse>(ready.Value.Forms.Items[1]).OfferProblems);
        Assert.Equal(WhatsAppErrors.FlowNotPublishedForNumberCode, problem.Code);
        Assert.Null(problem.FieldId);
        Assert.Null(problem.MaxOptions);
        var overLimit = Assert.Single(Assert.IsType<WhatsAppSendableFormResponse>(ready.Value.Forms.Items[3]).OfferProblems);
        Assert.Equal((FormOfferErrors.TooManyOptionsCode, (int?)null, (int?)20), (overLimit.Code, overLimit.MinSelections, overLimit.MaxOptions));

        // Si en Internos la persona dejó de ser miembro activo, el botón queda apagado con NotEmployee.
        harness.ActiveMembers.ActiveMemberUserId = null;
        var notEmployee = await harness.Service.ListFormsAsync(WhatsAppInbox.Internal, harness.InternalChat.Id, new WhatsAppSendableFormListRequest(), Ct);
        Assert.False(notEmployee.Value.Available);
        Assert.Equal(WhatsAppTexts.Get("WhatsApp.Chat.NotEmployee"), notEmployee.Value.Reason);
    }

    [Fact]
    public async Task SendForm_rejects_invalid_inputs_and_enforces_conversation_employee_offer_and_waba_rules()
    {
        var harness = new Harness();

        var invalidText = await harness.Service.SendFormAsync(
            WhatsAppInbox.Internal, harness.InternalChat.Id, new SendWhatsAppFormRequest(Guid.NewGuid(), Guid.NewGuid(), "   "), Ct);
        Assert.True(invalidText.IsFailure);
        Assert.Equal(0, harness.UnitOfWork.Transactions);

        var defId = Guid.NewGuid();
        var verId = Guid.NewGuid();
        var fieldId = Guid.NewGuid();
        var version = SampleVersion(defId, verId, "Visita a cliente", fieldId);

        // Problema de la oferta dinámica -> Forms.Offer.*
        harness.FormSource.Sendable = new StructuredSendableForm(
            version,
            new Dictionary<Guid, IReadOnlyList<StructuredOfferedOption>>(),
            [new StructuredOfferProblem(fieldId, "Producto", FormOfferErrors.NoOptionsCode)]);
        var offerRejected = await harness.Service.SendFormAsync(
            WhatsAppInbox.Internal, harness.InternalChat.Id, new SendWhatsAppFormRequest(defId, verId, null), Ct);
        Assert.Equal(FormOfferErrors.NoOptionsCode, offerRejected.Error.Code);
        Assert.Null(offerRejected.Error.Metadata);

        // A quien lo recibe le falta un dato (E16) -> el problema dice cuál, nunca las opciones.
        harness.FormSource.Sendable = new StructuredSendableForm(
            version,
            new Dictionary<Guid, IReadOnlyList<StructuredOfferedOption>>(),
            [new StructuredOfferProblem(fieldId, "Producto", FormOfferErrors.RecipientDataMissingCode, DataName: "Zona")]);
        var dataMissing = await harness.Service.SendFormAsync(
            WhatsAppInbox.Internal, harness.InternalChat.Id, new SendWhatsAppFormRequest(defId, verId, null), Ct);
        Assert.Equal((FormOfferErrors.RecipientDataMissingCode, (object?)"Zona"),
            (dataMissing.Error.Code, dataMissing.Error.Metadata![StructuredOfferProblem.DataNameKey]));

        // Oferta válida pero sin binding publicado en la WABA del número -> WhatsApp.Flow.NotPublishedForNumber
        harness.FormSource.Sendable = new StructuredSendableForm(
            version,
            new Dictionary<Guid, IReadOnlyList<StructuredOfferedOption>>
            {
                [fieldId] = [new StructuredOfferedOption(new StructuredCatalogItemRef(Guid.NewGuid(), Guid.NewGuid()), "Opción A", "Detalle A", "A1")],
            },
            []);
        var noBinding = await harness.Service.SendFormAsync(
            WhatsAppInbox.Internal, harness.InternalChat.Id, new SendWhatsAppFormRequest(defId, verId, null), Ct);
        Assert.Equal(WhatsAppErrors.FlowNotPublishedForNumberCode, noBinding.Error.Code);

        // Con binding publicado, probamos TakenByOther, SendPending, NotEmployee, ReadOnly, WindowClosed y PaymentRequired.
        harness.Bindings.Rows.Add(new WhatsAppFlowBindingRow(
            Guid.NewGuid(), Guid.NewGuid(), verId, harness.Channel.WabaId, null, "Visita a cliente · v1 · aabbccdd",
            WhatsAppFlowPublicationStep.Verify, WhatsAppFlowBindingState.Published, WhatsAppFlowLimits.Profile,
            new string('a', 64), """{"profile":"flow-static-7.3-r9","fields":[]}""", null));

        var otherUser = Guid.NewGuid();
        harness.Names.Map[otherUser] = "Ana Gómez";
        harness.InternalChat.Take(otherUser, harness.NowUtc);
        var takenByOther = await harness.Service.SendFormAsync(
            WhatsAppInbox.Internal, harness.InternalChat.Id, new SendWhatsAppFormRequest(defId, verId, null), Ct);
        Assert.Equal(WhatsAppErrors.ConversationTakenByOtherCode, takenByOther.Error.Code);
        Assert.Equal("Ana Gómez", takenByOther.Error.Metadata!["takenBy"]);

        harness.InternalChat.Transfer(null, null, harness.NowUtc);
        harness.ConversationReader.HasPendingOutbound = true;
        var sendPending = await harness.Service.SendFormAsync(
            WhatsAppInbox.Internal, harness.InternalChat.Id, new SendWhatsAppFormRequest(defId, verId, null), Ct);
        Assert.Equal(WhatsAppErrors.ChatSendPendingCode, sendPending.Error.Code);
        harness.ConversationReader.HasPendingOutbound = false;

        harness.ActiveMembers.ActiveMemberUserId = null;
        var notEmployee = await harness.Service.SendFormAsync(
            WhatsAppInbox.Internal, harness.InternalChat.Id, new SendWhatsAppFormRequest(defId, verId, null), Ct);
        Assert.Equal(WhatsAppErrors.ChatNotEmployeeCode, notEmployee.Error.Code);
        harness.ActiveMembers.ActiveMemberUserId = harness.MemberUserId;

        harness.Channels.Current = null;
        var readOnly = await harness.Service.SendFormAsync(
            WhatsAppInbox.Internal, harness.InternalChat.Id, new SendWhatsAppFormRequest(defId, verId, null), Ct);
        Assert.Equal(WhatsAppErrors.ConversationReadOnlyCode, readOnly.Error.Code);

        harness.Channels.Current = harness.ChannelWithoutPayment;
        harness.Channels.ExhaustFreeQuota = true;
        var paymentRequired = await harness.Service.SendFormAsync(
            WhatsAppInbox.Internal, harness.InternalChat.Id, new SendWhatsAppFormRequest(defId, verId, null), Ct);
        Assert.Equal(WhatsAppErrors.ConversationPaymentRequiredCode, paymentRequired.Error.Code);
        harness.Channels.ExhaustFreeQuota = false;
        harness.Channels.Current = harness.Channel;

        harness.Fixture.TimeProvider.Advance(TimeSpan.FromHours(25));
        var windowClosed = await harness.Service.SendFormAsync(
            WhatsAppInbox.Internal, harness.InternalChat.Id, new SendWhatsAppFormRequest(defId, verId, null), Ct);
        Assert.Equal(WhatsAppErrors.ConversationWindowClosedCode, windowClosed.Error.Code);

        // Si quien atiende perdió el acceso o fue suspendida antes del lock (KAN-82), responde 404 sin consultar la oferta ni tomar el chat.
        var callsBefore = harness.FormSource.FindSendableCalls;
        harness.Users.Active.Clear();
        var suspended = await harness.Service.SendFormAsync(
            WhatsAppInbox.Internal, harness.InternalChat.Id, new SendWhatsAppFormRequest(defId, verId, null), Ct);
        Assert.Equal(WhatsAppErrors.ConversationNotFoundCode, suspended.Error.Code);
        Assert.Equal(callsBefore, harness.FormSource.FindSendableCalls);
        Assert.Null(harness.InternalChat.AssigneeUserId);
    }

    [Fact]
    public async Task SendForm_uses_recipient_culture_protects_offer_enqueues_reply_and_preserves_old_session_expiry_when_ceiling_drops()
    {
        var harness = new Harness();
        var defId = Guid.NewGuid();
        var verId = Guid.NewGuid();
        var fieldId = Guid.NewGuid();
        var catalogId = Guid.NewGuid();
        var item1 = Guid.NewGuid();
        var item2 = Guid.NewGuid();
        var bindingId = Guid.NewGuid();
        var version = SampleVersion(defId, verId, "Visita a cliente", fieldId);

        harness.FormSource.Sendable = new StructuredSendableForm(
            version,
            new Dictionary<Guid, IReadOnlyList<StructuredOfferedOption>>
            {
                [fieldId] =
                [
                    new StructuredOfferedOption(new StructuredCatalogItemRef(catalogId, item1), "2 4 D 100%", "Bidón 20 L", "P-01", "20"),
                    new StructuredOfferedOption(new StructuredCatalogItemRef(catalogId, item2), "Atrazina", null, "P-02", null),
                ],
            },
            []);

        // Binding publicado sin MetaFlowId («Salió» en revisión): el payload debe salir con flow_name.
        harness.Bindings.Rows.Add(new WhatsAppFlowBindingRow(
            bindingId, Guid.NewGuid(), verId, harness.Channel.WabaId, null, "Visita a cliente · v1 · aabbccdd",
            WhatsAppFlowPublicationStep.Verify, WhatsAppFlowBindingState.Published, WhatsAppFlowLimits.Profile,
            new string('a', 64), """{"profile":"flow-static-7.3-r9","fields":[]}""", null));

        // La organización eligió 96 h y Plataforma permite 168 h -> vence en 96 h.
        harness.SettingsReader.Organization = new WhatsAppOrganizationSettingsRow(90, 1, FlowSessionHours: 96);
        harness.SettingsReader.Platform = new WhatsAppPlatformSettingsRow(["AR"], 90, 3650, 1, MaxFlowSessionHours: 168);

        var firstSent = await harness.Service.SendFormAsync(
            WhatsAppInbox.Internal, harness.InternalChat.Id, new SendWhatsAppFormRequest(defId, verId, Text: null), Ct);
        Assert.True(firstSent.IsSuccess);
        Assert.Equal(harness.OperatorUserId, harness.InternalChat.AssigneeUserId);

        var firstSession = Assert.Single(harness.Sessions.Added);
        Assert.Equal(firstSent.Value.SessionId, firstSession.Id);
        Assert.Equal("en-US", firstSession.Culture);
        Assert.Equal(harness.NowUtc, firstSession.SentAtUtc);
        Assert.Equal(harness.NowUtc.AddHours(96), firstSession.ExpiresAtUtc);
        Assert.NotNull(firstSession.ProtectedOffer);
        Assert.StartsWith("protected:", firstSession.ProtectedOffer, StringComparison.Ordinal);
        Assert.DoesNotContain(harness.Tokens.LastRawToken, firstSession.ProtectedOffer, StringComparison.Ordinal);
        Assert.NotEqual(harness.Tokens.LastRawToken, firstSession.TokenHash);

        var savedMessage = Assert.Single(harness.Chats.AddedMessages);
        Assert.Equal(firstSent.Value.MessageId, savedMessage.Id);
        Assert.Equal(WhatsAppChatMessageKind.Form, savedMessage.Kind);
        Assert.Equal(firstSession.Id, savedMessage.FlowSessionId);
        Assert.Equal("Complete the form “Visita a cliente”.", savedMessage.Text);

        var enqueued = Assert.Single(harness.Outbox.Enqueued);
        Assert.Equal("whatsapp", enqueued.Channel);
        Assert.Equal(OutboxPriority.Reply, enqueued.Options!.Priority);
        var outbound = JsonSerializer.Deserialize<WhatsAppOutboundMessage>(enqueued.Payload)!;
        Assert.Equal("Complete the form “Visita a cliente”.", outbound.Body);
        Assert.NotNull(outbound.Flow);
        Assert.Null(outbound.Flow!.FlowId);
        Assert.Equal("Visita a cliente · v1 · aabbccdd", outbound.Flow.FlowName);
        Assert.Equal("Open form", outbound.Flow.FlowCta);
        Assert.Equal(harness.Tokens.LastRawToken, outbound.Flow.FlowToken);
        using (var dataDoc = JsonDocument.Parse(outbound.Flow.DataJson!))
        {
            var optionsArray = dataDoc.RootElement.GetProperty($"field_{fieldId:N}");
            Assert.Equal("o1", optionsArray[0].GetProperty("id").GetString());
            Assert.Equal("2 4 D 100%", optionsArray[0].GetProperty("title").GetString());
            Assert.Equal("Bidón 20 L", optionsArray[0].GetProperty("description").GetString());
            Assert.Equal("o2", optionsArray[1].GetProperty("id").GetString());
            Assert.False(optionsArray[1].TryGetProperty("description", out _));
        }

        // Ahora Plataforma baja el máximo a 48 h: la primera sesión conserva sus +96 h, lo guardado sigue en 96 y la nueva vence en +48 h.
        harness.SettingsReader.Platform = new WhatsAppPlatformSettingsRow(["AR"], 90, 3650, 2, MaxFlowSessionHours: 48);
        harness.AccountCultures.PhoneCulture = null; // Cliente sin cuenta -> usa DefaultCulture de la organización (es-AR).
        var secondSent = await harness.Service.SendFormAsync(
            WhatsAppInbox.Customers, harness.CustomerChat.Id, new SendWhatsAppFormRequest(defId, verId, Text: null), Ct);
        Assert.True(secondSent.IsSuccess);
        Assert.Equal(harness.NowUtc.AddHours(96), firstSession.ExpiresAtUtc);
        var secondSession = harness.Sessions.Added[1];
        Assert.Equal("es-AR", secondSession.Culture);
        Assert.Equal(harness.NowUtc.AddHours(48), secondSession.ExpiresAtUtc);
        Assert.Equal("Completá el formulario «Visita a cliente».", harness.Chats.AddedMessages[1].Text);
    }

    [Theory]
    [InlineData(true, true)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(false, false)]
    public async Task SendForm_waits_for_location_or_an_optional_skip_before_enqueuing_the_flow(bool required, bool formsRemainEnabled)
    {
        var harness = new Harness();
        var definitionId = Guid.NewGuid();
        var versionId = Guid.NewGuid();
        var locationId = Guid.NewGuid();
        var template = SampleVersion(definitionId, versionId, "Visita", Guid.NewGuid());
        var location = new StructuredFormQuestion(locationId, StructuredQuestionType.Location, "Ubicación", null, required,
            null, null, null, null, null, null, []);
        var version = template with { Questions = [template.Questions[1], location] };
        harness.FormSource.Sendable = new StructuredSendableForm(version, new Dictionary<Guid, IReadOnlyList<StructuredOfferedOption>>(), []);
        harness.Bindings.Rows.Add(new WhatsAppFlowBindingRow(
            Guid.NewGuid(), Guid.NewGuid(), versionId, harness.Channel.WabaId, null, "Visita · v1",
            WhatsAppFlowPublicationStep.Verify, WhatsAppFlowBindingState.Published, WhatsAppFlowLimits.Profile,
            new string('a', 64), """{"profile":"flow-static-7.3-r9","fields":[]}""", null));

        var sent = await harness.Service.SendFormAsync(WhatsAppInbox.Internal, harness.InternalChat.Id,
            new SendWhatsAppFormRequest(definitionId, versionId, Text: null), Ct);
        Assert.True(sent.IsSuccess, sent.IsFailure ? sent.Error.Code : null);
        var session = Assert.Single(harness.Sessions.Added);
        Assert.Equal(WhatsAppFlowLocationState.Requested, session.LocationState);
        Assert.StartsWith($"protected:{harness.TenantId:N}:", session.ProtectedLocation, StringComparison.Ordinal);
        Assert.DoesNotContain(harness.Tokens.LastRawToken, session.ProtectedLocation, StringComparison.Ordinal);

        var requests = harness.Outbox.Enqueued.Select(entry => JsonSerializer.Deserialize<WhatsAppOutboundMessage>(entry.Payload)!).ToArray();
        Assert.Equal(required ? 1 : 2, requests.Length);
        Assert.True(requests[0].LocationRequest);
        Assert.All(requests, request => Assert.Null(request.Flow));

        harness.FormSource.Available = formsRemainEnabled;
        var now = harness.NowUtc.AddMinutes(1);
        var skip = WhatsAppMessage.Create(harness.Channel.PhoneNumberId, "wamid.skip", WhatsAppMessage.InboundEventType,
            WhatsAppMessageDirection.Inbound, WhatsAppMessageKind.Interactive, WhatsAppMessageStatus.Pending, now, now,
            replyId: WhatsAppFlowLocationReply.Create(session.Id), channelId: harness.Channel.Id);
        var skipped = await harness.LocationWriter.RecordAsync(new(skip, null, null, null, false),
            harness.InternalChat, harness.TenantId, now, now, Ct);
        if (required || !formsRemainEnabled)
        {
            Assert.Null(skipped);
            Assert.Equal(WhatsAppFlowLocationState.Requested, session.LocationState);
            Assert.Equal(requests.Length, harness.Outbox.Enqueued.Count);
            var point = new StructuredRecordLocation(-34.603722m, -58.381592m, 10m);
            var cipher = harness.Protector.Protect(WhatsAppFlowLocationPayload.Write(point), harness.TenantId);
            var incoming = WhatsAppMessage.Create(harness.Channel.PhoneNumberId, "wamid.location", WhatsAppMessage.InboundEventType,
                WhatsAppMessageDirection.Inbound, WhatsAppMessageKind.Unsupported, WhatsAppMessageStatus.Pending, now, now,
                encryptedText: cipher, originalUserId: harness.MemberUserId, originalMethodId: Guid.NewGuid(),
                channelId: harness.Channel.Id, contentType: WhatsAppMessage.LocationContentType);
            var context = new WhatsAppInboundContext(incoming, null, null, null, true, OriginalMethodOwned: true);
            Assert.Null(await harness.LocationWriter.RecordAsync(context, harness.InternalChat, Guid.NewGuid(), now, now, Ct));
            var reassigned = await harness.LocationWriter.RecordAsync(context with { OriginalMethodOwned = false },
                harness.InternalChat, harness.TenantId, now, now, Ct);
            Assert.NotNull(reassigned);
            Assert.Null(reassigned.Text);
            Assert.Null(reassigned.LocationAccountId);
            var deleting = await harness.LocationWriter.RecordAsync(context, harness.InternalChat, harness.TenantId, now, now, Ct);
            Assert.NotNull(deleting);
            Assert.Null(deleting.Text);
            Assert.Null(deleting.LocationAccountId);
            Assert.Equal(WhatsAppFlowLocationState.Requested, session.LocationState);
            Assert.Equal(requests.Length, harness.Outbox.Enqueued.Count);

            harness.Users.Active.Add(harness.MemberUserId);
            var received = await harness.LocationWriter.RecordAsync(context, harness.InternalChat, harness.TenantId, now, now, Ct);
            Assert.NotNull(received);
            Assert.Equal(harness.MemberUserId, received.LocationAccountId);
            if (!formsRemainEnabled)
            {
                Assert.Equal(WhatsAppFlowLocationState.Requested, session.LocationState);
                Assert.Equal(requests.Length, harness.Outbox.Enqueued.Count);
                return;
            }
            Assert.Equal(WhatsAppFlowLocationState.Received, session.LocationState);
            Assert.Equal(harness.MemberUserId, session.LocationAccountId);
            var pending = harness.Protector.Unprotect(session.ProtectedLocation!, harness.TenantId);
            Assert.Equal(new WhatsAppCapturedLocation(locationId, point), WhatsAppFlowLocationPayload.Read<WhatsAppCapturedLocation>(pending));
            await harness.LocationWriter.RecordAsync(context, harness.InternalChat, harness.TenantId, now, now, Ct);
        }
        else
        {
            Assert.NotNull(skipped);
            Assert.Equal(WhatsAppFlowLocationState.Skipped, session.LocationState);
            Assert.Null(session.ProtectedLocation);
        }

        var actual = Assert.Single(harness.Outbox.Enqueued.Skip(requests.Length));
        var outbound = JsonSerializer.Deserialize<WhatsAppOutboundMessage>(actual.Payload)!;
        Assert.Equal(harness.Tokens.LastRawToken, outbound.Flow?.FlowToken);
    }

    private static StructuredFormVersion SampleVersion(Guid definitionId, Guid versionId, string name, Guid catalogFieldId) =>
        new(
            definitionId,
            versionId,
            Number: 1,
            Prefix: "VIS",
            Name: name,
            Audience: StructuredFormAudience.Both,
            SubmitLabel: "Enviar",
            Questions:
            [
                new StructuredFormQuestion(catalogFieldId, StructuredQuestionType.Choice, "Producto", null, true,
                    null, null, null, null, Guid.NewGuid(), null, []),
                new StructuredFormQuestion(Guid.NewGuid(), StructuredQuestionType.YesNo, "¿Conforme?", null, true,
                    null, null, null, null, null, null, []),
            ],
            Titles: [],
            ContentHash: new string('e', 64));

    private sealed class Harness
    {
        public ServiceFixture<WhatsAppFormSendService> Fixture { get; } = new(
            new WhatsAppSendableFormListRequestValidator(),
            new SendWhatsAppFormRequestValidator());

        public DateTime NowUtc => Fixture.TimeProvider.GetUtcNow().UtcDateTime;
        public Guid TenantId { get; } = Guid.NewGuid();
        public Guid OperatorUserId { get; } = Guid.NewGuid();
        public Guid MemberUserId { get; } = Guid.NewGuid();
        public Guid CustomerId { get; } = Guid.NewGuid();

        public FakeFormSource FormSource { get; } = new();
        public FakeBindingReader Bindings { get; } = new();
        public FakeAccountCultureReader AccountCultures { get; } = new();
        public FakeTenantSettingsReader TenantSettings { get; }
        public FakeConversationReader ConversationReader { get; }
        public FakeChannelRepository Channels { get; }
        public FakeActiveMemberPhoneReader ActiveMembers { get; }
        public FakeNameReader Names { get; } = new();
        public FakeChatRepository Chats { get; }
        public FakeSessionRepository Sessions { get; } = new();
        public FakeSettingsReader SettingsReader { get; } = new();
        public FakeOutbox Outbox { get; } = new();
        public FakeTokenGenerator Tokens { get; } = new();
        public FakeUnitOfWork UnitOfWork { get; } = new();
        public ActiveUsers Users { get; }

        public WhatsAppChannel Channel { get; }
        public WhatsAppChannel ChannelWithoutPayment { get; }
        public WhatsAppChat InternalChat { get; }
        public WhatsAppChat CustomerChat { get; }
        public WhatsAppFormSendService Service { get; }
        public WhatsAppFormIssuer Issuer { get; }
        public PrefixPayloadProtector Protector { get; } = new();
        public WhatsAppFlowLocationWriter LocationWriter { get; }
        public WhatsAppChatPrefillWriter PrefillWriter { get; }
        public FakeDocumentResendSource DocumentResendSource { get; } = new();
        public List<WhatsAppAssistantAction> AssistantActions { get; } = [];

        public Harness()
        {
            Channel = WhatsAppChannel.Connect(
                TenantId, null, "pn-1", "waba-1", PhoneNumber.Create("+5491155550100").Value, "Org",
                coexistence: false, hasPayment: true, WhatsAppChannelSource.Signup, "America/Argentina/Buenos_Aires", NowUtc, WhatsAppQualityRating.Green);
            ChannelWithoutPayment = WhatsAppChannel.Connect(
                TenantId, null, "pn-2", "waba-1", PhoneNumber.Create("+5491155550101").Value, "Org",
                coexistence: false, hasPayment: false, WhatsAppChannelSource.Signup, "America/Argentina/Buenos_Aires", NowUtc, WhatsAppQualityRating.Green);

            var memberPhone = PhoneNumber.Create("+5491155551111").Value;
            var customerPhone = PhoneNumber.Create("+5491155552222").Value;
            InternalChat = WhatsAppChat.ForMember(Channel.Id, memberPhone, MemberUserId, NowUtc);
            InternalChat.RecordInbound(NowUtc, "Hola");
            CustomerChat = WhatsAppChat.ForCustomer(Channel.Id, customerPhone, CustomerId, NowUtc);
            CustomerChat.RecordInbound(NowUtc, "Buen día");

            AccountCultures.UserCultures[MemberUserId] = "en-US";
            Names.Map[OperatorUserId] = "Lucía Fernández";
            TenantSettings = new FakeTenantSettingsReader(TenantId);
            ActiveMembers = new FakeActiveMemberPhoneReader { ActiveMemberUserId = MemberUserId };
            Channels = new FakeChannelRepository { Current = Channel };
            Chats = new FakeChatRepository(InternalChat, CustomerChat);
            ConversationReader = new FakeConversationReader(InternalChat, CustomerChat, Channel);

            var tenantContext = new FakeTenantContext { TenantId = TenantId };
            var currentUser = new StubCurrentUser(OperatorUserId);
            var cultureResolver = new WhatsAppRecipientCultureResolver(
                AccountCultures, TenantSettings, new ArquitecturaBaseMultitenant.Infrastructure.ReferenceData.JsonReferenceDataCatalog());
            var sendPolicy = new WhatsAppFormSendPolicy(
                ConversationReader, new FakeChannelReader(Channels), Channels, ActiveMembers,
                new ArquitecturaBaseMultitenant.Infrastructure.Time.TimeZoneService(Fixture.TimeProvider), Names, currentUser, Fixture.TimeProvider);
            var sessionBuilder = new WhatsAppFlowSessionBuilder(Protector, Tokens, tenantContext);
            Users = new ActiveUsers(OperatorUserId);
            var attendance = new WhatsAppAttendancePolicy(
                Users,
                new AttendantRoles(OperatorUserId),
                new NoPlatformPermissions());
            var notices = new WhatsAppLiveNoticeIssuer(new RecordingWhatsAppLiveNoticeOutbox(), tenantContext, ConversationReader);
            var linkWriter = new WhatsAppConversationLinkWriter(
                new NoConversationLinks(), new NoAccesses(), TenantSettings, Channels, new NoUserLookup(), notices);
            // Los chats no tienen equipo: tomarlos no mira la espera de nadie.
            var waitingNotices = new WhatsAppWaitingNoticeTriggerIssuer(tenantContext, null!, ConversationReader, null!, null!, null!, notices,
                Fixture.TimeProvider);
            var messageWriter = new WhatsAppConversationMessageWriter(Chats, null!, linkWriter, notices, null!, waitingNotices);
            var settingsResolver = new WhatsAppSettingsResolver(
                SettingsReader,
                new DummyChannelSettings(),
                new ModuleLimitResolver([new WhatsAppModuleLimitContributor(SettingsReader)]),
                tenantContext);
            Issuer = new WhatsAppFormIssuer(
                Chats, Sessions, attendance, sendPolicy, sessionBuilder, settingsResolver, messageWriter, Outbox);
            var actions = InterfaceStub.Of<IWhatsAppAssistantActionRepository>(new()
            {
                [nameof(IWhatsAppAssistantActionRepository.Add)] = args =>
                {
                    AssistantActions.Add(Assert.IsType<WhatsAppAssistantAction>(args![0]));
                    return null;
                },
            });
            PrefillWriter = new WhatsAppChatPrefillWriter(Sessions, Bindings, FormSource, [DocumentResendSource], actions, Issuer, Protector, Users);
            LocationWriter = new WhatsAppFlowLocationWriter(Sessions, Protector, Outbox, messageWriter, Users, FormSource, PrefillWriter);

            Service = new WhatsAppFormSendService(
                FormSource, Bindings, cultureResolver, sendPolicy, Issuer,
                Fixture.Validator, UnitOfWork, Fixture.TimeProvider, Fixture.Logger);
        }
    }

    private sealed class FakeFormSource : IStructuredFormSource
    {
        public bool Available { get; set; } = true;
        public List<StructuredFormChoice> Choices { get; set; } = [];
        public StructuredSendableForm? Sendable { get; set; }
        public Dictionary<Guid, StructuredSendableForm> Resendable { get; } = [];
        public int FindSendableCalls { get; private set; }

        public Task<bool> IsAvailableAsync(CancellationToken ct) => Task.FromResult(Available);

        public Task<PagedResult<StructuredFormChoice>> ListSendableAsync(StructuredRecipient recipient, PagedRequest page, CancellationToken ct) =>
            Task.FromResult(PagedResult.Slice(Choices, page));

        public Task<StructuredSendableForm?> FindSendableAsync(StructuredRecipient recipient, Guid definitionId, Guid versionId, CancellationToken ct)
        {
            FindSendableCalls++;
            return Task.FromResult(Sendable);
        }

        public Task<StructuredSendableForm?> FindSendableByVersionAsync(StructuredRecipient recipient, Guid versionId, CancellationToken ct) =>
            Task.FromResult(Available ? Resendable.GetValueOrDefault(versionId) : null);

        public Task<IReadOnlyList<Guid>> FilterRetiredAsync(IReadOnlyCollection<Guid> versionIds, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<Guid>>([]);

        public Task<StructuredRetiredVersions> ListRetiredVersionsAsync(Guid definitionId, Guid? after, int limit, CancellationToken ct) =>
            throw new NotSupportedException();
    }

    private sealed class FakeBindingReader : IWhatsAppFlowBindingReader
    {
        public List<WhatsAppFlowBindingRow> Rows { get; } = [];

        public Task<IReadOnlyList<WhatsAppFlowBindingRow>> ListByPublicationAsync(Guid publicationId, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<WhatsAppFlowBindingRow>>([.. Rows.Where(row => row.PublicationId == publicationId)]);

        public Task<IReadOnlyList<WhatsAppFlowBindingRow>> ListByVersionAsync(Guid versionId, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<WhatsAppFlowBindingRow>>([.. Rows.Where(row => row.VersionId == versionId)]);

        public Task<IReadOnlySet<string>> ListPublishedWabaIdsAsync(Guid versionId, CancellationToken ct) =>
            Task.FromResult<IReadOnlySet<string>>(Rows.Where(row => row.VersionId == versionId && row.State == WhatsAppFlowBindingState.Published)
                .Select(row => row.WabaId).ToHashSet(StringComparer.Ordinal));

        public Task<IReadOnlySet<Guid>> ListPublishedVersionIdsAsync(IReadOnlyCollection<Guid> versionIds, string wabaId, CancellationToken ct) =>
            Task.FromResult<IReadOnlySet<Guid>>(Rows
                .Where(row => row.WabaId == wabaId && row.State == WhatsAppFlowBindingState.Published && versionIds.Contains(row.VersionId))
                .Select(row => row.VersionId).ToHashSet());

        public Task<WhatsAppFlowBindingRow?> FindPublishedAsync(Guid versionId, string wabaId, CancellationToken ct) =>
            Task.FromResult(Rows.FirstOrDefault(row => row.VersionId == versionId && row.WabaId == wabaId && row.State == WhatsAppFlowBindingState.Published));

        public Task<WhatsAppFlowBindingRow?> FindByIdAsync(Guid bindingId, CancellationToken ct) =>
            Task.FromResult(Rows.FirstOrDefault(row => row.Id == bindingId));

        public Task<IReadOnlyList<WhatsAppFlowRetirementCheckRow>> ListRetirementPageAsync(Guid? after, int limit, CancellationToken ct) =>
            throw new NotSupportedException();

        public Task<IReadOnlyList<WhatsAppFlowRetirementCheckRow>> ListUnmarkedAsync(IReadOnlyCollection<Guid> versionIds, CancellationToken ct) =>
            throw new NotSupportedException();

        public Task<IReadOnlyList<Guid>> ListOrganizationsWithOpenDeprecationAsync(Guid? after, int limit, CancellationToken ct) =>
            throw new NotSupportedException();

        public Task<IReadOnlyList<WhatsAppFlowRetirementRow>> ListRetirementAsync(IReadOnlyCollection<Guid> versionIds, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<WhatsAppFlowRetirementRow>>([]);
    }

    private sealed class FakeAccountCultureReader : IAccountCultureReader
    {
        public Dictionary<Guid, string> UserCultures { get; } = [];
        public string? PhoneCulture { get; set; }

        public Task<string?> FindByUserIdAsync(Guid userId, CancellationToken cancellationToken) =>
            Task.FromResult(UserCultures.GetValueOrDefault(userId));

        public Task<string?> FindByVerifiedPhoneAsync(string phoneNumber, CancellationToken cancellationToken) =>
            Task.FromResult(PhoneCulture);
    }

    private sealed class FakeTenantSettingsReader(Guid tenantId) : ITenantSettingsReader
    {
        public Task<TenantSettingsRow?> FindCurrentAsync(CancellationToken cancellationToken) =>
            Task.FromResult<TenantSettingsRow?>(new TenantSettingsRow(tenantId, "es-AR", "America/Argentina/Buenos_Aires", "ARS", "Org"));
    }

    private sealed class FakeConversationReader(WhatsAppChat internalChat, WhatsAppChat customerChat, WhatsAppChannel channel) : IWhatsAppConversationReader
    {
        public Task<IReadOnlyList<WhatsAppLiveNoticeRouteRow>> ListLiveNoticeRoutesAsync(IReadOnlyCollection<Guid> chatIds, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<WhatsAppLiveNoticeRouteRow>>([.. new[] { internalChat, customerChat }
                .Where(chat => chatIds.Contains(chat.Id))
                .Select(chat => new WhatsAppLiveNoticeRouteRow(chat.Id, chat.Inbox, channel.CompanyId))]);

        public bool HasPendingOutbound { get; set; }

        public Task<WhatsAppConversationRow?> FindAsync(WhatsAppInbox? inbox, Guid id, CancellationToken ct)
        {
            var chat = inbox == WhatsAppInbox.Internal && id == internalChat.Id ? internalChat
                : inbox == WhatsAppInbox.Customers && id == customerChat.Id ? customerChat : null;
            if (chat is null) return Task.FromResult<WhatsAppConversationRow?>(null);
            return Task.FromResult<WhatsAppConversationRow?>(new WhatsAppConversationRow(
                chat.Id, chat.Inbox, chat.CustomerId, "Contacto", [], chat.MemberUserId, chat.WaId,
                chat.LastMessagePreview, chat.LastMessageAtUtc, chat.AwaitingReply, chat.TeamId, null,
                chat.AssigneeUserId, null, chat.LastInboundAtUtc, channel.Id, channel.DisplayNumber,
                channel.Status, chat.Version, false, null, channel.WabaId, null, false));
        }

        public Task<bool> ExistsPendingOutboundAsync(Guid chatId, CancellationToken ct) => Task.FromResult(HasPendingOutbound);

        public Task<PagedResult<WhatsAppConversationRow>> ListAsync(WhatsAppInbox? inbox, WhatsAppConversationListRequest request, Guid userId, CancellationToken ct) =>
            throw new NotSupportedException();
        public Task<int> CountAsync(WhatsAppInbox? inbox, bool untaken, CancellationToken ct) => throw new NotSupportedException();
        public Task<PagedResult<WhatsAppChatMessageResponse>> ListMessagesAsync(WhatsAppInbox? inbox, Guid chatId, PagedRequest request, CancellationToken ct) =>
            throw new NotSupportedException();
        public Task<WhatsAppChatMessageResponse?> FindMessageAsync(WhatsAppInbox? inbox, Guid chatId, Guid messageId, CancellationToken ct) =>
            throw new NotSupportedException();
        public Task<IReadOnlyDictionary<Guid, int>> ListTakenCountsAsync(WhatsAppInbox? inbox, IReadOnlyCollection<Guid> userIds, CancellationToken ct) =>
            throw new NotSupportedException();
        public Task<IReadOnlyList<WhatsAppWaitingRow>> ListWaitingAsync(bool platform, bool assistantAttends, CancellationToken ct) => throw new NotSupportedException();
        public Task<bool> ExistsOtherWaitingAsync(bool platform, Guid teamId, Guid chatId, bool assistantAttends, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyDictionary<Guid, Guid>> ListSessionRecordIdsAsync(IReadOnlyCollection<Guid> sessionIds, CancellationToken ct) =>
            Task.FromResult<IReadOnlyDictionary<Guid, Guid>>(new Dictionary<Guid, Guid>());
    }

    private sealed class FakeChannelReader(FakeChannelRepository channels) : IWhatsAppChannelReader
    {
        public Task<WhatsAppNumberResponse?> FindOrganizationAsync(Guid id, DateTime nowUtc, CancellationToken ct) =>
            Task.FromResult(channels.Current is { IsDisconnected: false } ch
                ? new WhatsAppNumberResponse(ch.Id, ch.DisplayNumber ?? "+5491100000000", ch.VerifiedName, null, ch.Status, ch.Coexistence,
                    channels.ExhaustFreeQuota ? WhatsAppFeature.FreeServiceMessagesPerMonth : 0,
                    WhatsAppFeature.FreeServiceMessagesPerMonth, 0, ch.ConnectedAtUtc, ch.Version)
                : null);

        public Task<PagedResult<WhatsAppNumberResponse>> ListOrganizationAsync(WhatsAppNumberListRequest request, DateTime nowUtc, CancellationToken ct) => throw new NotSupportedException();
        public Task<int> CountOrganizationAsync(WhatsAppNumberStatus? status, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<WhatsAppNumberPendingRow>> ListPaymentMissingAsync(int limit, CancellationToken ct) => throw new NotSupportedException();
        public Task<WhatsAppPlatformNumberRow?> FindPlatformAsync(DateTime nowUtc, CancellationToken ct) => throw new NotSupportedException();
        public Task<WhatsAppPlatformChannelRow?> FindPlatformStateAsync(CancellationToken ct) => throw new NotSupportedException();
        public Task<bool> IsActiveAsync(string phoneNumberId, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<Guid>> ListOrganizationIdsAsync(CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<Guid>> ListOrganizationsWithOpenWaitsAsync(DateTime nowUtc, Guid? after, int limit, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<Guid>> ListOrganizationsWithOpenBroadcastsAsync(Guid? after, int limit, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<WhatsAppTemplateAccountRow>> ListAccountNumbersAsync(string wabaId, CancellationToken ct) => throw new NotSupportedException();
        public Task<WhatsAppInboundChannel?> FindInboundAsync(Guid? channelId, string phoneNumberId, CancellationToken ct) => throw new NotSupportedException();
        public Task<WhatsAppSendingChannelRow?> FindSendingAsync(Guid? channelId, string phoneNumberId, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<WhatsAppTemplateAccountRow>> ListTemplateAccountsAsync(bool platform, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<WhatsAppTemplateAccountRow>> ListPendingTemplateAccountsAsync(IReadOnlyCollection<Guid> organizationsWithMissing, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<Guid>> ListOrganizationsWithMissingTemplatesAsync(CancellationToken ct) => throw new NotSupportedException();
        public Task<bool> HasActiveAccountAsync(string wabaId, CancellationToken ct) => throw new NotSupportedException();
        public Task<WhatsAppWabaOwnerRow?> FindWabaOwnerAsync(string wabaId, CancellationToken ct) => throw new NotSupportedException();
    }

    private sealed class FakeChannelRepository : IWhatsAppChannelRepository
    {
        public WhatsAppChannel? Current { get; set; }
        public bool ExhaustFreeQuota { get; set; }

        public Task<WhatsAppChannel?> GetAsync(Guid id, CancellationToken ct) => Task.FromResult(Current);

        public Task<WhatsAppChannelUsage?> GetUsageAsync(Guid channelId, DateOnly month, CancellationToken ct)
        {
            if (!ExhaustFreeQuota) return Task.FromResult<WhatsAppChannelUsage?>(null);
            var usage = WhatsAppChannelUsage.Create(channelId, month);
            for (var i = 0; i < WhatsAppFeature.FreeServiceMessagesPerMonth; i++) usage.RecordDelivered("service", "free");
            return Task.FromResult<WhatsAppChannelUsage?>(usage);
        }

        public Task LockNumberAsync(string phoneNumberId, CancellationToken ct) => Task.CompletedTask;
        public Task LockWabaAsync(string wabaId, CancellationToken ct) => Task.CompletedTask;
        public Task LockConnectionAsync(string? phoneNumberId, string? wabaId, bool includePlatform = false, CancellationToken ct = default) => Task.CompletedTask;
        public Task LockWabasWithNumbersAsync(IReadOnlyCollection<string> wabaIds, CancellationToken ct) => Task.CompletedTask;
        public Task<WhatsAppChannel?> GetOrganizationAsync(Guid id, uint? expectedVersion, CancellationToken ct) => throw new NotSupportedException();
        public Task<WhatsAppChannel?> GetPlatformAsync(uint? expectedVersion, CancellationToken ct) => throw new NotSupportedException();
        public Task<WhatsAppChannel?> GetActiveAsync(string phoneNumberId, CancellationToken ct) =>
            Task.FromResult(Current?.PhoneNumberId == phoneNumberId ? Current : null);
        public Task<IReadOnlyList<WhatsAppChannel>> ListActiveByWabaAsync(string wabaId, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<WhatsAppChannelOwnerRow>> ListOrganizationChannelsAsync(IReadOnlyCollection<string> phoneNumberIds, IReadOnlyCollection<Guid> channelIds, CancellationToken ct) => throw new NotSupportedException();
        public void Add(WhatsAppChannel channel) => throw new NotSupportedException();
        public void Add(WhatsAppChannelUsage usage) => throw new NotSupportedException();
        public void MarkUpdated(WhatsAppChannel channel) => throw new NotSupportedException();
    }

    private sealed class FakeActiveMemberPhoneReader : IActiveMemberPhoneReader
    {
        public Guid? ActiveMemberUserId { get; set; }

        public Task<Guid?> FindMemberUserIdAsync(PhoneNumber phone, CancellationToken cancellationToken) =>
            Task.FromResult(ActiveMemberUserId);

        public Task<IReadOnlyList<MemberPhoneRow>> ListMembersAsync(IReadOnlyCollection<PhoneNumber> phones, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }

    private sealed class FakeNameReader : IUserDisplayNameReader
    {
        public Task<IReadOnlyDictionary<Guid, string>> FindLabelsAsync(IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken) =>
            FindAsync(userIds, cancellationToken);

        public Dictionary<Guid, string> Map { get; } = [];

        public Task<IReadOnlyDictionary<Guid, string>> FindAsync(IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyDictionary<Guid, string>>(userIds.Where(Map.ContainsKey).ToDictionary(id => id, id => Map[id]));
    }

    private sealed class FakeChatRepository(params WhatsAppChat[] chats) : IWhatsAppChatRepository
    {
        public Task<WhatsAppChatMessage?> GetMessageForUpdateAsync(Guid messageId, CancellationToken ct) =>
            throw new NotSupportedException();

        public Task<OrganizationTurnItem?> ClaimNextDueAsync(WhatsAppTurnItemKind kind, DateTime nowUtc, DateTime claimedUntilUtc,
            CancellationToken ct) => throw new NotSupportedException();

        public Task<DateTime?> FindNextDueAtUtcAsync(WhatsAppTurnItemKind kind, CancellationToken ct) => throw new NotSupportedException();

        public List<WhatsAppChatMessage> AddedMessages { get; } = [];
        public int LockedChatReads { get; private set; }

        public Task LockAssigneesAsync(IReadOnlyCollection<Guid> userIds, CancellationToken ct) => Task.CompletedTask;

        public Task<WhatsAppChat?> GetForUpdateAsync(Guid id, WhatsAppInbox inbox, uint? expectedVersion, CancellationToken ct)
        {
            LockedChatReads++;
            return Task.FromResult(chats.FirstOrDefault(chat => chat.Id == id && chat.Inbox == inbox));
        }

        public void Add(WhatsAppChatMessage message) => AddedMessages.Add(message);

        public Task LockAsync(Guid channelId, string waId, CancellationToken ct) => Task.CompletedTask;
        public Task<WhatsAppChat?> GetAsync(Guid channelId, string waId, WhatsAppInbox inbox, CancellationToken ct) => throw new NotSupportedException();
        public Task<WhatsAppChat?> GetByIdForUpdateAsync(Guid id, CancellationToken ct) => throw new NotSupportedException();
        public Task<bool> HasAvailableAssistantMenuAsync(Guid outboxId, DateTime nowUtc, CancellationToken ct) =>
            throw new NotSupportedException();
        public Task<WhatsAppChat?> FindForAssistantTurnAsync(Guid chatId, CancellationToken ct) => throw new NotSupportedException();
        public Task<WhatsAppChatMessage?> GetMessageForUpdateAsync(Guid chatId, Guid messageId, CancellationToken ct) =>
            throw new NotSupportedException();
        public Task<bool> HasInboundAsync(string wamid, CancellationToken ct) => throw new NotSupportedException();
        public Task<WhatsAppChatMessage?> GetByWamidAsync(string wamid, CancellationToken ct) => throw new NotSupportedException();
        public Task<bool> HasOperatorTemplateSinceAsync(Guid chatId, DateTime sinceUtc, CancellationToken ct) => throw new NotSupportedException();
        public Task<bool> HasPhoneEchoSinceAsync(Guid chatId, DateTime sinceUtc, CancellationToken ct) => throw new NotSupportedException();
        public Task<WhatsAppChatMessage?> GetOutboundAsync(Guid outboxMessageId, CancellationToken ct) => throw new NotSupportedException();
        public Task<WhatsAppChatMessage?> GetLastInboundAsync(Guid chatId, CancellationToken ct) => throw new NotSupportedException();
        public Task<WhatsAppChatMessage?> GetAudioForCaptionAsync(Guid outboxMessageId, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<WhatsAppChatMessage>> ListOutboundByOutboxIdsAsync(IReadOnlyCollection<Guid> outboxMessageIds, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<WhatsAppChat>> ListTakenByAsync(IReadOnlyCollection<Guid> userIds, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<WhatsAppChatMessage>> ListAuthoredByAsync(Guid userId, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<Guid>> ListOrganizationIdsWithLocationsAsync(Guid userId, CancellationToken ct) => throw new NotSupportedException();
        public Task ClearReceivedLocationsAsync(Guid userId, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<WhatsAppChat>> ListByTeamAsync(Guid teamId, CancellationToken ct) => throw new NotSupportedException();
        public Task<WhatsAppChatMessage?> GetMessageAsync(Guid chatId, Guid messageId, CancellationToken ct) => throw new NotSupportedException();
        public void Add(WhatsAppChat chat) => throw new NotSupportedException();
        public void Add(WhatsAppChatModeChange change) => throw new NotSupportedException();
    }

    private sealed class FakeSessionRepository : IWhatsAppFlowSessionRepository
    {
        public List<WhatsAppFlowSession> Added { get; } = [];
        public List<WhatsAppFlowSession> Existing { get; } = [];

        public void Add(WhatsAppFlowSession session) => Added.Add(session);
        public Task<WhatsAppFlowSession?> GetByTokenHashForUpdateAsync(string tokenHash, CancellationToken ct) => throw new NotSupportedException();
        public Task<WhatsAppFlowSession?> GetForUpdateAsync(Guid sessionId, CancellationToken ct) =>
            Task.FromResult(Existing.SingleOrDefault(session => session.Id == sessionId));

        public Task<IReadOnlyList<WhatsAppFlowResendCandidate>> ListResendCandidatesAsync(Guid channelId, string waId,
            DateTime lostAtUtc, DateTime nowUtc, (DateTime SentAtUtc, Guid Id)? after, int limit, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<WhatsAppFlowResendCandidate>>(
                [.. Existing.Where(session => after is not { } cursor || session.SentAtUtc > cursor.SentAtUtc
                            || (session.SentAtUtc == cursor.SentAtUtc && session.Id.CompareTo(cursor.Id) > 0))
                    .OrderBy(session => session.SentAtUtc).ThenBy(session => session.Id).Take(limit)
                    .Select(session => new WhatsAppFlowResendCandidate(session.Id, session.SentByUserId!.Value,
                        session.ConversationId, session.SentAtUtc))]);
        public Task<WhatsAppFlowSession?> GetByResponseMessageForUpdateAsync(Guid responseMessageId, CancellationToken ct) => throw new NotSupportedException();
        public Task<WhatsAppFlowSession?> FindWaitingLocationAsync(Guid conversationId, Guid? sessionId, DateTime occurredAtUtc,
            DateTime nowUtc, CancellationToken ct) => Task.FromResult(Added.FirstOrDefault(session =>
                session.ConversationId == conversationId && (sessionId is null || session.Id == sessionId)
                && session.CanResolveLocation(occurredAtUtc, nowUtc)));
        public Task<WhatsAppFlowSession?> FindLatestOfferedForUpdateAsync(Guid conversationId, DateTime nowUtc,
            CancellationToken ct) => Task.FromResult(Existing.Concat(Added).Where(session => session.ConversationId == conversationId
                && session.State == WhatsAppFlowSessionState.Pending && session.LocationState != WhatsAppFlowLocationState.Requested
                && session.ResponseMessageId is null && session.ReplacedBySessionId is null
                && session.ExpiresAtUtc > nowUtc)
                .OrderByDescending(session => session.SentAtUtc).ThenByDescending(session => session.Id).FirstOrDefault());
        public Task<IReadOnlyList<Guid>> ListOrganizationIdsWithExpiredOffersAsync(DateTime nowUtc, CancellationToken ct) => throw new NotSupportedException();
        public Task<(IReadOnlyList<WhatsAppFlowSession> Sessions, RetentionCursor? Next)> LockExpiredOffersAsync(DateTime nowUtc, RetentionCursor? after, int limit, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<WhatsAppFlowSession>> ListInvolvingUserAsync(Guid userId, CancellationToken ct) => throw new NotSupportedException();
    }

    private sealed class FakeSettingsReader : IWhatsAppSettingsReader
    {
        public WhatsAppPlatformSettingsRow? Platform { get; set; }
        public WhatsAppOrganizationSettingsRow? Organization { get; set; }
        public Task<WhatsAppPlatformSettingsRow?> FindPlatformAsync(CancellationToken ct) => Task.FromResult(Platform);
        public Task<WhatsAppOrganizationSettingsRow?> FindOrganizationAsync(CancellationToken ct) => Task.FromResult(Organization);
    }

    private sealed class FakeOutbox : IOutbox
    {
        public List<(string Channel, string Payload, OutboxEnqueueOptions? Options)> Enqueued { get; } = [];

        public Guid Enqueue(string channel, string payload, Guid? userId = null, OutboxEnqueueOptions? options = null)
        {
            Enqueued.Add((channel, payload, options));
            return Guid.NewGuid();
        }

        public Task<IReadOnlySet<Guid>> WithdrawAsync(IReadOnlyCollection<Guid> messageIds, CancellationToken ct) => throw new NotSupportedException();
    }

    private sealed class FakeTokenGenerator : ISecureTokenGenerator
    {
        private int _counter;
        public string LastRawToken { get; private set; } = string.Empty;

        public string Generate()
        {
            _counter++;
            LastRawToken = $"raw_token_{_counter:D33}";
            return LastRawToken;
        }

        public string Hash(string token) => Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(token)));
    }

    private sealed class PrefixPayloadProtector : IPayloadProtector
    {
        public string Protect(string payload) => "protected:" + payload;
        public string Unprotect(string protectedPayload) => protectedPayload["protected:".Length..];

        public string Protect(string payload, Guid scopeId) =>
            $"protected:{scopeId:N}:" + Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(payload));

        public string Unprotect(string protectedPayload, Guid scopeId)
        {
            var prefix = $"protected:{scopeId:N}:";
            if (!protectedPayload.StartsWith(prefix, StringComparison.Ordinal)) throw new System.Security.Cryptography.CryptographicException();
            return System.Text.Encoding.UTF8.GetString(Convert.FromBase64String(protectedPayload[prefix.Length..]));
        }
    }

    private sealed class ActiveUsers(params Guid[] active) : IUserStatusReader
    {
        public HashSet<Guid> Active { get; } = [.. active];

        public Task<UserStatus?> GetStatusAsync(Guid userId, CancellationToken cancellationToken) =>
            Task.FromResult<UserStatus?>(Active.Contains(userId) ? UserStatus.Active : null);

        public Task<IReadOnlyCollection<Guid>> ListActiveAsync(IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyCollection<Guid>>([.. userIds.Where(Active.Contains)]);

        public Task<Result<IReadOnlyList<UserDeletionStateRow>>> ListDeletionStatesAsync(IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task LockForCleanupAsync(Guid userId, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<Result<IReadOnlyList<UserDeletionStateRow>>> LockDeletionStatesAsync(IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken) =>
            Task.FromResult(Result.Success<IReadOnlyList<UserDeletionStateRow>>(
                [.. userIds.Select(userId => new UserDeletionStateRow(userId, !Active.Contains(userId)))]));
    }

    private sealed class AttendantRoles(Guid userId) : IRoleReader
    {
        private static readonly Guid RoleId = Guid.NewGuid();

        public Task<IReadOnlyList<RoleHolderRow>> ListActiveMembersAsync(IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<RoleHolderRow>>(userIds.Contains(userId)
                ? [new RoleHolderRow(userId, [RoleId], new Dictionary<Guid, IReadOnlyList<Guid>>())]
                : []);

        public Task<IReadOnlyDictionary<Guid, IReadOnlyList<string>>> ListPermissionsByRoleAsync(IReadOnlyCollection<Guid> roleIds, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyDictionary<Guid, IReadOnlyList<string>>>(new Dictionary<Guid, IReadOnlyList<string>>
            {
                [RoleId] = [Permissions.WhatsApp.Internal, Permissions.WhatsApp.Customers],
            });

        public Task<RoleFilterCountsResponse> CountFiltersAsync(string? search, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<IReadOnlyList<RoleRow>> ListAllAsync(CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<PagedResult<RoleRow>> ListAsync(ListRolesRequest request, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<RoleRow?> FindByIdAsync(Guid roleId, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<IReadOnlyList<RoleRow>> ListByIdsAsync(IReadOnlyCollection<Guid> roleIds, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<bool> ExistsByNameAsync(string name, Guid? companyId, Guid? excludedRoleId, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<int> CountUsersAsync(Guid roleId, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<bool> HasModuleAssignmentsAsync(Guid roleId, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<IReadOnlyList<Guid>> ListOrganizationRoleIdsAsync(Guid userId, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<IReadOnlyDictionary<Guid, IReadOnlyList<Guid>>> ListCompanyRoleIdsAsync(Guid userId, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<IReadOnlyList<RoleHolderRow>> ListActiveHoldersAsync(Guid roleId, CancellationToken cancellationToken) => throw new NotSupportedException();
    }

    private sealed class NoPlatformPermissions : IPlatformPermissionService
    {
        public Task<IReadOnlyList<string>> GetPermissionsAsync(Guid userId, CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<string>>([]);
        public Task<bool> HasPermissionAsync(Guid userId, string permission, CancellationToken cancellationToken) => Task.FromResult(false);
    }

    private sealed class NoConversationLinks : IWhatsAppConversationLinkRepository
    {
        public Task MoveAssistantAccessAsync(WhatsAppConversationLink link, WhatsAppChat chat, Guid phoneId, CancellationToken ct) =>
            throw new NotSupportedException();
        public Task<WhatsAppConversationLink?> GetByChatAsync(Guid chatId, CancellationToken ct) => Task.FromResult<WhatsAppConversationLink?>(null);
        public Task<bool> IsLinkedAsync(Guid chatId, Guid accountId, DateTime receivedAtUtc, CancellationToken ct) => Task.FromResult(false);
        public Task<WhatsAppConversationLink?> GetAsync(Guid id, CancellationToken ct) => throw new NotSupportedException();
        public Task<string?> FindChatWaIdAsync(Guid chatId, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<WhatsAppConversationLink>> ListForConsumerAsync(Guid consumerTenantId, CancellationToken ct) => throw new NotSupportedException();
        public Task RemoveByAccountAndPhoneAsync(Guid consumerTenantId, Guid accountId, string waId, CancellationToken ct) => throw new NotSupportedException();
        public void Add(WhatsAppConversationLink link) => throw new NotSupportedException();
        public void Add(WhatsAppLinkedMessage message) => throw new NotSupportedException();
        public Task RemoveCopiesAsync(Guid linkId, CancellationToken ct) => throw new NotSupportedException();
        public void Remove(WhatsAppConversationLink link) => throw new NotSupportedException();
    }

    private sealed class NoAccesses : IUserTenantAccessReader
    {
        public Task<IReadOnlyList<Guid>> ListActiveBusinessIdsAsync(Guid userId, Guid? after, int limit, CancellationToken ct) =>
            throw new NotSupportedException();

        public Task<IReadOnlyList<UserTenantAccessRow>> ListForUserAsync(Guid userId, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<UserTenantAccessRow>>([]);
    }

    private sealed class NoUserLookup : IUserLookup
    {
        public Task<IReadOnlyList<Guid>> FindVerifiedUsersByEmailAsync(Email email, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<Guid?> FindVerifiedUserIdAsync(LoginMethodType type, string value, CancellationToken cancellationToken) => Task.FromResult<Guid?>(null);
        public Task<IReadOnlyDictionary<string, Guid>> FindVerifiedUserIdsAsync(LoginMethodType type, IReadOnlyCollection<string> values, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
        public Task<LoginMethodLookup?> FindMethodAsync(LoginMethodType type, string value, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<IReadOnlyList<LoginMethodLookup>> FindPendingMethodsAsync(LoginMethodType type, string value, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
        public Task<string?> FindDisplayNameAsync(Guid userId, CancellationToken cancellationToken) => throw new NotSupportedException();
    }

    private sealed class StubCurrentUser(Guid userId) : ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request.ICurrentUser
    {
        public Guid? UserId => userId;
        public Access? Access => Domain.Users.Access.Business;
    }

    private sealed class DummyChannelSettings : IWhatsAppChannelSettings
    {
        public bool IsEnabled => true;
        public string? PhoneNumberId => null;
        public string? ContactPhone => null;
        public IReadOnlyList<string> ConfiguredCountries => ["AR"];
        public int DailyAuthCodeLimit => 100;
        public Result ValidateNewDestination(LoginCodeDestination destination, IReadOnlyList<string> allowedCountries) => Result.Success();
    }
}
