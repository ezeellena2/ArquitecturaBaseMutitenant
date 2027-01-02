using System.Net;
using System.Net.Http.Json;
using System.Resources;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Forms;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.TestFeatures.AssistantTurns;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Capabilities;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Capabilities;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Application.Services.Roles;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Domain.Auditing;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Features;
using ArquitecturaBaseMultitenant.Domain.Files;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.Users;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Assistant;

/// <summary>
/// E1a · A4: el contexto de pantalla en los tres accesos (IA-01, IA-02, IA-05, IA-13), validación 400 del tipo de registro,
/// fuentes «Ver…» con verificación viva de permisos, exportación con pantalla, invitación cancelada, fin de membresía
/// y migración aditiva con guarda de pérdida de datos.
/// </summary>
[Collection(ApiTestGroup.Name)]
public sealed partial class AssistantContextTests
{
    private const string PreviousMigration = "20261227200849_MembershipPeriodIndex";
    private const string CurrentMigration = "20261227215321_AssistantMessageContext";
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>
    /// IA-01 + IA-02: con rol propio relee el estado vigente en el servidor y arma «Ver rol» con su ruta; con un rol ajeno,
    /// uno inexistente o el permiso retirado entre preguntar y contestar, entrega el mismo «Ya no puedo ver eso.» sin revelar
    /// cuál fue, y al retirar el permiso el historial omite <c>path</c> en la fuente. La exportación indica la pantalla.
    /// </summary>
    [Fact]
    public async Task Context_rereads_own_record_and_gives_identical_unavailable_outcome_for_foreign_missing_and_unpermitted_records()
    {
        await using var session = await AssistantTurnTestSession.CreateAsync("business",
            configure: builder => builder.UseSetting("Assistant:Context:WritesEnabled", "true"));
        session.Provider.Release();

        // Dos organizaciones: el rol propio en la organización activa y un rol ajeno en otra organización.
        var ownRoleId = await CreateRoleAsync(session.Host.Services, session.TenantId!.Value, "Vendedores vigente",
            [Permissions.Users.Read]);
        using var otherClient = AssistantTurnTestSession.NewClient(session.Host);
        var otherAccount = await AccountJourney.RegisterAsync(session.Host, otherClient, Ct);
        var otherTenantId = await OrganizationJourney.StageAsync(session.Host, otherAccount, "Organización ajena A4", Ct);
        var foreignRoleId = await CreateRoleAsync(session.Host.Services, otherTenantId, "Rol secreto ajeno",
            [Permissions.Users.Read]);

        // Un miembro con assistant.use + roles.read para probar rol propio, ajeno, inexistente y permiso quitado.
        using var memberClient = AssistantTurnTestSession.NewClient(session.Host);
        var memberAccount = await AccountJourney.RegisterAsync(session.Host, memberClient, Ct);
        var memberId = await OrganizationJourney.AddActiveMemberAsync(session.Host, session.TenantId.Value, memberAccount.UserId, Ct);
        var useRoleId = await CreateRoleAsync(session.Host.Services, session.TenantId.Value, "Solo Asistente",
            [Permissions.Assistant.Use]);
        var readRoleId = await CreateRoleAsync(session.Host.Services, session.TenantId.Value, "Lector de roles",
            [Permissions.Roles.Read]);
        await AssignRoleAsync(session.Host.Services, session.TenantId.Value, memberId, useRoleId);
        await AssignRoleAsync(session.Host.Services, session.TenantId.Value, memberId, readRoleId);
        await AccountJourney.AuthorizeAsync(memberClient, "business", Ct, session.TenantId.Value);
        await AssistantExecutionActorTests.AcceptNoticeAsync(memberClient, session.Path + "/notice");

        // 1. Rol propio: relee el nombre vigente y deja fuente «Ver rol» con path.
        var ownConversation = await CreateConversationAsync(memberClient, session.Path);
        var ownDone = await SendWithContextAsync(memberClient, session.Path, ownConversation, "Consulta sobre este rol",
            new { screen = "business.roles.detail", record = new { type = "role", id = ownRoleId.ToString("D") }, filtered = true });
        Assert.Equal("done", ownDone.Event);
        var ownPayload = DequeueLast(session.Provider.PreloadedScreenContexts);
        Assert.Contains("Vendedores vigente", ownPayload, StringComparison.Ordinal);
        Assert.Contains("\"filtered\":true", ownPayload, StringComparison.Ordinal);
        Assert.DoesNotContain("Rol secreto ajeno", ownPayload, StringComparison.Ordinal);

        var historyWithPerm = await memberClient.GetFromJsonAsync<AssistantConversationResponse>(
            session.Path + $"/conversations/{ownConversation.Id:D}", AssistantTurnTestSession.Json, Ct);
        Assert.NotNull(historyWithPerm);
        var userMsg = historyWithPerm.Messages.Items.Single(m => m.Role == AssistantMessageRole.User);
        Assert.Equal("business.roles.detail", userMsg.Context?.Screen);
        Assert.Equal(ownRoleId.ToString("D"), userMsg.Context?.Record?.Id);
        var replyMsg = historyWithPerm.Messages.Items.Single(m => m.Role == AssistantMessageRole.Assistant);
        var source = Assert.Single(replyMsg.Sources!);
        Assert.Equal("business.roles.detail", source.Screen);
        Assert.Equal($"/org/roles/{ownRoleId:D}", source.Path);

        // La exportación propia nombra la pantalla desde donde se preguntó.
        using var exportResponse = await memberClient.GetAsync(
            session.Path + $"/conversations/{ownConversation.Id:D}/export?format=markdown", Ct);
        Assert.Equal(HttpStatusCode.OK, exportResponse.StatusCode);
        var markdown = await exportResponse.Content.ReadAsStringAsync(Ct);
        Assert.Contains("Desde Rol", markdown, StringComparison.Ordinal);

        // 2. Rol de otra organización.
        var foreignConversation = await CreateConversationAsync(memberClient, session.Path);
        Assert.Equal("done", (await SendWithContextAsync(memberClient, session.Path, foreignConversation, "Rol ajeno",
            new { screen = "business.roles.detail", record = new { type = "role", id = foreignRoleId.ToString("D") } })).Event);
        var foreignPayload = DequeueLast(session.Provider.PreloadedScreenContexts);

        // 3. Rol inexistente.
        var missingConversation = await CreateConversationAsync(memberClient, session.Path);
        Assert.Equal("done", (await SendWithContextAsync(memberClient, session.Path, missingConversation, "Rol inexistente",
            new { screen = "business.roles.detail", record = new { type = "role", id = Guid.NewGuid().ToString("D") } })).Event);
        var missingPayload = DequeueLast(session.Provider.PreloadedScreenContexts);

        // 4. IA-02: permiso roles.read retirado; además la fuente guardada en la conversación anterior pierde `path`.
        await RemoveRoleAssignmentAsync(session.Host.Services, session.TenantId.Value, memberId, readRoleId);

        var historyWithoutPerm = await memberClient.GetFromJsonAsync<AssistantConversationResponse>(
            session.Path + $"/conversations/{ownConversation.Id:D}", AssistantTurnTestSession.Json, Ct);
        Assert.NotNull(historyWithoutPerm);
        var replyAfterRevoke = historyWithoutPerm.Messages.Items.Single(m => m.Role == AssistantMessageRole.Assistant);
        var sourceAfterRevoke = Assert.Single(replyAfterRevoke.Sources!);
        Assert.Equal("business.roles.detail", sourceAfterRevoke.Screen);
        Assert.Null(sourceAfterRevoke.Path);

        var deniedConversation = await CreateConversationAsync(memberClient, session.Path);
        Assert.Equal("done", (await SendWithContextAsync(memberClient, session.Path, deniedConversation, "Sin permiso",
            new { screen = "business.roles.detail", record = new { type = "role", id = ownRoleId.ToString("D") } })).Event);
        var deniedPayload = DequeueLast(session.Provider.PreloadedScreenContexts);

        // Los tres casos devuelven exactamente el mismo resultado «Ya no puedo ver eso.» sin distinguir cuál fue.
        Assert.Contains("\"status\":\"unavailable\"", foreignPayload, StringComparison.Ordinal);
        Assert.Contains("Ya no puedo ver eso.", foreignPayload, StringComparison.Ordinal);
        Assert.Equal(foreignPayload, missingPayload);
        Assert.Equal(foreignPayload, deniedPayload);
        Assert.DoesNotContain("Vendedores vigente", deniedPayload, StringComparison.Ordinal);
        Assert.DoesNotContain("Rol secreto ajeno", foreignPayload, StringComparison.Ordinal);
    }

