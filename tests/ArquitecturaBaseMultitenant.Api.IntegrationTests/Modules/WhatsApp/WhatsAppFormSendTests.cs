using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Forms;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Security;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Authentication;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Messaging;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Npgsql;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.WhatsApp;

/// <summary>
/// E14 (B8, §6.6, 240 y 270): listar y mandar formularios desde las bandejas Clientes e Internos (sin ruta en Plataforma), motivos del
/// botón, <c>TakenByOther</c>, <c>PaymentRequired</c>, <c>ReadOnly</c>, <c>WindowClosed</c>, <c>NotEmployee</c>, <c>SendPending</c>
/// (que «Sin confirmar» no activa), <c>NotPublishedForNumber</c>, idempotencia, idioma de la cuenta destinataria, oferta cifrada atada
/// a la organización, tiempo para contestar (<c>FlowSessionHours</c> / <c>MaxFlowSessionHours</c>), aislamiento RLS y migración.
/// </summary>
[Collection(ApiTestGroup.Name)]
public sealed partial class WhatsAppFormSendTests(ApiFactory factory)
{
    private const string FormsRoot = FormsTestData.Forms;
    private const string CustomersInbox = "/api/organization/whatsapp/customers";
    private const string InternalInbox = "/api/organization/whatsapp/internal";
    private const string CustomersFormsTemplate = CustomersInbox + "/conversations/{id}/forms";
    private const string InternalFormsTemplate = InternalInbox + "/conversations/{id}/forms";
    private const string OrgSettingsPath = "/api/organization/whatsapp/settings";
    private const string PlatformSettingsPath = "/api/platform/whatsapp/settings";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("unchanged", 1)]
    [InlineData("forms-disabled", 0)]
    [InlineData("whatsapp-disabled", 0)]
    [InlineData("permission-revoked", 0)]
    [InlineData("unchanged", 2, true)]
    [InlineData("permission-revoked", 0, true)]
    [InlineData("forms-disabled", 0, true)]
    [InlineData("whatsapp-disabled", 0, true)]
    [InlineData("revoked-after-location-request", 1, true)]
    [InlineData("active-member", 1)]
    [InlineData("inactive-member", 0)]
    public async Task Manual_flow_checks_forms_and_sender_permission_at_dispatch(string change, int expectedCalls, bool location = false)
    {
        var cloud = new CapturingCloudHandler();
        await using var host = CreateHost(factory, new FakeGraph(), new PublishingFakeFlowClient(), cloud: cloud);
        using var owner = WhatsAppAttentionJourney.Client(host);
        using var visitor = WhatsAppAttentionJourney.Client(host);
        var (_, tenantId) = await WhatsAppAttentionJourney.OrganizationAsync(factory, host, owner, Ct);
        await FormsTestData.EnableAsync(factory, tenantId);
        var number = WhatsAppAttentionJourney.NewNumberId();
        using var connected = await WhatsAppAttentionJourney.ConnectAsync(owner, number, Ct);
        Assert.Equal(HttpStatusCode.Created, connected.StatusCode);
        var phone = WhatsAppAttentionJourney.NewPhone();
        var isInternal = change is "active-member" or "inactive-member";
        var inbox = isInternal ? InternalInbox : CustomersInbox;
        var recipient = isInternal ? await CreateVerifiedPhoneUserAsync(factory.Services, "Empleado Campo", "es-AR", phone) : Guid.Empty;
        if (isInternal) await AddMemberWithPermissionsAsync(factory, tenantId, recipient, Permissions.Forms.RecordsCreate);
        await ReceiveAndDrainAsync(host, visitor, number, phone, "Solicitud de formulario");
        var chatId = await FindChatIdAsync(owner, inbox, phone);
        var catalog = await FormsTestData.CreateManualAsync(factory, tenantId, "Opciones", ("A", "Primera"), ("B", "Segunda"));
        var form = await CreateAndPublishFormAsync(owner, host.Services, "Solicitud", "SOL", "Both", catalog.Id, location);

        using var sender = WhatsAppAttentionJourney.Client(host);
        var employee = await AccountJourney.RegisterAsync(host, sender, Ct);
        await AddMemberWithPermissionsAsync(factory, tenantId, employee.UserId, isInternal ? Permissions.WhatsApp.Internal : Permissions.WhatsApp.Customers);
        await AccountJourney.AuthorizeAsync(sender, "business", Ct, tenantId);
        var path = $"{inbox}/conversations/{chatId}/forms";
        using var sent = await WhatsAppAttentionJourney.PostAsync(sender, path,
            new { definitionId = form.FormId, versionId = form.VersionId, text = (string?)null }, Ct);
        Assert.Equal(HttpStatusCode.Accepted, sent.StatusCode);
        var messageId = (await ReadJsonAsync(sent)).GetProperty("messageId").GetGuid();

        async Task<OutboxMessage> ReadOutboxAsync()
        {
            await using var scope = host.Services.CreateAsyncScope();
            using var tenant = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(tenantId);
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var message = await db.Set<WhatsAppChatMessage>().AsNoTracking().SingleAsync(m => m.Id == messageId, Ct);
            Assert.Equal(location ? WhatsAppChatMessageKind.LocationRequest : WhatsAppChatMessageKind.Form, message.Kind);
            return await db.OutboxMessages.AsNoTracking().SingleAsync(row => row.Id == message.OutboxMessageId, Ct);
        }

        var pending = await ReadOutboxAsync();
        Assert.Equal(OutboxStatus.Pending, pending.Status);
        Assert.Equal(0, pending.Attempts);
        var revokeAfterRequest = change == "revoked-after-location-request";
        Guid? skipId = null;
        if (location)
        {
            await using var scope = host.Services.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            skipId = await db.OutboxMessages.Where(row => row.TenantId == tenantId && row.Channel == "whatsapp"
                    && row.Status == OutboxStatus.Pending && row.Id != pending.Id && row.OrderingKey == pending.OrderingKey)
                .Select(row => row.Id).SingleAsync(Ct);
            if (revokeAfterRequest) await DrainOutboxAsync(host.Services, () => cloud.OfferCount == 1);
        }
        if (change == "inactive-member") await DeactivateMemberAsync(factory.Services, tenantId, recipient);
        else if (change == "forms-disabled")
        {
            await FormPublicationExecutionTests.SetFormsEnabledAsync(host.Services, tenantId, enabled: false);
        }
        else if (change == "whatsapp-disabled")
        {
            await WhatsAppAttentionJourney.DisableAsync(host, tenantId, Ct);
        }
        else if (change == "permission-revoked" || revokeAfterRequest)
        {
            await using var scope = host.Services.CreateAsyncScope();
            var services = scope.ServiceProvider;
            using var tenant = services.GetRequiredService<ITenantScope>().Enter(tenantId);
            var saved = await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
            {
                var db = services.GetRequiredService<ApplicationDbContext>();
                var member = await db.Members.SingleAsync(m => m.UserId == employee.UserId, ct);
                db.RoleAssignments.Remove(await db.RoleAssignments.SingleAsync(r => r.MemberId == member.Id, ct));
                return Result.Success();
            }, CommitPolicy.OnSuccess, Ct);
            Assert.True(saved.IsSuccess);
        }

        await using (var scope = host.Services.CreateAsyncScope())
        {
            var features = await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().TenantFeatures
                .Where(f => f.TenantId == tenantId).ToDictionaryAsync(f => f.FeatureKey, f => f.Enabled, Ct);
            Assert.Equal(change != "whatsapp-disabled", features[WhatsAppFeature.Key]);
            Assert.Equal(change != "forms-disabled", features["forms"]);
        }
        using var check = await sender.GetAsync(path, Ct);
        Assert.Equal(change switch
        {
            "permission-revoked" or "revoked-after-location-request" => HttpStatusCode.Forbidden,
            "whatsapp-disabled" => HttpStatusCode.NotFound,
            _ => HttpStatusCode.OK
        }, check.StatusCode);
        Assert.Equal(revokeAfterRequest ? 1 : 0, cloud.OfferCount);
        await DrainOutboxAsync(host.Services);
        var delivered = await ReadOutboxAsync();
        Assert.Equal(pending.Id, delivered.Id);
        Assert.Equal(1, delivered.Attempts);
        Assert.True(cloud.OfferCount == expectedCalls,
            $"{change}: expected {expectedCalls} form POSTs, captured {cloud.OfferCount}, outbox={delivered.Status}, attempts={delivered.Attempts}");
        Assert.Equal(expectedCalls > 0 ? OutboxStatus.Sent : OutboxStatus.Failed, delivered.Status);
        Assert.Null(delivered.NextAttemptAtUtc);
        if (skipId is not null)
        {
            await using var scope = host.Services.CreateAsyncScope();
            var skip = await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().OutboxMessages
                .AsNoTracking().SingleAsync(row => row.Id == skipId, Ct);
            Assert.Equal(expectedCalls == 2 ? OutboxStatus.Sent : OutboxStatus.Failed, skip.Status);
            Assert.Null(skip.NextAttemptAtUtc);
            if (expectedCalls != 2) Assert.Equal(WhatsAppSendFailures.NotAllowed, skip.LastErrorCode);
        }
        if (expectedCalls > 0 && !revokeAfterRequest) return;
        if (!revokeAfterRequest) Assert.Equal(WhatsAppSendFailures.NotAllowed, delivered.LastErrorCode);
        await using var verification = host.Services.CreateAsyncScope();
        var provider = verification.ServiceProvider;
        using var current = provider.GetRequiredService<ITenantScope>().Enter(tenantId);
        var session = await provider.GetRequiredService<ApplicationDbContext>().Set<WhatsAppFlowSession>().AsNoTracking()
            .SingleAsync(s => s.ConversationId == chatId, Ct);
        Assert.Equal(WhatsAppFlowSessionState.Rejected, session.State);
        Assert.Null(session.ProtectedLocation);
        Assert.Null(session.ProtectedOffer);
        var result = await provider.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
        {
            var sessions = provider.GetRequiredService<IWhatsAppFlowSessionRepository>();
            var now = provider.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
            Assert.Null(await sessions.FindLatestOfferedForUpdateAsync(chatId, now, ct));
            Assert.Null(await sessions.FindWaitingLocationAsync(chatId, null, now, now, ct));
            return Result.Success();
        }, CommitPolicy.OnSuccess, Ct);
        Assert.True(result.IsSuccess);
    }

    [Fact]
    public async Task List_and_send_forms_enforce_inboxes_permissions_reasons_idempotency_recipient_culture_and_record_examples()
    {
        var recorder = new ContractExampleRecorder("whatsapp-forms.json");
        var logs = new CapturedLogs();
        var graph = new FakeGraph();
        var flowClient = new PublishingFakeFlowClient();
        var cloud = new CapturingCloudHandler();
        await using var host = CreateHost(factory, graph, flowClient, logs, cloud);

        using var anonymous = WhatsAppAttentionJourney.Client(host);
        using var ownerClient = WhatsAppAttentionJourney.Client(host);
        var (_, tenantId) = await WhatsAppAttentionJourney.OrganizationAsync(factory, host, ownerClient, Ct);

        // Sin ruta en Plataforma: GET y POST /api/platform/whatsapp/conversations/{id}/forms responden 404.
        using var platformOperator = await OperatorAsync(host);
        var randomChatId = Guid.NewGuid();
        using (var platformGet = await platformOperator.GetAsync($"/api/platform/whatsapp/conversations/{randomChatId}/forms", Ct))
        {
            Assert.Equal(HttpStatusCode.NotFound, platformGet.StatusCode);
        }
        using (var platformPost = await WhatsAppAttentionJourney.PostAsync(
            platformOperator,
            $"/api/platform/whatsapp/conversations/{randomChatId}/forms",
            new { definitionId = Guid.NewGuid(), versionId = Guid.NewGuid(), text = (string?)null },
            Ct))
        {
            Assert.Equal(HttpStatusCode.NotFound, platformPost.StatusCode);
        }

        // 401 anónimo y 403 sin permiso de la bandeja.
        using (var unauth = await anonymous.GetAsync($"{CustomersInbox}/conversations/{randomChatId}/forms", Ct))
        {
            Assert.Equal(HttpStatusCode.Unauthorized, unauth.StatusCode);
        }
        using (var noPermission = await MemberClientAsync(factory, host, tenantId))
        {
            using var forbidden = await noPermission.GetAsync($"{CustomersInbox}/conversations/{randomChatId}/forms", Ct);
            Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);
        }

        // Conectamos el primer número de la organización y recibimos mensajes de un cliente (cuenta en inglés) y un empleado (es-AR).
        var phone1 = WhatsAppAttentionJourney.NewNumberId();
        using (var connected1 = await WhatsAppAttentionJourney.ConnectAsync(ownerClient, phone1, Ct))
        {
            Assert.Equal(HttpStatusCode.Created, connected1.StatusCode);
        }

        var customerPhone = WhatsAppAttentionJourney.NewPhone();
        await CreateVerifiedPhoneUserAsync(factory.Services, "English Customer", "en-US", customerPhone);
        await ReceiveAndDrainAsync(host, anonymous, phone1, customerPhone, "Hello!");
        var customerChatId = await FindChatIdAsync(ownerClient, CustomersInbox, customerPhone);

        var employeePhone = WhatsAppAttentionJourney.NewPhone();
        var employeeUserId = await CreateVerifiedPhoneUserAsync(factory.Services, "Empleado Campo", "es-AR", employeePhone);
        await AddMemberWithPermissionsAsync(factory, tenantId, employeeUserId, Permissions.Forms.RecordsCreate);
        await ReceiveAndDrainAsync(host, anonymous, phone1, employeePhone, "Listo para trabajar");
        var internalChatId = await FindChatIdAsync(ownerClient, InternalInbox, employeePhone);

        // 1) Con el módulo forms apagado -> available: false, reason: null (esconde el botón), y POST -> 409 FormUnavailable.
        using (var offRes = await ownerClient.GetAsync($"{CustomersInbox}/conversations/{customerChatId}/forms", Ct))
        {
            Assert.Equal(HttpStatusCode.OK, offRes.StatusCode);
            var offBody = await recorder.RecordAsync("Sin el módulo de formularios habilitado", "GET", CustomersFormsTemplate, offRes, Ct);
            Assert.False(offBody.GetProperty("available").GetBoolean());
            Assert.Equal(JsonValueKind.Null, offBody.GetProperty("reason").ValueKind);
            Assert.Equal("en-US", offBody.GetProperty("culture").GetString());
        }

        // Conversación inexistente -> 404.
        using (var notFoundRes = await ownerClient.GetAsync($"{CustomersInbox}/conversations/{Guid.NewGuid()}/forms", Ct))
        {
            Assert.Equal(HttpStatusCode.NotFound, notFoundRes.StatusCode);
            await recorder.RecordAsync("Conversación inexistente al listar formularios", "GET", CustomersFormsTemplate, notFoundRes, Ct);
        }

        // 2) Prendemos forms sin formularios publicados -> available: false con reason para grisar el botón.
        await FormsTestData.EnableAsync(factory, tenantId);
        using (var emptyRes = await ownerClient.GetAsync($"{CustomersInbox}/conversations/{customerChatId}/forms", Ct))
        {
            Assert.Equal(HttpStatusCode.OK, emptyRes.StatusCode);
            var emptyBody = await recorder.RecordAsync("Sin formularios publicados para mandar", "GET", CustomersFormsTemplate, emptyRes, Ct);
            Assert.False(emptyBody.GetProperty("available").GetBoolean());
            Assert.False(string.IsNullOrWhiteSpace(emptyBody.GetProperty("reason").GetString()));
        }

        // 3) Creamos un catálogo con una opción especial («2 4 D 100%») y publicamos un formulario Both y otro solo Employees.
        var secretOptionText = "2 4 D 100% SecretBatch";
        var catalog = await FormsTestData.CreateManualAsync(factory, tenantId, "Insumos", ("P-01", secretOptionText), ("P-02", "Atrazina"));
        var bothForm = await CreateAndPublishFormAsync(ownerClient, host.Services, "Visita a cliente", "VIS", "Both", catalog.Id);
        var employeesOnlyForm = await CreateAndPublishFormAsync(ownerClient, host.Services, "Parte diario", "PAR", "Employees", catalogId: null);

        // En Clientes solo aparece «Visita a cliente» (nunca «Parte diario»), con conteo de opciones y sin nombres de opciones.
        using (var listCustomerRes = await ownerClient.GetAsync($"{CustomersInbox}/conversations/{customerChatId}/forms", Ct))
        {
            Assert.Equal(HttpStatusCode.OK, listCustomerRes.StatusCode);
            var rawJson = await listCustomerRes.Content.ReadAsStringAsync(Ct);
            Assert.DoesNotContain(secretOptionText, rawJson, StringComparison.Ordinal);
            var listBody = await recorder.RecordAsync("Formularios disponibles en Clientes", "GET", CustomersFormsTemplate, listCustomerRes, Ct);
            Assert.True(listBody.GetProperty("available").GetBoolean());
            Assert.Equal("en-US", listBody.GetProperty("culture").GetString());
            var singleForm = Assert.Single(listBody.GetProperty("forms").GetProperty("items").EnumerateArray());
            Assert.Equal(bothForm.FormId, singleForm.GetProperty("definitionId").GetGuid());
            Assert.Equal(2, singleForm.GetProperty("optionCounts")[0].GetProperty("count").GetInt32());
            Assert.Empty(singleForm.GetProperty("offerProblems").EnumerateArray());
        }

        // En Internos el empleado con formrecords.create ve ambos («Parte diario» y «Visita a cliente»).
        using (var listInternalRes = await ownerClient.GetAsync($"{InternalInbox}/conversations/{internalChatId}/forms", Ct))
        {
            Assert.Equal(HttpStatusCode.OK, listInternalRes.StatusCode);
            var internalBody = await recorder.RecordAsync("Formularios disponibles en Internos", "GET", InternalFormsTemplate, listInternalRes, Ct);
            Assert.True(internalBody.GetProperty("available").GetBoolean());
            Assert.Equal("es-AR", internalBody.GetProperty("culture").GetString());
            Assert.Equal(2, internalBody.GetProperty("forms").GetProperty("items").GetArrayLength());
        }

        // Validación 400 cuando text supera el máximo permitido.
        using (var invalidPost = await WhatsAppAttentionJourney.PostAsync(
            ownerClient,
            $"{CustomersInbox}/conversations/{customerChatId}/forms",
            new { definitionId = bothForm.FormId, versionId = bothForm.VersionId, text = new string('x', WhatsAppTextLimits.FlowMessageBody + 1) },
            Ct))
        {
            Assert.Equal(HttpStatusCode.BadRequest, invalidPost.StatusCode);
            await recorder.RecordAsync("Texto demasiado largo al mandar formulario", "POST", CustomersFormsTemplate, invalidPost, Ct);
        }

        // 4) Segundo número en otra WABA sin el Flow publicado -> NotPublishedForNumber en la oferta y 409 al mandar.
        var phone2 = WhatsAppAttentionJourney.NewNumberId();
        using (var connected2 = await WhatsAppAttentionJourney.ConnectAsync(ownerClient, phone2, Ct))
        {
            Assert.Equal(HttpStatusCode.Created, connected2.StatusCode);
        }
        var customerOnNewWaba = WhatsAppAttentionJourney.NewPhone();
        await ReceiveAndDrainAsync(host, anonymous, phone2, customerOnNewWaba, "Hola WABA nueva");
        var newWabaChatId = await FindChatIdAsync(ownerClient, CustomersInbox, customerOnNewWaba);

        using (var unpublishedListRes = await ownerClient.GetAsync($"{CustomersInbox}/conversations/{newWabaChatId}/forms", Ct))
        {
            Assert.Equal(HttpStatusCode.OK, unpublishedListRes.StatusCode);
            var unpublishedBody = await recorder.RecordAsync("Formulario sin Flow en la WABA del número", "GET", CustomersFormsTemplate, unpublishedListRes, Ct);
            var problem = Assert.Single(unpublishedBody.GetProperty("forms").GetProperty("items")[0].GetProperty("offerProblems").EnumerateArray());
            Assert.Equal(WhatsAppErrors.FlowNotPublishedForNumberCode, problem.GetProperty("code").GetString());
        }
        using (var unpublishedSendRes = await WhatsAppAttentionJourney.PostAsync(
            ownerClient,
            $"{CustomersInbox}/conversations/{newWabaChatId}/forms",
            new { definitionId = bothForm.FormId, versionId = bothForm.VersionId, text = (string?)null },
            Ct))
        {
            Assert.Equal(HttpStatusCode.Conflict, unpublishedSendRes.StatusCode);
            var err = await recorder.RecordAsync("Mandar en un número cuya WABA no tiene el Flow", "POST", CustomersFormsTemplate, unpublishedSendRes, Ct);
            Assert.Equal(WhatsAppErrors.FlowNotPublishedForNumberCode, err.GetProperty("code").GetString());
        }

        // 5) TakenByOther cuando otra persona tomó el chat.
        var takenCustomerPhone = WhatsAppAttentionJourney.NewPhone();
        await ReceiveAndDrainAsync(host, anonymous, phone1, takenCustomerPhone, "Hola equipo");
        var takenChatId = await FindChatIdAsync(ownerClient, CustomersInbox, takenCustomerPhone);
        using (var colleagueClient = await MemberClientAsync(factory, host, tenantId, Permissions.WhatsApp.Customers))
        {
            using var taken = await colleagueClient.PostAsync($"{CustomersInbox}/conversations/{takenChatId}/take", content: null, Ct);
            Assert.Equal(HttpStatusCode.OK, taken.StatusCode);

            using var takenSend = await WhatsAppAttentionJourney.PostAsync(
                ownerClient,
                $"{CustomersInbox}/conversations/{takenChatId}/forms",
                new { definitionId = bothForm.FormId, versionId = bothForm.VersionId, text = (string?)null },
                Ct);
            Assert.Equal(HttpStatusCode.Conflict, takenSend.StatusCode);
            var takenErr = await ReadJsonAsync(takenSend);
            Assert.Equal(WhatsAppErrors.ConversationTakenByOtherCode, takenErr.GetProperty("code").GetString());
            Assert.True(takenErr.TryGetProperty("takenBy", out _));
        }

        // 6) SendPending cuando hay un mensaje saliente en cola (OutboxStatus.Pending), pero NO cuando quedó «Sin confirmar» (Uncertain, 240).
        var pendingOutboxId = await InsertOutboundWithStatusAsync(host.Services, tenantId, customerChatId, OutboxStatus.Pending);
        using (var pendingGet = await ownerClient.GetAsync($"{CustomersInbox}/conversations/{customerChatId}/forms", Ct))
        {
            var pendingBody = await ReadJsonAsync(pendingGet);
            Assert.False(pendingBody.GetProperty("available").GetBoolean());
        }
        using (var pendingPost = await WhatsAppAttentionJourney.PostAsync(
            ownerClient,
            $"{CustomersInbox}/conversations/{customerChatId}/forms",
            new { definitionId = bothForm.FormId, versionId = bothForm.VersionId, text = (string?)null },
            Ct))
        {
            Assert.Equal(HttpStatusCode.Conflict, pendingPost.StatusCode);
            var pendingErr = await recorder.RecordAsync("Otro envío en curso en la conversación", "POST", CustomersFormsTemplate, pendingPost, Ct);
            Assert.Equal(WhatsAppErrors.ChatSendPendingCode, pendingErr.GetProperty("code").GetString());
        }

        // Pasamos ese outbox a Uncertain («Sin confirmar»): ya NO bloquea el envío (decisión 240).
        await SetOutboxStatusAsync(host.Services, pendingOutboxId, OutboxStatus.Uncertain);

        // 7) Envío idempotente en Clientes: cuenta destinataria en inglés -> mensaje por defecto en inglés y misma respuesta con la misma clave.
        var idemKey = Guid.NewGuid().ToString("D");
        Guid sentSessionId;
        Guid sentMessageId;
        using (var firstSend = await WhatsAppAttentionJourney.PostAsync(
            ownerClient,
            $"{CustomersInbox}/conversations/{customerChatId}/forms",
            new { definitionId = bothForm.FormId, versionId = bothForm.VersionId, text = (string?)null },
            Ct,
            idemKey))
        {
            Assert.Equal(HttpStatusCode.Accepted, firstSend.StatusCode);
            var body = await recorder.RecordAsync("Mandar formulario en Clientes con mensaje por defecto", "POST", CustomersFormsTemplate, firstSend, Ct);
            sentSessionId = body.GetProperty("sessionId").GetGuid();
            sentMessageId = body.GetProperty("messageId").GetGuid();
        }
        using (var replaySend = await WhatsAppAttentionJourney.PostAsync(
            ownerClient,
            $"{CustomersInbox}/conversations/{customerChatId}/forms",
            new { definitionId = bothForm.FormId, versionId = bothForm.VersionId, text = (string?)null },
            Ct,
            idemKey))
        {
            Assert.Equal(HttpStatusCode.Accepted, replaySend.StatusCode);
            var replayBody = await ReadJsonAsync(replaySend);
            Assert.Equal(sentSessionId, replayBody.GetProperty("sessionId").GetGuid());
            Assert.Equal(sentMessageId, replayBody.GetProperty("messageId").GetGuid());
        }

        // Comprobamos sesión, mensaje cifrado en inglés, outbox con prioridad Reply, el payload enviado por WhatsAppCloudClient y que los logs no filtran secretos.
        await VerifyPersistedSessionAndOutboxAsync(
            host.Services,
            tenantId,
            sentSessionId,
            sentMessageId,
            expectedCulture: "en-US",
            expectedText: "Complete the form “Visita a cliente”.",
            secretOptionText,
            cloud,
            logs);

        await MarkChatOutboxMessagesSentAsync(host.Services, tenantId, customerChatId);

        // 8) Envío en Internos (cuenta en español) -> mensaje por defecto en español; al dar de baja al miembro -> NotEmployee.
        using (var internalSend = await WhatsAppAttentionJourney.PostAsync(
            ownerClient,
            $"{InternalInbox}/conversations/{internalChatId}/forms",
            new { definitionId = employeesOnlyForm.FormId, versionId = employeesOnlyForm.VersionId, text = (string?)null },
            Ct))
        {
            Assert.Equal(HttpStatusCode.Accepted, internalSend.StatusCode);
            var internalSent = await recorder.RecordAsync("Mandar formulario en Internos", "POST", InternalFormsTemplate, internalSend, Ct);
            var internalMsgId = internalSent.GetProperty("messageId").GetGuid();
            await using var scope = host.Services.CreateAsyncScope();
            using var _ = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(tenantId);
            var msg = await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>()
                .Set<WhatsAppChatMessage>().AsNoTracking().SingleAsync(m => m.Id == internalMsgId, Ct);
            Assert.Equal("Completá el formulario «Parte diario».", msg.Text);
        }
        await MarkChatOutboxMessagesSentAsync(host.Services, tenantId, internalChatId);

        await DeactivateMemberAsync(factory.Services, tenantId, employeeUserId);
        using (var notEmpGet = await ownerClient.GetAsync($"{InternalInbox}/conversations/{internalChatId}/forms", Ct))
        {
            var notEmpBody = await recorder.RecordAsync("Persona que dejó de ser miembro en Internos", "GET", InternalFormsTemplate, notEmpGet, Ct);
            Assert.False(notEmpBody.GetProperty("available").GetBoolean());
        }
        using (var notEmpPost = await WhatsAppAttentionJourney.PostAsync(
            ownerClient,
            $"{InternalInbox}/conversations/{internalChatId}/forms",
            new { definitionId = employeesOnlyForm.FormId, versionId = employeesOnlyForm.VersionId, text = (string?)null },
            Ct))
        {
            Assert.Equal(HttpStatusCode.Conflict, notEmpPost.StatusCode);
            var err = await recorder.RecordAsync("Mandar en Internos a quien dejó de ser miembro", "POST", InternalFormsTemplate, notEmpPost, Ct);
            Assert.Equal(WhatsAppErrors.ChatNotEmployeeCode, err.GetProperty("code").GetString());
        }

        // 9) WindowClosed, PaymentRequired y ReadOnly en Clientes.
        await AgeInboundWindowAsync(factory.AdminConnectionString, tenantId, customerChatId, hours: 25);
        using (var windowClosedRes = await WhatsAppAttentionJourney.PostAsync(
            ownerClient,
            $"{CustomersInbox}/conversations/{customerChatId}/forms",
            new { definitionId = bothForm.FormId, versionId = bothForm.VersionId, text = (string?)null },
            Ct))
        {
            Assert.Equal(HttpStatusCode.Conflict, windowClosedRes.StatusCode);
            var windowErr = await recorder.RecordAsync("Ventana de 24 horas vencida al mandar formulario", "POST", CustomersFormsTemplate, windowClosedRes, Ct);
            Assert.Equal(WhatsAppErrors.ConversationWindowClosedCode, windowErr.GetProperty("code").GetString());
        }
        await AgeInboundWindowAsync(factory.AdminConnectionString, tenantId, customerChatId, hours: -25);

        // Número sin medio de pago y cupo gratis agotado -> PaymentRequired; desconectado -> ReadOnly.
        graph.HasPayment = false;
        var unpaidPhone = WhatsAppAttentionJourney.NewNumberId();
        Guid unpaidChannelId;
        using (var connectedUnpaid = await WhatsAppAttentionJourney.ConnectAsync(ownerClient, unpaidPhone, Ct))
        {
            Assert.Equal(HttpStatusCode.Created, connectedUnpaid.StatusCode);
            unpaidChannelId = (await ReadJsonAsync(connectedUnpaid)).GetProperty("id").GetGuid();
        }
        // Publicamos nueva versión para que la WABA de unpaidPhone tenga su Flow.
        var v2Hash = (await CheckAsync(ownerClient, bothForm.FormId)).GetProperty("contentHash").GetString()!;
        using (var pubV2 = await PostIdempotentAsync(ownerClient, $"{FormsRoot}/{bothForm.FormId}/publications", new { contentHash = v2Hash }))
        {
            Assert.Equal(HttpStatusCode.Accepted, pubV2.StatusCode);
        }
        await RunWorkerIterationAsync(host.Services);
        var activeV2Id = (await ownerClient.GetFromJsonAsync<JsonElement>($"{FormsRoot}/{bothForm.FormId}", Ct))
            .GetProperty("activeVersion").GetProperty("id").GetGuid();

        var unpaidCustomer = WhatsAppAttentionJourney.NewPhone();
        await ReceiveAndDrainAsync(host, anonymous, unpaidPhone, unpaidCustomer, "Consulta");
        var unpaidChatId = await FindChatIdAsync(ownerClient, CustomersInbox, unpaidCustomer);
        await WhatsAppAttentionJourney.SpendFreeServiceQuotaAsync(host.Services, unpaidChannelId, Ct);

        using (var paymentReq = await WhatsAppAttentionJourney.PostAsync(
            ownerClient,
            $"{CustomersInbox}/conversations/{unpaidChatId}/forms",
            new { definitionId = bothForm.FormId, versionId = activeV2Id, text = (string?)null },
            Ct))
        {
            Assert.Equal(HttpStatusCode.Conflict, paymentReq.StatusCode);
            Assert.Equal(WhatsAppErrors.ConversationPaymentRequiredCode, (await ReadJsonAsync(paymentReq)).GetProperty("code").GetString());
        }

        await DisconnectChannelAsync(ownerClient, unpaidChannelId);
        using (var readOnlyRes = await WhatsAppAttentionJourney.PostAsync(
            ownerClient,
            $"{CustomersInbox}/conversations/{unpaidChatId}/forms",
            new { definitionId = bothForm.FormId, versionId = activeV2Id, text = (string?)null },
            Ct))
        {
            Assert.Equal(HttpStatusCode.Conflict, readOnlyRes.StatusCode);
            Assert.Equal(WhatsAppErrors.ConversationReadOnlyCode, (await ReadJsonAsync(readOnlyRes)).GetProperty("code").GetString());
        }

        // 10) Grabamos también los ejemplos de flowSessionHours / maxFlowSessionHours en configuración de organización y Plataforma.
        using (var orgGet = await ownerClient.GetAsync(OrgSettingsPath, Ct))
        {
            var orgBody = await recorder.RecordAsync("Configuración de WhatsApp de la organización con tiempo para contestar", "GET", OrgSettingsPath, orgGet, Ct);
            var orgVer = orgBody.GetProperty("version").GetUInt32();
            using var orgPut = await ownerClient.PutAsJsonAsync(OrgSettingsPath, new { chatRetentionDays = 90, flowSessionHours = 48, version = orgVer }, Ct);
            Assert.Equal(HttpStatusCode.OK, orgPut.StatusCode);
            await recorder.RecordAsync("Guardar tiempo para contestar en la organización", "PUT", OrgSettingsPath, orgPut, Ct);
        }
        using (var platGet = await platformOperator.GetAsync(PlatformSettingsPath, Ct))
        {
            var platBody = await recorder.RecordAsync("Configuración de WhatsApp de Plataforma con máximo para contestar", "GET", PlatformSettingsPath, platGet, Ct);
            var platVer = platBody.GetProperty("version").GetUInt32();
            using var platPut = await platformOperator.PutAsJsonAsync(PlatformSettingsPath, new
            {
                allowedCountries = new[] { "AR" },
                chatRetentionDays = 90,
                maxOrganizationChatRetentionDays = 3650,
                maxFlowSessionHours = 168,
                version = platVer,
            }, Ct);
            Assert.Equal(HttpStatusCode.OK, platPut.StatusCode);
            await recorder.RecordAsync("Guardar máximo de horas para contestar en Plataforma", "PUT", PlatformSettingsPath, platPut, Ct);
        }

        recorder.Publish();
    }

    [Fact]
    public async Task Flow_session_hours_ceiling_validates_put_handles_409_and_shortens_only_new_sessions_without_touching_saved_value_or_other_org()
    {
        await using var isolated = new ApiFactory();
        await isolated.InitializeAsync();
        var graph = new FakeGraph();
        var flowClient = new PublishingFakeFlowClient();
        await using var host = CreateHost(isolated, graph, flowClient);

        using var platform = await OperatorAsync(host);
        using var anonymous = WhatsAppAttentionJourney.Client(host);

        // Plataforma fija inicialmente maxFlowSessionHours = 120.
        var platVer0 = (await ReadJsonAsync(await platform.GetAsync(PlatformSettingsPath, Ct))).GetProperty("version").GetUInt32();
        using (var platSave1 = await platform.PutAsJsonAsync(PlatformSettingsPath, new
        {
            allowedCountries = new[] { "AR" },
            chatRetentionDays = 90,
            maxOrganizationChatRetentionDays = 3650,
            maxFlowSessionHours = 120,
            version = platVer0,
        }, Ct))
        {
            Assert.Equal(HttpStatusCode.OK, platSave1.StatusCode);
        }

        // Organización A (elige 96 h) y Organización B (elige 36 h).
        using var clientA = WhatsAppAttentionJourney.Client(host);
        var (_, tenantA) = await WhatsAppAttentionJourney.OrganizationAsync(isolated, host, clientA, Ct);
        await FormsTestData.EnableAsync(isolated, tenantA);

        using var clientB = WhatsAppAttentionJourney.Client(host);
        var (_, tenantB) = await WhatsAppAttentionJourney.OrganizationAsync(isolated, host, clientB, Ct);
        await FormsTestData.EnableAsync(isolated, tenantB);

        // Guardar por encima del tope (121 > 120) -> 400 WhatsApp.Settings.FlowSessionHoursOutOfRange en flowSessionHours.
        var verA0 = (await ReadJsonAsync(await clientA.GetAsync(OrgSettingsPath, Ct))).GetProperty("version").GetUInt32();
        using (var overRes = await clientA.PutAsJsonAsync(OrgSettingsPath, new { chatRetentionDays = 90, flowSessionHours = 121, version = verA0 }, Ct))
        {
            Assert.Equal(HttpStatusCode.BadRequest, overRes.StatusCode);
            var problem = await ReadJsonAsync(overRes);
            Assert.Equal(WhatsAppErrors.FlowSessionHoursOutOfRangeCode, problem.GetProperty("code").GetString());
            Assert.Contains("120", problem.GetProperty("errors").GetProperty("flowSessionHours")[0].GetString(), StringComparison.Ordinal);
        }

        // Organización A guarda 96 h y probamos 409 con versión vieja.
        uint verA1;
        using (var saveA = await clientA.PutAsJsonAsync(OrgSettingsPath, new { chatRetentionDays = 90, flowSessionHours = 96, version = verA0 }, Ct))
        {
            Assert.Equal(HttpStatusCode.OK, saveA.StatusCode);
            verA1 = (await ReadJsonAsync(saveA)).GetProperty("version").GetUInt32();
        }
        using (var staleA = await clientA.PutAsJsonAsync(OrgSettingsPath, new { chatRetentionDays = 90, flowSessionHours = 72, version = verA0 }, Ct))
        {
            Assert.Equal(HttpStatusCode.Conflict, staleA.StatusCode);
            Assert.Equal("General.ConcurrencyConflict", (await ReadJsonAsync(staleA)).GetProperty("code").GetString());
        }
        // Omitir flowSessionHours (null, convivencia ADR 0060) conserva 96 h.
        using (var omitA = await clientA.PutAsJsonAsync(OrgSettingsPath, new { chatRetentionDays = 60, version = verA1 }, Ct))
        {
            Assert.Equal(HttpStatusCode.OK, omitA.StatusCode);
        }
        Assert.Equal(96, (await ReadJsonAsync(await clientA.GetAsync(OrgSettingsPath, Ct))).GetProperty("flowSessionHours").GetInt32());

        // Organización B guarda 36 h.
        var verB0 = (await ReadJsonAsync(await clientB.GetAsync(OrgSettingsPath, Ct))).GetProperty("version").GetUInt32();
        using (var saveB = await clientB.PutAsJsonAsync(OrgSettingsPath, new { chatRetentionDays = 90, flowSessionHours = 36, version = verB0 }, Ct))
        {
            Assert.Equal(HttpStatusCode.OK, saveB.StatusCode);
        }

        // Conectamos números, publicamos un formulario en cada organización y mandamos la primera sesión de A (+96 h).
        var phoneA = WhatsAppAttentionJourney.NewNumberId();
        (await WhatsAppAttentionJourney.ConnectAsync(clientA, phoneA, Ct)).Dispose();
        var formA = await CreateAndPublishFormAsync(clientA, host.Services, "Encuesta A", "ENA", "Both", catalogId: null);

        var custA1 = WhatsAppAttentionJourney.NewPhone();
        await ReceiveAndDrainAsync(host, anonymous, phoneA, custA1, "Hola A1");
        var chatA1 = await FindChatIdAsync(clientA, CustomersInbox, custA1);

        Guid sessionA1Id;
        using (var sendA1 = await WhatsAppAttentionJourney.PostAsync(
            clientA,
            $"{CustomersInbox}/conversations/{chatA1}/forms",
            new { definitionId = formA.FormId, versionId = formA.VersionId, text = "Completá por favor." },
            Ct))
        {
            Assert.Equal(HttpStatusCode.Accepted, sendA1.StatusCode);
            sessionA1Id = (await ReadJsonAsync(sendA1)).GetProperty("sessionId").GetGuid();
        }
        var sessionA1Before = await ReadSessionAsync(host.Services, tenantA, sessionA1Id);
        Assert.Equal(sessionA1Before.SentAtUtc.AddHours(96), sessionA1Before.ExpiresAtUtc);

        // Plataforma baja maxFlowSessionHours a 48 h:
        // - lo guardado en A sigue en 96 (decisión 285: GET devuelve flowSessionHours=96, maxFlowSessionHours=48);
        // - la sesión vieja de A conserva su vencimiento (+96 h);
        // - una sesión nueva de A vence en +48 h;
        // - una sesión nueva de B (que eligió 36 h <= 48 h) sigue venciendo en +36 h.
        var platVer1 = (await ReadJsonAsync(await platform.GetAsync(PlatformSettingsPath, Ct))).GetProperty("version").GetUInt32();
        using (var platSave2 = await platform.PutAsJsonAsync(PlatformSettingsPath, new
        {
            allowedCountries = new[] { "AR" },
            chatRetentionDays = 90,
            maxOrganizationChatRetentionDays = 3650,
            maxFlowSessionHours = 48,
            version = platVer1,
        }, Ct))
        {
            Assert.Equal(HttpStatusCode.OK, platSave2.StatusCode);
        }

        var settingsAAfter = await ReadJsonAsync(await clientA.GetAsync(OrgSettingsPath, Ct));
        Assert.Equal(96, settingsAAfter.GetProperty("flowSessionHours").GetInt32());
        Assert.Equal(48, settingsAAfter.GetProperty("maxFlowSessionHours").GetInt32());

        var sessionA1After = await ReadSessionAsync(host.Services, tenantA, sessionA1Id);
        Assert.Equal(sessionA1Before.ExpiresAtUtc, sessionA1After.ExpiresAtUtc);

        var custA2 = WhatsAppAttentionJourney.NewPhone();
        await ReceiveAndDrainAsync(host, anonymous, phoneA, custA2, "Hola A2");
        var chatA2 = await FindChatIdAsync(clientA, CustomersInbox, custA2);
        Guid sessionA2Id;
        using (var sendA2 = await WhatsAppAttentionJourney.PostAsync(
            clientA,
            $"{CustomersInbox}/conversations/{chatA2}/forms",
            new { definitionId = formA.FormId, versionId = formA.VersionId, text = (string?)null },
            Ct))
        {
            Assert.Equal(HttpStatusCode.Accepted, sendA2.StatusCode);
            sessionA2Id = (await ReadJsonAsync(sendA2)).GetProperty("sessionId").GetGuid();
        }
        var sessionA2 = await ReadSessionAsync(host.Services, tenantA, sessionA2Id);
        Assert.Equal(sessionA2.SentAtUtc.AddHours(48), sessionA2.ExpiresAtUtc);

        var phoneB = WhatsAppAttentionJourney.NewNumberId();
        (await WhatsAppAttentionJourney.ConnectAsync(clientB, phoneB, Ct)).Dispose();
        var formB = await CreateAndPublishFormAsync(clientB, host.Services, "Encuesta B", "ENB", "Both", catalogId: null);
        var custB = WhatsAppAttentionJourney.NewPhone();
        await ReceiveAndDrainAsync(host, anonymous, phoneB, custB, "Hola B");
        var chatB = await FindChatIdAsync(clientB, CustomersInbox, custB);
        Guid sessionBId;
        using (var sendB = await WhatsAppAttentionJourney.PostAsync(
            clientB,
            $"{CustomersInbox}/conversations/{chatB}/forms",
            new { definitionId = formB.FormId, versionId = formB.VersionId, text = (string?)null },
            Ct))
        {
            Assert.Equal(HttpStatusCode.Accepted, sendB.StatusCode);
            sessionBId = (await ReadJsonAsync(sendB)).GetProperty("sessionId").GetGuid();
        }
        var sessionB = await ReadSessionAsync(host.Services, tenantB, sessionBId);
        Assert.Equal(sessionB.SentAtUtc.AddHours(36), sessionB.ExpiresAtUtc);
    }

    [Fact]
    public async Task Rls_isolates_flow_sessions_and_protected_offer_across_organizations_and_migration_roundtrips()
    {
        await using var isolated = new ApiFactory();
        await isolated.InitializeAsync();
        var graph = new FakeGraph();
        var flowClient = new PublishingFakeFlowClient();
        await using var host = CreateHost(isolated, graph, flowClient);

        using var anonymous = WhatsAppAttentionJourney.Client(host);
        using var clientA = WhatsAppAttentionJourney.Client(host);
        var (_, tenantA) = await WhatsAppAttentionJourney.OrganizationAsync(isolated, host, clientA, Ct);
        await FormsTestData.EnableAsync(isolated, tenantA);

        using var clientB = WhatsAppAttentionJourney.Client(host);
        var (_, tenantB) = await WhatsAppAttentionJourney.OrganizationAsync(isolated, host, clientB, Ct);
        await FormsTestData.EnableAsync(isolated, tenantB);

        var phoneA = WhatsAppAttentionJourney.NewNumberId();
        (await WhatsAppAttentionJourney.ConnectAsync(clientA, phoneA, Ct)).Dispose();
        var catalogA = await FormsTestData.CreateManualAsync(isolated, tenantA, "Catálogo A", ("A1", "Opción secreta A"));
        var formA = await CreateAndPublishFormAsync(clientA, host.Services, "Formulario A", "FMA", "Both", catalogA.Id);

        var custA = WhatsAppAttentionJourney.NewPhone();
        await ReceiveAndDrainAsync(host, anonymous, phoneA, custA, "Hola RLS");
        var chatA = await FindChatIdAsync(clientA, CustomersInbox, custA);

        Guid sessionId;
        Guid messageId;
        using (var sent = await WhatsAppAttentionJourney.PostAsync(
            clientA,
            $"{CustomersInbox}/conversations/{chatA}/forms",
            new { definitionId = formA.FormId, versionId = formA.VersionId, text = (string?)null },
            Ct))
        {
            Assert.Equal(HttpStatusCode.Accepted, sent.StatusCode);
            var body = await ReadJsonAsync(sent);
            sessionId = body.GetProperty("sessionId").GetGuid();
            messageId = body.GetProperty("messageId").GetGuid();
        }

        // Organización B recibe 404 en las rutas de A y ve 0 sesiones en su alcance.
        using (var crossGet = await clientB.GetAsync($"{CustomersInbox}/conversations/{chatA}/forms", Ct))
        {
            Assert.Equal(HttpStatusCode.NotFound, crossGet.StatusCode);
        }
        using (var crossPost = await WhatsAppAttentionJourney.PostAsync(
            clientB,
            $"{CustomersInbox}/conversations/{chatA}/forms",
            new { definitionId = formA.FormId, versionId = formA.VersionId, text = (string?)null },
            Ct))
        {
            Assert.Equal(HttpStatusCode.NotFound, crossPost.StatusCode);
        }

        var sessionA = await ReadSessionAsync(host.Services, tenantA, sessionId);
        Assert.NotNull(sessionA.ProtectedOffer);
        var protector = host.Services.GetRequiredService<IPayloadProtector>();
        Assert.Contains("Opción secreta A", protector.Unprotect(sessionA.ProtectedOffer!, tenantA), StringComparison.Ordinal);
        Assert.ThrowsAny<CryptographicException>(() => protector.Unprotect(sessionA.ProtectedOffer!, tenantB));

        await using (var scopeB = host.Services.CreateAsyncScope())
        {
            using var _ = scopeB.ServiceProvider.GetRequiredService<ITenantScope>().Enter(tenantB);
            var countB = await scopeB.ServiceProvider.GetRequiredService<ApplicationDbContext>()
                .Set<WhatsAppFlowSession>().CountAsync(Ct);
            Assert.Equal(0, countB);
        }

        // Con mt_app sin app.tenant_id, RLS forzada devuelve 0 filas, e intentar cambiar TenantId falla por trigger.
        await using (var runtimeConn = new NpgsqlConnection(isolated.ConnectionString))
        {
            await runtimeConn.OpenAsync(Ct);
            await using var countCmd = new NpgsqlCommand("""SELECT count(*) FROM tenant."WhatsAppFlowSessions" """, runtimeConn);
            Assert.Equal(0L, await countCmd.ExecuteScalarAsync(Ct));

            await using var setTenant = new NpgsqlCommand("SELECT set_config('app.tenant_id', @tenant, false)", runtimeConn);
            setTenant.Parameters.AddWithValue("tenant", tenantA.ToString());
            await setTenant.ExecuteNonQueryAsync(Ct);

            await using var mutateTenant = new NpgsqlCommand(
                """UPDATE tenant."WhatsAppFlowSessions" SET "TenantId" = @other WHERE "Id" = @id""", runtimeConn);
            mutateTenant.Parameters.AddWithValue("other", tenantB);
            mutateTenant.Parameters.AddWithValue("id", sessionId);
            await Assert.ThrowsAsync<PostgresException>(() => mutateTenant.ExecuteNonQueryAsync(Ct));
        }

        // Migración Up/Down: mientras exista la sesión o el mensaje Form, Down se niega sin perder RLS forzada.
        var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseNpgsql(isolated.AdminConnectionString);
        options.UseOpenIddict<Guid>();
        await using var adminDb = new ApplicationDbContext(options.Options, new NoTenant());
        var migrations = adminDb.Database.GetMigrations().ToArray();
        var index = Array.FindIndex(migrations, name => name.EndsWith("_WhatsAppFlowSessions", StringComparison.Ordinal));
        Assert.True(index > 0);
        var previous = migrations[index - 1];
        var current = migrations[index];
        var migrator = adminDb.GetService<IMigrator>();

        // El Down histórico se prueba en su propio tramo, con la base aislada, sin bajar las migraciones posteriores.
        var applied = (await adminDb.Database.GetAppliedMigrationsAsync(Ct)).ToArray();
        var refused = await Assert.ThrowsAsync<PostgresException>(() => TransactionalMigrationScripts.ApplyAsync(
            migrator, isolated.AdminConnectionString, current, previous, Ct));
        Assert.Equal(PostgresErrorCodes.RaiseException, refused.SqlState);
        Assert.Contains("WhatsApp Flow session data or custom session hours", refused.MessageText, StringComparison.Ordinal);
        Assert.Equal(applied, await adminDb.Database.GetAppliedMigrationsAsync(Ct));
        Assert.True(await IsRlsForcedAsync(isolated.AdminConnectionString));

        // Limpiamos el mensaje y la sesión: Down baja limpio y Up restaura tabla, columnas, RLS y permisos sin cambios pendientes.
        await using (var adminConn = new NpgsqlConnection(isolated.AdminConnectionString))
        {
            await adminConn.OpenAsync(Ct);
            await using var enter = new NpgsqlCommand("SELECT set_config('app.tenant_id', @tenant, false)", adminConn);
            enter.Parameters.AddWithValue("tenant", tenantA.ToString());
            await enter.ExecuteNonQueryAsync(Ct);

            await using var delMsg = new NpgsqlCommand("""DELETE FROM tenant."WhatsAppChatMessages" WHERE "Id" = @id""", adminConn);
            delMsg.Parameters.AddWithValue("id", messageId);
            Assert.Equal(1, await delMsg.ExecuteNonQueryAsync(Ct));

            await using var delSession = new NpgsqlCommand("""DELETE FROM tenant."WhatsAppFlowSessions" WHERE "Id" = @id""", adminConn);
            delSession.Parameters.AddWithValue("id", sessionId);
            Assert.Equal(1, await delSession.ExecuteNonQueryAsync(Ct));
        }

        await TransactionalMigrationScripts.ApplyAsync(migrator, isolated.AdminConnectionString, current, previous, Ct);
        Assert.Equal(applied.Where(value => value != current), await adminDb.Database.GetAppliedMigrationsAsync(Ct));

        await TransactionalMigrationScripts.ApplyAsync(migrator, isolated.AdminConnectionString, previous, current, Ct);
        Assert.Equal(applied, await adminDb.Database.GetAppliedMigrationsAsync(Ct));
        Assert.True(await IsRlsForcedAsync(isolated.AdminConnectionString));
        Assert.False(adminDb.Database.HasPendingModelChanges());
    }

    [Fact]
    public async Task Replacement_column_roundtrips_and_preserves_a_link_in_a_private_session()
    {
        await using var isolated = new ApiFactory();
        await isolated.InitializeAsync();
        await using var host = CreateHost(isolated, new FakeGraph(), new PublishingFakeFlowClient());
        using var webhook = WhatsAppAttentionJourney.Client(host);
        using var client = WhatsAppAttentionJourney.Client(host);
        var (_, tenantId) = await WhatsAppAttentionJourney.OrganizationAsync(isolated, host, client, Ct);
        await FormsTestData.EnableAsync(isolated, tenantId);
        var channel = WhatsAppAttentionJourney.NewNumberId();
        using var connected = await WhatsAppAttentionJourney.ConnectAsync(client, channel, Ct);
        Assert.Equal(HttpStatusCode.Created, connected.StatusCode);
        var channelId = (await ReadJsonAsync(connected)).GetProperty("id").GetGuid();
        var form = await CreateAndPublishFormAsync(client, host.Services, "Formulario de prueba", "FRP", "Both", catalogId: null);
        var customer = WhatsAppAttentionJourney.NewPhone();
        await ReceiveAndDrainAsync(host, webhook, channel, customer, "Hola");
        var chatId = await FindChatIdAsync(client, CustomersInbox, customer);
        using var sent = await WhatsAppAttentionJourney.PostAsync(client, $"{CustomersInbox}/conversations/{chatId}/forms",
            new { definitionId = form.FormId, versionId = form.VersionId, text = (string?)null }, Ct);
        Assert.Equal(HttpStatusCode.Accepted, sent.StatusCode);
        var sessionId = (await ReadJsonAsync(sent)).GetProperty("sessionId").GetGuid();

        var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseNpgsql(isolated.AdminConnectionString);
        options.UseOpenIddict<Guid>();
        await using var admin = new ApplicationDbContext(options.Options, new NoTenant());
        var migrations = admin.Database.GetMigrations().ToArray();
        var current = Assert.Single(migrations, name => name.EndsWith("_WhatsAppFlowSessionReplacement", StringComparison.Ordinal));
        var previous = migrations[Array.IndexOf(migrations, current) - 1];
        var migrator = admin.GetService<IMigrator>();
        async Task ApplyAsync(string from, string to)
        {
            var script = migrator.GenerateScript(from, to, MigrationsSqlGenerationOptions.NoTransactions);
            await using var connection = new NpgsqlConnection(isolated.AdminConnectionString);
            await connection.OpenAsync(Ct);
            await using var transaction = await connection.BeginTransactionAsync(Ct);
            await using var command = new NpgsqlCommand(script, connection, transaction);
            await command.ExecuteNonQueryAsync(Ct);
            await transaction.CommitAsync(Ct);
        }

        await ApplyAsync(current, previous);
        Assert.DoesNotContain(current, await admin.Database.GetAppliedMigrationsAsync(Ct));
        await ApplyAsync(previous, current);
        Assert.Contains(current, await admin.Database.GetAppliedMigrationsAsync(Ct));
        Assert.Null((await ReadSessionAsync(host.Services, tenantId, sessionId)).ReplacedBySessionId);

        Guid replacementId;
        await using (var scope = host.Services.CreateAsyncScope())
        {
            var services = scope.ServiceProvider;
            using var organization = services.GetRequiredService<ITenantScope>().Enter(tenantId);
            var sessions = services.GetRequiredService<ApplicationDbContext>().Set<WhatsAppFlowSession>();
            var work = services.GetRequiredService<IUnitOfWork>();
            var saved = await work.ExecuteInTransactionAsync(async token =>
            {
                var original = await sessions.SingleAsync(session => session.Id == sessionId, token);
                var replacement = WhatsAppFlowSession.CreateForCustomer(original.ConversationId, original.RecipientContactId!.Value,
                    original.SentByUserId!.Value, original.VersionId, original.VersionNumber, original.BindingId, original.FormName,
                    original.Culture, Convert.ToHexString(RandomNumberGenerator.GetBytes(32)), original.SentAtUtc, original.ExpiresAtUtc,
                    original.ProtectedOffer, original.OfferHash);
                sessions.Add(replacement);
                return Result.Success((replacement.Id, original.SentAtUtc));
            }, CommitPolicy.OnSuccess, Ct);
            replacementId = saved.Value.Id;
            var linked = await work.ExecuteInTransactionAsync(async token =>
            {
                var repository = services.GetRequiredService<IWhatsAppFlowSessionRepository>();
                var sentAt = saved.Value.SentAtUtc;
                var first = Assert.Single(await repository.ListResendCandidatesAsync(channelId, customer, sentAt.AddSeconds(1),
                    sentAt, after: null, limit: 1, token));
                var second = Assert.Single(await repository.ListResendCandidatesAsync(channelId, customer, sentAt.AddSeconds(1),
                    sentAt, (first.SentAtUtc, first.SessionId), limit: 1, token));
                Assert.Equal(new[] { sessionId, replacementId }.Order(), new[] { first.SessionId, second.SessionId });

                var original = Assert.IsType<WhatsAppFlowSession>(await repository.GetForUpdateAsync(sessionId, token));
                original.MarkReplacedBy(replacementId);
                return Result.Success();
            }, CommitPolicy.OnSuccess, Ct);
            Assert.True(linked.IsSuccess);
        }

        var refused = await Assert.ThrowsAsync<PostgresException>(() => ApplyAsync(current, previous));
        Assert.Equal(PostgresErrorCodes.RaiseException, refused.SqlState);
        Assert.Contains(current, await admin.Database.GetAppliedMigrationsAsync(Ct));
        Assert.True(await IsRlsForcedAsync(isolated.AdminConnectionString));
        Assert.Equal(replacementId, (await ReadSessionAsync(host.Services, tenantId, sessionId)).ReplacedBySessionId);
    }

    internal static WebApplicationFactory<Program> CreateHost(ApiFactory targetFactory, FakeGraph graph, PublishingFakeFlowClient flowClient,
        CapturedLogs? logs = null, CapturingCloudHandler? cloud = null) =>
        WhatsAppAttentionJourney.Host(targetFactory, graph, logs)
            .WithFakeCloud()
            .WithWebHostBuilder(builder =>
            {
                builder.ConfigureTestServices(services =>
                {
                    services.RemoveAll<IWhatsAppFlowClient>();
                    services.AddSingleton<IWhatsAppFlowClient>(flowClient);
                    if (cloud is not null)
                    {
                        services.AddHttpClient<ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp.WhatsAppCloudClient>()
                            .ConfigurePrimaryHttpMessageHandler(() => cloud);
                    }
                });
            });

    private static async Task<HttpClient> OperatorAsync(WebApplicationFactory<Program> host)
    {
        var client = WhatsAppAttentionJourney.Client(host);
        var account = await AccountJourney.RegisterAsync(host, client, Ct);
        await PlatformOperators.GrantAsync(host.Services, account.UserId, PlatformOperators.All, Ct);
        await AccountJourney.AuthorizeAsync(client, "platform", Ct);
        return client;
    }

    private static async Task<HttpClient> MemberClientAsync(ApiFactory targetFactory, WebApplicationFactory<Program> host, Guid tenantId,
        params string[] permissions)
    {
        var client = WhatsAppAttentionJourney.Client(host);
        var account = await AccountJourney.RegisterAsync(host, client, Ct);
        await AddMemberWithPermissionsAsync(targetFactory, tenantId, account.UserId, permissions);
        await AccountJourney.AuthorizeAsync(client, "business", Ct, tenantId);
        return client;
    }

    internal static async Task AddMemberWithPermissionsAsync(ApiFactory targetFactory, Guid tenantId, Guid userId, params string[] permissions)
    {
        var memberId = await OrganizationJourney.AddActiveMemberAsync(targetFactory, tenantId, userId, Ct);
        if (permissions.Length == 0) return;

        using var scope = targetFactory.Services.CreateScope();
        var services = scope.ServiceProvider;
        using var _ = services.GetRequiredService<ITenantScope>().Enter(tenantId);
        var saved = await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
        {
            var role = Role.Create("Rol " + Guid.NewGuid().ToString("N")[..8], null, RoleScope.Organization, null, permissions).Value;
            var db = services.GetRequiredService<ApplicationDbContext>();
            db.Add(role);
            db.Add(RoleAssignment.Assign(memberId, role.Id, role.Scope, null, null).Value);
            return Task.FromResult(Result.Success());
        }, CommitPolicy.OnSuccess, Ct);
        Assert.True(saved.IsSuccess);
    }

    internal static async Task<Guid> CreateVerifiedPhoneUserAsync(IServiceProvider root, string displayName, string culture, string phone)
    {
        await using var scope = root.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var userId = Guid.Empty;
        await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
        {
            userId = (await services.GetRequiredService<IUserRepository>()
                .CreateAsync(displayName, culture, "America/Argentina/Buenos_Aires", ct)).Id;
            var method = LoginMethod.CreatePhone(userId, PhoneNumber.Create(phone).Value);
            method.Verify(services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime);
            services.GetRequiredService<ILoginMethodRepository>().Add(method);
            return Result.Success();
        }, CommitPolicy.OnSuccess, Ct);
        return userId;
    }

    internal static async Task DeactivateMemberAsync(IServiceProvider root, Guid tenantId, Guid userId)
    {
        await using var scope = root.CreateAsyncScope();
        using var _ = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(tenantId);
        await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
        {
            var member = await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>()
                .Members.SingleAsync(m => m.UserId == userId, ct);
            Assert.True(member.Deactivate().IsSuccess);
            return Result.Success();
        }, CommitPolicy.OnSuccess, Ct);
    }

    internal static async Task<(Guid FormId, Guid VersionId)> CreateAndPublishFormAsync(HttpClient client, IServiceProvider hostServices,
        string name, string prefix, string audience, Guid? catalogId, bool location = false)
    {
        object[] questions = catalogId is { } catId
            ?
            [
                new { type = "Choice", label = "Insumo", required = true, catalogId = catId },
                new { type = "YesNo", label = "¿Conforme?", required = true },
            ]
            :
            [
                new { type = "ShortText", label = "Observaciones", required = true, maxLength = 80 },
            ];

        if (location) questions = [.. questions, new { type = "Location", label = "Ubicación", required = false }];
        Guid formId;
        using (var created = await PostIdempotentAsync(client, FormsRoot, new
        {
            name,
            prefix,
            audience,
            submitLabel = "Enviar",
            questions,
        }))
        {
            Assert.Equal(HttpStatusCode.Created, created.StatusCode);
            formId = (await ReadJsonAsync(created)).GetProperty("id").GetGuid();
        }

        var check = await CheckAsync(client, formId);
        Assert.True(check.GetProperty("canPublish").GetBoolean());
        var hash = check.GetProperty("contentHash").GetString()!;

        using (var pub = await PostIdempotentAsync(client, $"{FormsRoot}/{formId}/publications", new { contentHash = hash }))
        {
            Assert.Equal(HttpStatusCode.Accepted, pub.StatusCode);
        }

        await RunWorkerIterationAsync(hostServices);

        var detail = await client.GetFromJsonAsync<JsonElement>($"{FormsRoot}/{formId}", Ct);
        var versionId = detail.GetProperty("activeVersion").GetProperty("id").GetGuid();
        return (formId, versionId);
    }

    private static async Task<Guid> FindChatIdAsync(HttpClient client, string inboxRoot, string phone)
    {
        using var res = await client.GetAsync($"{inboxRoot}/conversations", Ct);
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        var list = await ReadJsonAsync(res);
        return list.GetProperty("conversations").GetProperty("items").EnumerateArray()
            .Single(row => row.GetProperty("displayNumber").GetString() == phone)
            .GetProperty("id").GetGuid();
    }

    private static async Task<Guid> InsertOutboundWithStatusAsync(IServiceProvider root, Guid tenantId, Guid chatId, OutboxStatus status)
    {
        await using var scope = root.CreateAsyncScope();
        var sp = scope.ServiceProvider;
        using var _ = sp.GetRequiredService<ITenantScope>().Enter(tenantId);
        var outboxId = Guid.Empty;
        await sp.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
        {
            var db = sp.GetRequiredService<ApplicationDbContext>();
            var now = sp.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
            var protectedPayload = sp.GetRequiredService<IPayloadProtector>().Protect("{}");
            // Programado en el futuro para que el despachador de fondo no lo tome mientras probamos SendPending.
            var notBeforeUtc = status == OutboxStatus.Pending ? now.AddHours(1) : (DateTime?)null;
            var outbox = OutboxMessage.Enqueue("whatsapp", protectedPayload, now,
                discardAfterUtc: (notBeforeUtc ?? now).AddHours(24),
                notBeforeUtc: notBeforeUtc);
            if (status == OutboxStatus.Uncertain)
            {
                var lease = Guid.NewGuid();
                outbox.TryClaim(lease, now, TimeSpan.FromMinutes(1), 3);
                outbox.TryComplete(lease, OutboxAttemptOutcome.Uncertain, null, "WhatsApp.Send.Unavailable", now, TimeSpan.FromSeconds(5), 3);
            }
            outboxId = outbox.Id;
            db.OutboxMessages.Add(outbox);
            db.Set<WhatsAppChatMessage>().Add(WhatsAppChatMessage.Outbound(
                chatId, WhatsAppChatMessageKind.Text, Guid.NewGuid(), "Operador", "Previo", outbox.Id, null, now));
            return Task.FromResult(Result.Success());
        }, CommitPolicy.OnSuccess, Ct);
        return outboxId;
    }

    private static async Task SetOutboxStatusAsync(IServiceProvider root, Guid outboxId, OutboxStatus status)
    {
        await using var scope = root.CreateAsyncScope();
        var sp = scope.ServiceProvider;
        await sp.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
        {
            var db = sp.GetRequiredService<ApplicationDbContext>();
            var now = sp.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
            var outbox = await db.OutboxMessages.SingleAsync(m => m.Id == outboxId, ct);
            if (status == OutboxStatus.Uncertain)
            {
                var claimTime = now.AddHours(2);
                var lease = Guid.NewGuid();
                Assert.Equal(OutboxClaimResult.Claimed, outbox.TryClaim(lease, claimTime, TimeSpan.FromMinutes(1), 3));
                Assert.True(outbox.TryComplete(lease, OutboxAttemptOutcome.Uncertain, null, "WhatsApp.Send.Unavailable", claimTime, TimeSpan.FromSeconds(5), 3));
            }
            else if (status == OutboxStatus.Sent)
            {
                outbox.MarkSent(now);
            }
            return Result.Success();
        }, CommitPolicy.OnSuccess, Ct);
    }

    private static async Task MarkChatOutboxMessagesSentAsync(IServiceProvider root, Guid tenantId, Guid chatId)
    {
        await using var scope = root.CreateAsyncScope();
        var sp = scope.ServiceProvider;
        using var _ = sp.GetRequiredService<ITenantScope>().Enter(tenantId);
        await sp.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
        {
            var db = sp.GetRequiredService<ApplicationDbContext>();
            var now = sp.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
            var outboxIds = await db.Set<WhatsAppChatMessage>()
                .Where(m => m.ChatId == chatId && m.OutboxMessageId != null)
                .Select(m => m.OutboxMessageId!.Value)
                .ToListAsync(ct);
            var outboxes = await db.OutboxMessages.Where(o => outboxIds.Contains(o.Id) && o.Status == OutboxStatus.Pending).ToListAsync(ct);
            foreach (var outbox in outboxes)
            {
                outbox.MarkSent(now);
            }
            return Result.Success();
        }, CommitPolicy.OnSuccess, Ct);
    }

    private static async Task VerifyPersistedSessionAndOutboxAsync(
        IServiceProvider root,
        Guid tenantId,
        Guid sessionId,
        Guid messageId,
        string expectedCulture,
        string expectedText,
        string secretOptionText,
        CapturingCloudHandler cloud,
        CapturedLogs logs)
    {
        // Despachamos de inmediato y comprobamos el mensaje interactivo de tipo flow entregado al Cloud API simulado.
        await DrainOutboxAsync(root);
        var flowJson = await cloud.WaitForFlowPayloadAsync(Ct);
        using var payloadDoc = JsonDocument.Parse(flowJson);
        var interactive = payloadDoc.RootElement.GetProperty("interactive");
        Assert.Equal("flow", interactive.GetProperty("type").GetString());
        Assert.Equal(expectedText, interactive.GetProperty("body").GetProperty("text").GetString());
        var parameters = interactive.GetProperty("action").GetProperty("parameters");
        Assert.Equal("Open form", parameters.GetProperty("flow_cta").GetString());
        var rawToken = parameters.GetProperty("flow_token").GetString()!;
        Assert.False(string.IsNullOrWhiteSpace(rawToken));

        await using var scope = root.CreateAsyncScope();
        var sp = scope.ServiceProvider;
        using var _ = sp.GetRequiredService<ITenantScope>().Enter(tenantId);
        var db = sp.GetRequiredService<ApplicationDbContext>();
        var protector = sp.GetRequiredService<IPayloadProtector>();

        var session = await db.Set<WhatsAppFlowSession>().AsNoTracking().SingleAsync(s => s.Id == sessionId, Ct);
        Assert.Equal(expectedCulture, session.Culture);
        Assert.Equal(WhatsAppFlowSessionState.Pending, session.State);
        Assert.NotEqual(rawToken, session.TokenHash);
        Assert.NotNull(session.ProtectedOffer);
        Assert.DoesNotContain(secretOptionText, session.ProtectedOffer!, StringComparison.Ordinal);

        var unprotectedOffer = protector.Unprotect(session.ProtectedOffer!, tenantId);
        Assert.Contains(secretOptionText, unprotectedOffer, StringComparison.Ordinal);
        Assert.ThrowsAny<CryptographicException>(() => protector.Unprotect(session.ProtectedOffer!, Guid.NewGuid()));

        var message = await db.Set<WhatsAppChatMessage>().AsNoTracking().SingleAsync(m => m.Id == messageId, Ct);
        Assert.Equal(WhatsAppChatMessageKind.Form, message.Kind);
        Assert.Equal(sessionId, message.FlowSessionId);
        Assert.Equal(expectedText, message.Text);

        var outbox = await db.OutboxMessages.AsNoTracking().SingleAsync(o => o.Id == message.OutboxMessageId!.Value, Ct);
        Assert.Equal(OutboxPriority.Reply, outbox.Priority);

        foreach (var entry in logs.Entries)
        {
            Assert.DoesNotContain(rawToken, entry, StringComparison.Ordinal);
            Assert.DoesNotContain(secretOptionText, entry, StringComparison.Ordinal);
        }
    }

    private static async Task<WhatsAppFlowSession> ReadSessionAsync(IServiceProvider root, Guid tenantId, Guid sessionId)
    {
        await using var scope = root.CreateAsyncScope();
        using var _ = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(tenantId);
        return await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>()
            .Set<WhatsAppFlowSession>().AsNoTracking().SingleAsync(s => s.Id == sessionId, Ct);
    }

    private static async Task AgeInboundWindowAsync(string adminConnectionString, Guid tenantId, Guid chatId, int hours)
    {
        await using var connection = new NpgsqlConnection(adminConnectionString);
        await connection.OpenAsync(Ct);
        await using var tx = await connection.BeginTransactionAsync(Ct);
        await using (var scope = new NpgsqlCommand("SELECT set_config('app.tenant_id', @tenant, true)", connection, tx))
        {
            scope.Parameters.AddWithValue("tenant", tenantId.ToString("D"));
            await scope.ExecuteScalarAsync(Ct);
        }
        await using (var cmd = new NpgsqlCommand(
            """UPDATE tenant."WhatsAppChats" SET "LastInboundAtUtc" = "LastInboundAtUtc" - @hours * interval '1 hour' WHERE "Id" = @chat""",
            connection, tx))
        {
            cmd.Parameters.AddWithValue("hours", hours);
            cmd.Parameters.AddWithValue("chat", chatId);
            Assert.Equal(1, await cmd.ExecuteNonQueryAsync(Ct));
        }
        await tx.CommitAsync(Ct);
    }

    private static async Task DisconnectChannelAsync(HttpClient client, Guid channelId)
    {
        var numBody = await client.GetFromJsonAsync<JsonElement>($"/api/organization/whatsapp/numbers/{channelId}", Ct);
        var ver = numBody.GetProperty("version").GetUInt32();
        using var del = await client.DeleteAsync($"/api/organization/whatsapp/numbers/{channelId}?version={ver}", Ct);
        Assert.Equal(HttpStatusCode.NoContent, del.StatusCode);
    }

    private static async Task<JsonElement> CheckAsync(HttpClient client, Guid formId)
    {
        using var response = await client.PostAsync($"{FormsRoot}/{formId}/publication-checks", content: null, Ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await ReadJsonAsync(response);
    }

    private static Task<HttpResponseMessage> PostIdempotentAsync(HttpClient client, string url, object body)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, url) { Content = JsonContent.Create(body) };
        request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString("D"));
        return client.SendAsync(request, Ct);
    }

    private static async Task<JsonElement> ReadJsonAsync(HttpResponseMessage response)
    {
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Ct));
        return document.RootElement.Clone();
    }

    private static async Task ReceiveAndDrainAsync(WebApplicationFactory<Program> host, HttpClient anonymous, string phoneNumberId,
        string fromPhone, string text)
    {
        await WhatsAppAttentionJourney.ReceiveAsync(host, anonymous, phoneNumberId, fromPhone, text, Ct);
        await DrainOutboxAsync(host.Services);
    }

    internal static async Task DrainOutboxAsync(IServiceProvider services, Func<bool>? until = null)
    {
        while (until?.Invoke() != true)
        {
            await using var scope = services.CreateAsyncScope();
            var senders = scope.ServiceProvider
                .GetServices<ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging.IChannelSender>()
                .ToArray();
            var processor = scope.ServiceProvider
                .GetRequiredService<ArquitecturaBaseMultitenant.Infrastructure.Messaging.OutboxDeliveryProcessor>();
            if (await processor.ProcessOnceAsync(senders, Ct) == 0) break;
        }
    }

    private static Task RunWorkerIterationAsync(IServiceProvider services) =>
        FormPublicationsTests.RunWorkerIterationAsync(services);

    private static async Task<bool> IsRlsForcedAsync(string adminConnectionString)
    {
        await using var connection = new NpgsqlConnection(adminConnectionString);
        await connection.OpenAsync(Ct);
        await using var command = new NpgsqlCommand("""
            SELECT c.relrowsecurity AND c.relforcerowsecurity
            FROM pg_class c
            JOIN pg_namespace n ON n.oid = c.relnamespace
            WHERE n.nspname = 'tenant' AND c.relname = 'WhatsAppFlowSessions'
            """, connection);
        return (bool)(await command.ExecuteScalarAsync(Ct))!;
    }

    internal sealed class PublishingFakeFlowClient : IWhatsAppFlowClient
    {
        private static int _nextId = 990_000;
        private readonly Dictionary<string, string> _hashes = new(StringComparer.Ordinal);

        public Task<WhatsAppFlowAccountCheckResult> CheckWabaPhonesAsync(string wabaId, string token, CancellationToken ct) =>
            Task.FromResult(new WhatsAppFlowAccountCheckResult(WhatsAppFlowHttpOutcome.Success));

        public Task<WhatsAppFlowCreateResult> CreateAsync(string wabaId, string token, string flowName, CancellationToken ct)
        {
            var id = Interlocked.Increment(ref _nextId).ToString(CultureInfo.InvariantCulture);
            return Task.FromResult(new WhatsAppFlowCreateResult(WhatsAppFlowHttpOutcome.Success, id));
        }

        public Task<WhatsAppFlowUploadResult> UploadFlowJsonAsync(string metaFlowId, string token, byte[] flowJsonUtf8, CancellationToken ct)
        {
            _hashes[metaFlowId] = Convert.ToHexStringLower(SHA256.HashData(flowJsonUtf8));
            return Task.FromResult(new WhatsAppFlowUploadResult(WhatsAppFlowHttpOutcome.Success, []));
        }

        public Task<WhatsAppFlowPublishResult> PublishAsync(string metaFlowId, string token, CancellationToken ct) =>
            Task.FromResult(new WhatsAppFlowPublishResult(WhatsAppFlowHttpOutcome.Success, []));

        public Task<WhatsAppFlowVerifyResult> VerifyAsync(string wabaId, string metaFlowId, string token, CancellationToken ct) =>
            Task.FromResult(new WhatsAppFlowVerifyResult(
                WhatsAppFlowHttpOutcome.Success,
                WhatsAppFlowRemoteStatus.Published,
                AssetSha256: _hashes[metaFlowId]));

        public Task<WhatsAppFlowPreviewResult> GetPreviewAsync(string metaFlowId, string token, CancellationToken ct) =>
            Task.FromResult(new WhatsAppFlowPreviewResult(WhatsAppFlowHttpOutcome.Uncertain));

        public Task<WhatsAppFlowDeprecationOutcome> DeprecateAsync(string wabaId, string metaFlowId, string flowName, string token,
            CancellationToken ct) => Task.FromResult(WhatsAppFlowDeprecationOutcome.Uncertain);

        public Task<WhatsAppFlowDeprecationCheck> CheckDeprecationAsync(string wabaId, string metaFlowId, string flowName, string token,
            CancellationToken ct) => Task.FromResult(WhatsAppFlowDeprecationCheck.Uncertain);
    }

    internal sealed class CapturingCloudHandler : HttpMessageHandler
    {
        private readonly System.Collections.Concurrent.ConcurrentQueue<string> _payloads = new();

        public int OfferCount => _payloads.Count(body => body.Contains("\"flow_token\"", StringComparison.Ordinal)
            || body.Contains("location_request_message", StringComparison.Ordinal) || body.Contains("flow-location-skip:", StringComparison.Ordinal));

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (request.Content is not null)
            {
                _payloads.Enqueue(await request.Content.ReadAsStringAsync(cancellationToken));
            }
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("{\"messages\":[{\"id\":\"wamid.fake." + Guid.NewGuid().ToString("N") + "\"}]}"),
            };
        }

        public async Task<string> WaitForFlowPayloadAsync(CancellationToken ct) => (await WaitForFlowPayloadsAsync(1, ct))[0];

        public async Task<IReadOnlyList<string>> WaitForFlowPayloadsAsync(int count, CancellationToken ct)
        {
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
            deadline.CancelAfter(TimeSpan.FromSeconds(15));
            while (true)
            {
                var flows = _payloads.Where(body => body.Contains("\"flow_token\"", StringComparison.Ordinal)).ToArray();
                if (flows.Length >= count) return flows;
                await Task.Delay(50, deadline.Token);
            }
        }
    }

    private sealed class NoTenant : ITenantContext
    {
        public Guid? TenantId => null;
        public TenantKind? TenantKind => null;
        public Guid RequiredTenantId => throw new InvalidOperationException("No tenant.");
    }
}