    /// <summary>
    /// IA-13, desde las respuestas de un formulario. Quien las ve recibe cuál es, con su identificador: la IA contesta sin preguntarlo,
    /// aunque dos se llamen igual. Quien solo aprueba (<c>formapprovals.decide</c>) recibe la pantalla sola, sin error y sin «Ya no puedo
    /// ver eso.», y lo mismo con ese formulario que con uno que no existe.
    /// </summary>
    [Fact]
    public async Task Form_answers_say_which_form_to_who_sees_them_and_only_the_screen_to_who_just_approves()
    {
        await using var session = await AssistantTurnTestSession.CreateAsync("business",
            configure: builder => builder.UseSetting("Assistant:Context:WritesEnabled", "true"));
        session.Provider.Release();
        await EnableFeatureAsync(session.Host.Services, session.TenantId!.Value, "forms");
        var (formId, _, recordIds) = await FormsTestData.SeedPublishedFormAsync(session.Factory, session.TenantId.Value,
            session.Account.UserId, "Remito", "REM", 1, new DateTime(2026, 12, 20, 12, 0, 0, DateTimeKind.Utc));
        object Answers(Guid id) => new { screen = "business.forms.records", record = new { type = "form", id = id.ToString("D") } };

        using var reader = await MemberAsync(session, Permissions.Forms.RecordsRead);
        using var seen = JsonDocument.Parse(await AskFromAsync(session, reader, Answers(formId)));
        var form = seen.RootElement.GetProperty("record");
        Assert.Equal(("loaded", "form", formId), (form.GetProperty("status").GetString(), form.GetProperty("type").GetString(), form.GetProperty("id").GetGuid()));
        Assert.Contains("Remito", form.GetProperty("data").GetRawText(), StringComparison.Ordinal);

        // Una respuesta dice además de qué formulario es.
        using var one = JsonDocument.Parse(await AskFromAsync(session, reader, new
        {
            screen = "business.forms.records.detail",
            record = new { type = "formRecord", id = recordIds[0].ToString("D"), parentId = formId.ToString("D") },
        }));
        var answer = one.RootElement.GetProperty("record");
        Assert.Equal((recordIds[0], formId), (answer.GetProperty("id").GetGuid(), answer.GetProperty("parentId").GetGuid()));

        using var approver = await MemberAsync(session, Permissions.Forms.ApprovalsDecide);
        var existing = await AskFromAsync(session, approver, Answers(formId));
        Assert.Contains("\"screen\":\"business.forms.records\"", existing, StringComparison.Ordinal);
        Assert.DoesNotContain("\"record\"", existing, StringComparison.Ordinal);
        Assert.DoesNotContain("Ya no puedo ver eso", existing, StringComparison.Ordinal);
        Assert.Equal(existing, await AskFromAsync(session, approver, Answers(Guid.NewGuid())));
    }

    [Fact]
    public async Task Record_context_uses_only_the_selected_assistant_until_management_is_revoked()
    {
        await using var session = await AssistantTurnTestSession.CreateAsync("business",
            configure: builder => builder.UseSetting("Assistant:Context:WritesEnabled", "true"));
        session.Provider.Release();
        var services = session.Host.Services;
        var tenant = session.TenantId!.Value;
        await EnableFeatureAsync(services, tenant, "whatsapp");
        var primary = AssistantAgent.CreatePrimary();
        var north = AssistantAgent.CopyFrom(primary, "Taller Norte", null);
        var south = AssistantAgent.CopyFrom(primary, "Taller Sur", null);
        await SeedScreenRowsAsync(session, primary, north, south);

        using var client = AssistantTurnTestSession.NewClient(session.Host);
        var account = await AccountJourney.RegisterAsync(session.Host, client, Ct);
        var member = await OrganizationJourney.AddActiveMemberAsync(session.Host, tenant, account.UserId, Ct);
        var manage = await CreateRoleAsync(services, tenant, "Administración de WhatsApp", [Permissions.WhatsApp.Manage]);
        await AssignRoleAsync(services, tenant, member, await CreateRoleAsync(services, tenant, "Consulta", [Permissions.Assistant.Use]));
        await AssignRoleAsync(services, tenant, member, manage);
        await AccountJourney.AuthorizeAsync(client, "business", Ct, tenant);
        await AssistantExecutionActorTests.AcceptNoticeAsync(client, session.Path + "/notice");

        object Detail(Guid id) => new { screen = "business.whatsapp.assistants.detail", record = new { type = "whatsappAssistant", id } };
        foreach (var current in new[] { north, south })
        {
            using var payload = JsonDocument.Parse(await AskFromAsync(session, client, Detail(current.Id)));
            var record = payload.RootElement.GetProperty("record");
            var data = record.GetProperty("data").GetProperty("data");
            Assert.Equal(current.Id, record.GetProperty("id").GetGuid());
            Assert.Equal(current.Id, data.GetProperty("id").GetGuid());
            Assert.Equal(current.Name, data.GetProperty("name").GetString());
            Assert.Equal(current.IsActive, data.GetProperty("isActive").GetBoolean());
        }
        var missing = await AskFromAsync(session, client, Detail(Guid.NewGuid()));
        await RemoveRoleAssignmentAsync(services, tenant, member, manage);
        var denied = await AskFromAsync(session, client, Detail(south.Id));
        Assert.Equal(missing, denied);
        Assert.DoesNotContain(south.Name, denied, StringComparison.Ordinal);
        Assert.DoesNotContain(south.Id.ToString("D"), denied, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Record_context_reads_a_form_only_with_read_permission_and_checks_the_response_parent()
    {
        await using var session = await AssistantTurnTestSession.CreateAsync("business",
            configure: builder => builder.UseSetting("Assistant:Context:WritesEnabled", "true"));
        session.Provider.Release();
        var tenant = session.TenantId!.Value;
        await EnableFeatureAsync(session.Host.Services, tenant, "forms");
        var nowUtc = session.Host.Services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
        var (id, _, records) = await FormsTestData.SeedPublishedFormAsync(session.Factory, tenant,
            session.Account.UserId, "Remito", "REM", 1, nowUtc);
        var (other, _, _) = await FormsTestData.SeedPublishedFormAsync(session.Factory, tenant,
            session.Account.UserId, "Recibo", "REC", 0, nowUtc);
        using var restricted = await MemberAsync(session, Permissions.Forms.RecordsCreate, Permissions.Forms.RulesManage,
            Permissions.Forms.SuggestionsManage);
        foreach (var screen in new[] { "business.forms.entry", "business.forms.pdf", "business.forms.rules", "business.forms.suggestions" })
        {
            object Form(Guid value) => new { screen, record = new { type = "form", id = value } };
            using var payload = JsonDocument.Parse(await AskFromAsync(session, session.Client, Form(id)));
            var record = payload.RootElement.GetProperty("record");
            Assert.Equal(id, record.GetProperty("id").GetGuid());
            Assert.Contains("Remito", record.GetProperty("data").GetRawText(), StringComparison.Ordinal);
            var hidden = await AskFromAsync(session, restricted, Form(id));
            Assert.Equal(hidden, await AskFromAsync(session, restricted, Form(Guid.NewGuid())));
            Assert.Contains(screen, hidden, StringComparison.Ordinal);
            Assert.DoesNotContain("\"record\"", hidden, StringComparison.Ordinal);
        }

        var mismatch = await AskFromAsync(session, session.Client, new
        {
            screen = "business.forms.records.detail",
            record = new { type = "formRecord", id = records[0], parentId = other },
        });
        Assert.Contains("\"unavailable\"", mismatch, StringComparison.Ordinal);
        Assert.DoesNotContain(records[0].ToString("D"), mismatch, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Record_context_reads_only_metadata_of_the_selected_document()
    {
        await using var session = await AssistantTurnTestSession.CreateAsync("business",
            configure: builder => builder.UseSetting("Assistant:Context:WritesEnabled", "true"));
        session.Provider.Release();
        await EnableFeatureAsync(session.Host.Services, session.TenantId!.Value, "forms");
        var nowUtc = session.Host.Services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
        var file = StoredFile.Create(new StoredFileData(FormDocument.FileUse, Guid.NewGuid().ToString("N"),
            null, "remito.pdf", "application/pdf", 16, new string('A', 64), null, null), nowUtc);
        var document = FormDocument.Receive(file.Id, Guid.NewGuid(), Guid.NewGuid(), FormDocumentInbox.Internal,
            session.Account.UserId, null, nowUtc);
        await SeedScreenRowsAsync(session, file, document);
        foreach (var screen in new[] { "business.forms.documents.detail", "business.forms.documents.build", "business.forms.documents.entry" })
        {
            using var payload = JsonDocument.Parse(await AskFromAsync(session, session.Client,
                new { screen, record = new { type = "formDocument", id = document.Id } }));
            var record = payload.RootElement.GetProperty("record");
            Assert.Equal(document.Id, record.GetProperty("id").GetGuid());
            var item = Assert.Single(record.GetProperty("data").GetProperty("data").GetProperty("items").EnumerateArray());
            Assert.Equal(document.Id, item.GetProperty("id").GetGuid());
            Assert.Equal("remito.pdf", item.GetProperty("fileName").GetString());
            Assert.DoesNotContain(file.Id.ToString("D"), record.GetRawText(), StringComparison.Ordinal);
        }
    }

    private static async Task SeedScreenRowsAsync(AssistantTurnTestSession session, params object[] rows)
    {
        using var scope = session.Host.Services.CreateScope();
        var services = scope.ServiceProvider;
        using var tenant = services.GetRequiredService<ITenantScope>().Enter(session.TenantId!.Value);
        Assert.True((await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
        {
            services.GetRequiredService<ApplicationDbContext>().AddRange(rows);
            return Task.FromResult(Result.Success());
        }, CommitPolicy.OnSuccess, Ct)).IsSuccess);
    }

    /// <summary>«Sin carpeta» no es una carpeta: va la pantalla sola, con el aviso del filtro, y nunca «Ya no puedo ver eso.».</summary>
    [Fact]
    public async Task Forms_outside_any_folder_send_only_the_screen()
    {
        await using var session = await AssistantTurnTestSession.CreateAsync("business",
            configure: builder => builder.UseSetting("Assistant:Context:WritesEnabled", "true"));
        session.Provider.Release();
        await EnableFeatureAsync(session.Host.Services, session.TenantId!.Value, "forms");

        var payload = await AskFromAsync(session, session.Client,
            new { screen = "business.forms.folders", record = new { type = "folder", id = "none" }, filtered = true });

        Assert.Contains("\"screen\":\"business.forms.folders\"", payload, StringComparison.Ordinal);
        Assert.Contains("\"filtered\":true", payload, StringComparison.Ordinal);
        Assert.DoesNotContain("\"record\"", payload, StringComparison.Ordinal);
        Assert.DoesNotContain("Ya no puedo ver eso", payload, StringComparison.Ordinal);
    }

    /// <summary>
    /// Los campos vacíos de cada pregunta no viajan: en un formulario largo se repetían en cada llamada al modelo. Los del propio
    /// formulario quedan, porque «sin dato» también contesta: acá, que no está desactivado.
    /// </summary>
    [Fact]
    public async Task The_questions_of_a_preloaded_form_leave_their_empty_fields_out()
    {
        await using var session = await AssistantTurnTestSession.CreateAsync("business",
            configure: builder => builder.UseSetting("Assistant:Context:WritesEnabled", "true"));
        session.Provider.Release();
        await EnableFeatureAsync(session.Host.Services, session.TenantId!.Value, "forms");
        var (formId, _, _) = await FormsTestData.SeedPublishedFormAsync(session.Factory, session.TenantId.Value,
            session.Account.UserId, "Remito", "REM", 0, new DateTime(2026, 12, 20, 12, 0, 0, DateTimeKind.Utc));

        using var payload = JsonDocument.Parse(await AskFromAsync(session, session.Client,
            new { screen = "business.forms.detail", record = new { type = "form", id = formId.ToString("D") } }));

        var form = payload.RootElement.GetProperty("record").GetProperty("data").GetProperty("data");
        var question = Assert.Single(form.GetProperty("questions").EnumerateArray());
        Assert.Equal("Nombre", question.GetProperty("label").GetString());
        Assert.DoesNotContain(question.EnumerateObject(), field => field.Value.ValueKind == JsonValueKind.Null);
        Assert.Equal(JsonValueKind.Null, form.GetProperty("deactivatedAtUtc").ValueKind);
    }

    /// <summary>
    /// A la IA se le explica qué quieren decir «hay un filtro» y «hay cambios sin guardar» solo si preguntan desde una pantalla: la
    /// consulta siguiente, sin pantalla, ya no lleva esa explicación.
    /// </summary>
    [Fact]
    public async Task The_model_is_told_what_a_filter_and_unsaved_changes_mean_only_when_asked_from_a_screen()
    {
        await using var session = await AssistantTurnTestSession.CreateAsync("business",
            configure: builder => builder.UseSetting("Assistant:Context:WritesEnabled", "true"));
        session.Provider.Release();
        var conversation = await session.ConversationAsync();

        Assert.Equal("done", (await SendWithContextAsync(session.Client, session.Path, conversation, "¿Cuántos roles hay?",
            new { screen = "business.roles", filtered = true, unsaved = true })).Event);
        var fromScreen = DequeueLast(session.Provider.Contexts);
        Assert.Contains("Conté todos, sin tu filtro", fromScreen, StringComparison.Ordinal);
        Assert.Contains("Es lo guardado, sin lo que estás cambiando", fromScreen, StringComparison.Ordinal);

        var history = await session.HistoryAsync(conversation.Id, Ct);
        Assert.Equal("done", (await SendWithContextAsync(session.Client, session.Path, history!.Conversation, "¿Y cuántos usuarios?", null)).Event);
        var without = DequeueLast(session.Provider.Contexts);
        Assert.Contains("¿Cuántos roles hay?", without, StringComparison.Ordinal);
        Assert.DoesNotContain("sin tu filtro", without, StringComparison.Ordinal);
    }

    /// <summary>
    /// Releer la pantalla no deja la respuesta colgada. Si pasa su tiempo, la IA recibe «No pude leerlo ahora.» y contesta igual; si se
    /// rompe, la respuesta se cierra enseguida con su error y la conversación sigue.
    /// </summary>
    [Fact]
    public async Task A_screen_read_that_times_out_is_answered_and_one_that_breaks_closes_at_once()
    {
        var breaks = false;
        await using var session = await AssistantTurnTestSession.CreateAsync("business", configure: builder =>
        {
            builder.UseSetting("Assistant:Context:WritesEnabled", "true");
            builder.ConfigureTestServices(services =>
            {
                services.Remove(services.Single(row => row.ServiceType == typeof(IReadCapabilitySource) && row.ImplementationType == typeof(RoleReadSource)));
                services.AddScoped<RoleReadSource>();
                services.AddScoped<IReadCapabilitySource>(provider => new FailingRoles(provider.GetRequiredService<RoleReadSource>(),
                    provider.GetRequiredService<ApplicationDbContext>(), () => breaks));
            });
        });
        session.Provider.Release();
        var roleId = await CreateRoleAsync(session.Host.Services, session.TenantId!.Value, "Vendedores", [Permissions.Users.Read]);
        var context = new { screen = "business.roles.detail", record = new { type = "role", id = roleId.ToString("D") } };

        var late = await AskFromAsync(session, session.Client, context);
        Assert.Contains("No pude leerlo ahora.", late, StringComparison.Ordinal);
        Assert.DoesNotContain("Ya no puedo ver eso", late, StringComparison.Ordinal);

        breaks = true;
        var conversation = await session.ConversationAsync();
        var broken = await SendWithContextAsync(session.Client, session.Path, conversation, "¿Qué puede hacer?", context);
        Assert.Equal(("error", AssistantErrors.ProviderUnavailableCode), (broken.Event, broken.Data.GetProperty("code").GetString()));
        var history = await session.HistoryAsync(conversation.Id, Ct);
        Assert.Null(history!.ActiveTurnId);
        Assert.Equal("done", (await SendWithContextAsync(session.Client, session.Path, history.Conversation, "¿Y sin la pantalla?", null)).Event);
    }

    /// <summary>
    /// Un tipo de registro que no corresponde a la pantalla devuelve 400 <c>Assistant.Context.Invalid</c>; una pantalla
    /// desconocida o de otro acceso continúa sin referencia y sin mostrarla en el mensaje.
    /// </summary>
    [Fact]
    public async Task Context_validation_rejects_wrong_record_type_and_ignores_unknown_or_foreign_access_screens()
    {
        await using var session = await AssistantTurnTestSession.CreateAsync("business",
            configure: builder => builder.UseSetting("Assistant:Context:WritesEnabled", "true"));
        session.Provider.Release();
        var conversation = await session.ConversationAsync();

        // Tipo de registro equivocado -> 400 Assistant.Context.Invalid
        var wrongBody = JsonSerializer.Serialize(new
        {
            text = "Tipo equivocado",
            attachmentIds = Array.Empty<Guid>(),
            conversationVersion = conversation.Version,
            context = new { screen = "business.roles.detail", record = new { type = "company", id = Guid.NewGuid().ToString("D") } },
        });
        using var wrongRequest = AssistantTurnTestSession.Request(HttpMethod.Post,
            session.Path + $"/conversations/{conversation.Id:D}/messages", wrongBody, Guid.NewGuid());
        using var wrongResponse = await session.Client.SendAsync(wrongRequest, Ct);
        await AssistantTurnTestSession.AssertProblemAsync(wrongResponse, HttpStatusCode.BadRequest, AssistantErrors.ContextInvalidCode);

        // Pantalla desconocida -> contesta sin referencia y el mensaje no la guarda.
        var unknownConv = await session.ConversationAsync();
        Assert.Equal("done", (await SendWithContextAsync(session.Client, session.Path, unknownConv, "Pantalla desconocida",
            new { screen = "business.pantalla.inexistente" })).Event);
        Assert.Empty(session.Provider.PreloadedScreenContexts);
        var unknownHistory = await session.HistoryAsync(unknownConv.Id, Ct);
        Assert.Null(unknownHistory!.Messages.Items.Single(m => m.Role == AssistantMessageRole.User).Context);

        // Pantalla de otro acceso (Plataforma enviada desde Empresa) -> idéntico, sin error y sin referencia.
        var otherAccessConv = await session.ConversationAsync();
        Assert.Equal("done", (await SendWithContextAsync(session.Client, session.Path, otherAccessConv, "Otro acceso",
            new { screen = "platform.organizations", record = new { type = "wrong", id = "123" } })).Event);
        Assert.Empty(session.Provider.PreloadedScreenContexts);
        var otherHistory = await session.HistoryAsync(otherAccessConv.Id, Ct);
        Assert.Null(otherHistory!.Messages.Items.Single(m => m.Role == AssistantMessageRole.User).Context);
    }

    /// <summary>
    /// IA-05: con <c>Assistant:Context:WritesEnabled</c> apagado (por defecto), el estado informa <c>context: false</c> y no
    /// escribe motor 6; encendido informa <c>context: true</c> y sella motor 6, que una copia del motor 5 no ejecuta.
    /// </summary>
    [Fact]
    public async Task Context_writes_switch_controls_state_and_engine_version_six_coexistence()
    {
        // Apagado por defecto: context=false, no guarda ContextJson ni escribe EngineVersion=6.
        await using (var off = await AssistantTurnTestSession.CreateAsync("business", workerEnabled: false))
        {
            using var stateResponse = await off.Client.GetAsync(off.Path, Ct);
            Assert.Equal(HttpStatusCode.OK, stateResponse.StatusCode);
            using var state = JsonDocument.Parse(await stateResponse.Content.ReadAsStringAsync(Ct));
            Assert.False(state.RootElement.GetProperty("context").GetBoolean());

            var conv = await off.ConversationAsync();
            var body = JsonSerializer.Serialize(new
            {
                text = "Con interruptor apagado",
                attachmentIds = Array.Empty<Guid>(),
                conversationVersion = conv.Version,
                context = new { screen = "business.roles" },
            });
            using var send = AssistantTurnTestSession.Request(HttpMethod.Post, off.Path + $"/conversations/{conv.Id:D}/messages", body, Guid.NewGuid());
            using var response = await off.OpenStreamAsync(send, Ct);
            using var stream = await AssistantSseTestReader.OpenAsync(response, Ct);
            var start = await stream.NextAsync(Ct);
            var turnId = start.Data.GetProperty("turnId").GetGuid();

            using var scope = off.Host.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var work = await db.Set<AssistantTurnWork>().AsNoTracking().SingleAsync(row => row.Id == turnId, Ct);
            Assert.True(work.EngineVersion < AssistantTurnWork.ContextEngineVersion);
        }

        // Prendido: context=true y EngineVersion=6.
        await using (var on = await AssistantTurnTestSession.CreateAsync("business", workerEnabled: false,
            configure: builder => builder.UseSetting("Assistant:Context:WritesEnabled", "true")))
        {
            using var stateResponse = await on.Client.GetAsync(on.Path, Ct);
            Assert.Equal(HttpStatusCode.OK, stateResponse.StatusCode);
            using var state = JsonDocument.Parse(await stateResponse.Content.ReadAsStringAsync(Ct));
            Assert.True(state.RootElement.GetProperty("context").GetBoolean());

            var conv = await on.ConversationAsync();
            var body = JsonSerializer.Serialize(new
            {
                text = "Con interruptor prendido",
                attachmentIds = Array.Empty<Guid>(),
                conversationVersion = conv.Version,
                context = new { screen = "business.roles" },
            });
            using var send = AssistantTurnTestSession.Request(HttpMethod.Post, on.Path + $"/conversations/{conv.Id:D}/messages", body, Guid.NewGuid());
            using var response = await on.OpenStreamAsync(send, Ct);
            using var stream = await AssistantSseTestReader.OpenAsync(response, Ct);
            var start = await stream.NextAsync(Ct);
            var turnId = start.Data.GetProperty("turnId").GetGuid();

            using var scope = on.Host.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var work = await db.Set<AssistantTurnWork>().AsNoTracking().SingleAsync(row => row.Id == turnId, Ct);
            Assert.Equal(AssistantTurnWork.ContextEngineVersion, work.EngineVersion);
            // Una copia de motor 5 nunca toma un turno 6 mientras siga vigente su plazo.
            Assert.False(work.EngineVersion <= AssistantTurnWork.HomeAuthoringHandoffEngineVersion);
        }
    }

    /// <summary>Un turno fallido con contexto se cierra limpiamente en los tres accesos (valida el SQL de columnas fijas).</summary>
    [Theory]
    [InlineData("business", "business.roles")]
    [InlineData("consumer", "personal.account")]
    [InlineData("platform", "platform.organizations")]
    public async Task Failed_turn_with_context_closes_cleanly_in_every_access(string access, string screen)
    {
        await using var session = await AssistantTurnTestSession.CreateAsync(access,
            configure: builder => builder.UseSetting("Assistant:Context:WritesEnabled", "true"));
        session.Provider.FailAfterPartial = true;
        session.Provider.Release();

        var conversation = await session.ConversationAsync();
        var terminal = await SendWithContextAsync(session.Client, session.Path, conversation, "Turno que falla con contexto",
            new { screen });
        Assert.Equal("error", terminal.Event);

        var history = await session.HistoryAsync(conversation.Id, Ct);
        Assert.NotNull(history);
        Assert.Null(history.ActiveTurnId);
        Assert.Equal(AssistantMessageStatus.Failed, history.Messages.Items.Single(m => m.Role == AssistantMessageRole.Assistant).Status);
    }

    /// <summary>
    /// Cancelar la invitación de quien no tiene cuenta (<c>SubjectMemberIds</c>) no toca las conversaciones que la nombran, guardadas o
    /// no: solo la exportación deja de nombrarla. Fin de membresía (<c>AssistantMembershipEndParticipant</c>): borra las conversaciones
    /// de Empresa de quien deja la organización.
    /// </summary>
    [Fact]
    public async Task Revoked_invitation_keeps_both_conversations_out_of_the_export_and_membership_end_removes_member_chats()
    {
        await using var session = await AssistantTurnTestSession.CreateAsync("business", workerEnabled: false);
        var tenantId = session.TenantId!.Value;

        // 1. Invitación pendiente sin cuenta (Member.UserId == null).
        const string invitedEmail = "invitada.a4@example.test";
        var (invitationId, invitedMemberId) = await CreatePendingInvitationAsync(session.Client, session.Host.Services, tenantId, invitedEmail);

        var unsavedConv = await session.ConversationAsync();
        var savedConv = await session.ConversationAsync();
        using (var save = await session.Client.PutAsJsonAsync(session.Path + $"/conversations/{savedConv.Id:D}",
            new { title = $"Invitación de {invitedEmail}", isSaved = true, version = savedConv.Version }, Ct))
            Assert.Equal(HttpStatusCode.OK, save.StatusCode);

        // Sembramos respuestas que citan a la invitada por MemberId + etiqueta de correo.
        using (var scope = session.Host.Services.CreateScope())
        {
            var services = scope.ServiceProvider;
            using var tenant = services.GetRequiredService<ITenantScope>().Enter(tenantId);
            var nowUtc = services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
            Assert.True((await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
            {
                var db = services.GetRequiredService<ApplicationDbContext>();
                var unsavedMsg = AssistantMessage.Create(unsavedConv.Id, "Assistant", "Complete", $"Pendiente: {invitedEmail}.", nowUtc);
                unsavedMsg.SetPrivacySubjects([]);
                unsavedMsg.SetSubjectMembers([invitedMemberId]);
                unsavedMsg.AddSubjectLabels([new AssistantSubjectLabel(invitedMemberId, invitedEmail)]);

                var savedMsg = AssistantMessage.Create(savedConv.Id, "Assistant", "Complete", $"Invitada: {invitedEmail}.", nowUtc);
                savedMsg.SetPrivacySubjects([]);
                savedMsg.SetSubjectMembers([invitedMemberId]);
                savedMsg.AddSubjectLabels([new AssistantSubjectLabel(invitedMemberId, invitedEmail)]);

                db.AddRange(unsavedMsg, savedMsg);
                return Task.FromResult(Result.Success());
            }, CommitPolicy.OnSuccess, Ct)).IsSuccess);
        }

        // Revocamos la invitación: el miembro huérfano sin cuenta pasa a Removed.
        using (var revoke = await session.Client.DeleteAsync($"/api/users/invitations/{invitationId:D}", Ct))
            Assert.Equal(HttpStatusCode.NoContent, revoke.StatusCode);

        // Cancelar no es una baja: las dos se siguen leyendo, sin el aviso de una cuenta borrada.
        using (var recentList = await session.Client.GetFromJsonAsync<JsonDocument>(session.Path + "/conversations?saved=false", Ct))
            Assert.Contains(recentList!.RootElement.GetProperty("items").EnumerateArray(),
                row => row.GetProperty("id").GetGuid() == unsavedConv.Id);
        foreach (var conversation in new[] { unsavedConv, savedConv })
        {
            Assert.False((await session.HistoryAsync(conversation.Id, Ct))!.Conversation.HasDeletedAccount);
            using var exportResponse = await session.Client.GetAsync(session.Path + $"/conversations/{conversation.Id:D}/export?format=markdown", Ct);
            Assert.Equal(HttpStatusCode.OK, exportResponse.StatusCode);
            var markdown = await exportResponse.Content.ReadAsStringAsync(Ct);
            Assert.Contains("[Persona invitada]", markdown, StringComparison.Ordinal);
            Assert.DoesNotContain("[Cuenta borrada]", markdown, StringComparison.Ordinal);
            Assert.DoesNotContain(invitedEmail, markdown, StringComparison.Ordinal);
        }

        // 2. Fin de membresía: un miembro con conversaciones de Empresa deja la organización -> sus chats se borran.
        using var leavingClient = AssistantTurnTestSession.NewClient(session.Host);
        var leavingAccount = await AccountJourney.RegisterAsync(session.Host, leavingClient, Ct);
        var leavingMemberId = await OrganizationJourney.AddActiveMemberAsync(session.Host, tenantId, leavingAccount.UserId, Ct);
        var useRoleId = await CreateRoleAsync(session.Host.Services, tenantId, "Uso asistente saliente", [Permissions.Assistant.Use]);
        await AssignRoleAsync(session.Host.Services, tenantId, leavingMemberId, useRoleId);
        await AccountJourney.AuthorizeAsync(leavingClient, "business", Ct, tenantId);
        await AssistantExecutionActorTests.AcceptNoticeAsync(leavingClient, session.Path + "/notice");
        var leavingConv = await CreateConversationAsync(leavingClient, session.Path);

        // El dueño quita al miembro de la organización.
        using (var memberRead = await session.Client.GetAsync($"/api/users/{leavingMemberId:D}", Ct))
        {
            Assert.Equal(HttpStatusCode.OK, memberRead.StatusCode);
            using var memberDoc = JsonDocument.Parse(await memberRead.Content.ReadAsStringAsync(Ct));
            var memberVersion = memberDoc.RootElement.GetProperty("version").GetUInt32();
            using var remove = await session.Client.DeleteAsync($"/api/users/{leavingMemberId:D}?version={memberVersion}", Ct);
            Assert.Equal(HttpStatusCode.NoContent, remove.StatusCode);
        }

        using (var verifyScope = session.Host.Services.CreateScope())
        {
            var services = verifyScope.ServiceProvider;
            using var tenant = services.GetRequiredService<ITenantScope>().Enter(tenantId);
            var remaining = await services.GetRequiredService<IAssistantConversationRepository>()
                .ListByOwnerAsync(leavingAccount.UserId, Access.Business, Ct);
            Assert.Empty(remaining);
            Assert.DoesNotContain(remaining, row => row.Id == leavingConv.Id);
        }
    }

    /// <summary>
    /// La migración suma las 4 columnas nulas con <c>lock_timeout</c>, vuelve atrás sin datos y se niega antes de tocar el
    /// esquema si perdería <c>ContextJson</c> o <c>SubjectMemberIds</c> (incluso bajo RLS forzada en <c>tenant.AssistantMessages</c>).
    /// </summary>
    [Fact]
    public async Task Migration_goes_down_cleanly_without_data_and_refuses_to_lose_context_or_member_subjects()
    {
        await using var isolated = ApiFactory.ForSchemaMigration();
        await isolated.InitializeAsync();
        await using var db = Admin(isolated);
        var migrator = db.GetService<IMigrator>();

        // 1. Sin datos: baja y vuelve a subir limpiamente.
        Assert.Equal(4L, await ColumnsAsync(isolated));
        await migrator.MigrateAsync(PreviousMigration, Ct);
        Assert.Equal(0L, await ColumnsAsync(isolated));
        Assert.True(await RlsForcedAsync(isolated));
        await migrator.MigrateAsync(CurrentMigration, Ct);
        Assert.Equal(4L, await ColumnsAsync(isolated));
        Assert.False(db.Database.HasPendingModelChanges());

        // La aplicación de hoy necesita el esquema de hoy para registrar la cuenta.
        await migrator.MigrateAsync(cancellationToken: Ct);

        // 2. Con ContextJson o SubjectMemberIds en tenant.AssistantMessages (bajo RLS forzada): Down se niega sin romper RLS.
        using var client = AssistantTestData.Client(isolated);
        var owner = await AccountJourney.RegisterAsync(isolated, client, Ct);
        var tenantId = await AssistantTestData.ActiveTenantAsync(client);
        var conv = await AssistantTestData.ConversationAsync(isolated, tenantId, owner.UserId, Access.Consumer);
        var nowUtc = new DateTime(2026, 12, 27, 1, 30, 0, DateTimeKind.Utc);
        var msg = AssistantMessage.Create(conv.Id, "User", "Complete", "Hola", nowUtc);
        msg.SetContext("""{"screen":"personal.account"}""");
        msg.SetSubjectMembers([Guid.NewGuid()]);
        using (var scope = isolated.Services.CreateScope())
        {
            var services = scope.ServiceProvider;
            using var tenant = services.GetRequiredService<ITenantScope>().Enter(tenantId);
            Assert.True((await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
            {
                services.GetRequiredService<ApplicationDbContext>().Add(msg);
                return Task.FromResult(Result.Success());
            }, CommitPolicy.OnSuccess, Ct)).IsSuccess);
        }

        var refused = await Assert.ThrowsAsync<PostgresException>(() => migrator.MigrateAsync(PreviousMigration, Ct));
        Assert.Equal(PostgresErrorCodes.RaiseException, refused.SqlState);
        Assert.Equal("Saved message context or member subjects cannot be represented by the previous schema.", refused.MessageText);
        Assert.Equal(4L, await ColumnsAsync(isolated));
        Assert.True(await RlsForcedAsync(isolated));
    }

    private static async Task<AssistantConversationSummaryResponse> CreateConversationAsync(HttpClient client, string path)
    {
        using var request = AssistantTurnTestSession.Request(HttpMethod.Post, path + "/conversations", "{}", Guid.NewGuid());
        using var response = await client.SendAsync(request, Ct);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<AssistantConversationSummaryResponse>(AssistantTurnTestSession.Json, Ct))!;
    }

    /// <summary>Pregunta desde esa pantalla en una conversación nueva y devuelve lo que la IA recibió de ella.</summary>
    private static async Task<string> AskFromAsync(AssistantTurnTestSession session, HttpClient client, object context)
    {
        var answered = await SendWithContextAsync(client, session.Path, await CreateConversationAsync(client, session.Path), "¿Qué hay acá?", context);
        Assert.True(answered.Event == "done", answered.Data.ToString());
        return DequeueLast(session.Provider.PreloadedScreenContexts);
    }

    /// <summary>Alguien de la organización que usa el Asistente y tiene, además, esos permisos.</summary>
    private static async Task<HttpClient> MemberAsync(AssistantTurnTestSession session, params string[] permissions)
    {
        var client = AssistantTurnTestSession.NewClient(session.Host);
        var account = await AccountJourney.RegisterAsync(session.Host, client, Ct);
        var tenantId = session.TenantId!.Value;
        var memberId = await OrganizationJourney.AddActiveMemberAsync(session.Host, tenantId, account.UserId, Ct);
        await AssignRoleAsync(session.Host.Services, tenantId, memberId, await CreateRoleAsync(session.Host.Services, tenantId,
            "Rol " + Guid.NewGuid().ToString("N")[..8], [Permissions.Assistant.Use, .. permissions]));
        await AccountJourney.AuthorizeAsync(client, "business", Ct, tenantId);
        await AssistantExecutionActorTests.AcceptNoticeAsync(client, session.Path + "/notice");
        return client;
    }

    /// <summary>La lectura de roles que no termina: la base la corta o se rompe.</summary>
    private sealed class FailingRoles(RoleReadSource roles, ApplicationDbContext db, Func<bool> breaks) : IReadCapabilitySource
    {
        public ResourceManager Texts => roles.Texts;
        public IReadOnlyList<ReadCapability> Capabilities => roles.Capabilities;

        public async Task<Result<CapabilityData>> ExecuteAsync(ReadCapability capability, CapabilityArguments arguments, CancellationToken ct)
        {
            if (breaks()) throw new InvalidOperationException("The screen read is broken.");
            // El mismo corte de la base que a los cinco segundos, sin esperarlos: deja la transacción del alcance abortada.
            await db.Database.ExecuteSqlAsync($"SET LOCAL statement_timeout = 50", ct);
            await db.Database.ExecuteSqlAsync($"SELECT pg_sleep(2)", ct);
            return await roles.ExecuteAsync(capability, arguments, ct);
        }
    }

    private static async Task<AssistantSseTestReader.Frame> SendWithContextAsync(HttpClient client, string path,
        AssistantConversationSummaryResponse conversation, string text, object? context)
    {
        var body = JsonSerializer.Serialize(new
        {
            text,
            attachmentIds = Array.Empty<Guid>(),
            conversationVersion = conversation.Version,
            context,
        });
        using var request = AssistantTurnTestSession.Request(HttpMethod.Post,
            path + $"/conversations/{conversation.Id:D}/messages", body, Guid.NewGuid());
        using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, Ct).WaitAsync(TimeSpan.FromSeconds(20), Ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var stream = await AssistantSseTestReader.OpenAsync(response, Ct);
        Assert.Equal("start", (await stream.NextAsync(Ct)).Event);
        return await stream.TerminalAsync(Ct);
    }

    private static string DequeueLast(System.Collections.Concurrent.ConcurrentQueue<string> queue)
    {
        string? last = null;
        while (queue.TryDequeue(out var item)) last = item;
        Assert.NotNull(last);
        return last;
    }

    private static async Task<Guid> CreateRoleAsync(IServiceProvider root, Guid tenantId, string name, string[] permissions)
    {
        using var scope = root.CreateScope();
        var services = scope.ServiceProvider;
        using var tenant = services.GetRequiredService<ITenantScope>().Enter(tenantId);
        var role = Role.Create(name, null, RoleScope.Organization, null, permissions).Value;
        Assert.True((await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
        {
            services.GetRequiredService<ApplicationDbContext>().Add(role);
            return Task.FromResult(Result.Success());
        }, CommitPolicy.OnSuccess, Ct)).IsSuccess);
        return role.Id;
    }

    private static async Task AssignRoleAsync(IServiceProvider root, Guid tenantId, Guid memberId, Guid roleId)
    {
        using var scope = root.CreateScope();
        var services = scope.ServiceProvider;
        using var tenant = services.GetRequiredService<ITenantScope>().Enter(tenantId);
        var assignment = RoleAssignment.Assign(memberId, roleId, RoleScope.Organization, null, null).Value;
        Assert.True((await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
        {
            services.GetRequiredService<ApplicationDbContext>().Add(assignment);
            return Task.FromResult(Result.Success());
        }, CommitPolicy.OnSuccess, Ct)).IsSuccess);
    }

    private static async Task RemoveRoleAssignmentAsync(IServiceProvider root, Guid tenantId, Guid memberId, Guid roleId)
    {
        using var scope = root.CreateScope();
        var services = scope.ServiceProvider;
        using var tenant = services.GetRequiredService<ITenantScope>().Enter(tenantId);
        Assert.True((await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
        {
            var db = services.GetRequiredService<ApplicationDbContext>();
            var rows = await db.RoleAssignments.Where(row => row.MemberId == memberId && row.RoleId == roleId).ToArrayAsync(ct);
            db.RemoveRange(rows);
            return Result.Success();
        }, CommitPolicy.OnSuccess, Ct)).IsSuccess);
    }

    private static async Task EnableFeatureAsync(IServiceProvider root, Guid tenantId, string featureKey)
    {
        using var scope = root.CreateScope();
        var services = scope.ServiceProvider;
        Assert.True((await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
        {
            var db = services.GetRequiredService<ApplicationDbContext>();
            if (!await db.Set<TenantFeature>().AnyAsync(row => row.TenantId == tenantId && row.FeatureKey == featureKey && row.Enabled, ct))
            {
                services.GetRequiredService<ITenantFeatureRepository>().Add(
                    TenantFeature.Create(tenantId, featureKey, true, TenantFeatureSource.Manual, null).Value);
                services.GetRequiredService<ISecurityEventRepository>().Add(SecurityEvent.ForTenantFeatures(
                    AuditActorKind.System, Guid.Empty, tenantId, "A4 context test feature grant",
                    services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime));
            }
            return Result.Success();
        }, CommitPolicy.OnSuccess, Ct)).IsSuccess);
    }

    private static async Task<(Guid InvitationId, Guid MemberId)> CreatePendingInvitationAsync(HttpClient ownerClient,
        IServiceProvider root, Guid tenantId, string email)
    {
        using var request = AssistantTurnTestSession.Request(HttpMethod.Post, "/api/users/invitations",
            JsonSerializer.Serialize(new { email, roleIds = Array.Empty<Guid>(), companies = Array.Empty<object>() }), Guid.NewGuid());
        using var response = await ownerClient.SendAsync(request, Ct);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Ct));
        var invitationId = doc.RootElement.GetProperty("invitationId").GetGuid();

        using var scope = root.CreateScope();
        var services = scope.ServiceProvider;
        using var tenant = services.GetRequiredService<ITenantScope>().Enter(tenantId);
        var db = services.GetRequiredService<ApplicationDbContext>();
        var memberId = await db.Invitations.AsNoTracking().Where(row => row.Id == invitationId)
            .Select(row => row.MemberId).SingleAsync(Ct);
        return (invitationId, memberId);
    }

    private static ApplicationDbContext Admin(ApiFactory isolated)
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseNpgsql(isolated.AdminConnectionString);
        options.UseOpenIddict<Guid>();
        return new ApplicationDbContext(options.Options, new NoTenant());
    }

    private static async Task<long> ColumnsAsync(ApiFactory isolated)
    {
        await using var connection = new NpgsqlConnection(isolated.AdminConnectionString);
        await connection.OpenAsync(Ct);
        await using var command = new NpgsqlCommand("""
            SELECT count(*) FROM information_schema.columns
            WHERE (table_schema, table_name, column_name) IN (('tenant', 'AssistantMessages', 'ContextJson'),
                ('tenant', 'AssistantMessages', 'SubjectMemberIds'),
                ('platform', 'PlatformAssistantMessages', 'ContextJson'),
                ('platform', 'PlatformAssistantMessages', 'SubjectMemberIds'))
            """, connection);
        return (long)(await command.ExecuteScalarAsync(Ct))!;
    }

    private static async Task<bool> RlsForcedAsync(ApiFactory isolated)
    {
        await using var connection = new NpgsqlConnection(isolated.AdminConnectionString);
        await connection.OpenAsync(Ct);
        await using var command = new NpgsqlCommand(
            """SELECT relforcerowsecurity FROM pg_class WHERE oid = 'tenant."AssistantMessages"'::regclass""", connection);
        return (bool)(await command.ExecuteScalarAsync(Ct))!;
    }

    private sealed class NoTenant : ITenantContext
    {
        public Guid? TenantId => null;
        public TenantKind? TenantKind => null;
        public Guid RequiredTenantId => throw new InvalidOperationException("No tenant.");
    }
}
