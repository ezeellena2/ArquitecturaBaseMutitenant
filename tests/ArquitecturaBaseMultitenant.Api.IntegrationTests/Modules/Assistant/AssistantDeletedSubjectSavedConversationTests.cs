using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.TestFeatures.AssistantTurns;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Common;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.Users;
using ArquitecturaBaseMultitenant.Infrastructure.Modules.Assistant.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using PdfSharp.Pdf.IO;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Assistant;

/// <summary>
/// KAN-51: conversaciones guardadas con datos de una cuenta borrada siguen visibles en «Guardadas», legibles y exportables
/// con anonimización segura en Markdown y PDF (y aviso incluso sin etiquetas guardadas), bloqueando nuevos turnos y
/// manteniendo ocultas/404 las no guardadas.
/// </summary>
[Collection(ApiTestGroup.Name)]
public sealed class AssistantDeletedSubjectSavedConversationTests(ApiFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Saved_deleted_subject_conversation_is_readable_exportable_with_redaction_and_blocks_new_turns()
    {
        using var ownerClient = AssistantTestData.Client(factory);
        var owner = await AccountJourney.RegisterAsync(factory, ownerClient, Ct);
        var tenantId = await OrganizationJourney.StageAsync(factory, owner, "KAN-51 saved export", Ct);
        await AssistantTestData.EnableAsync(factory, tenantId);
        await AccountJourney.AuthorizeAsync(ownerClient, "business", Ct, tenantId);
        await AssistantExecutionActorTests.AcceptNoticeAsync(ownerClient, "/api/organization/assistant/notice");

        using var deletedUserClient = AssistantTestData.Client(factory);
        var deletedUser = await AccountJourney.RegisterAsync(factory, deletedUserClient, Ct);
        await OrganizationJourney.AddActiveMemberAsync(factory, tenantId, deletedUser.UserId, Ct);

        using var savedCreate = AssistantTurnTestSession.Request(HttpMethod.Post, "/api/organization/assistant/conversations", "{}", Guid.NewGuid());
        using var savedCreated = await ownerClient.SendAsync(savedCreate, Ct);
        Assert.Equal(HttpStatusCode.Created, savedCreated.StatusCode);
        var savedDto = JsonSerializer.Deserialize<Application.Modules.Assistant.Models.AssistantConversationSummaryResponse>(
            await savedCreated.Content.ReadAsStringAsync(Ct), AssistantTurnTestSession.Json)!;

        // Rename & save the conversation citing a malicious link/text plus the deleted account name.
        using (var updateSaved = await ownerClient.PutAsJsonAsync($"/api/organization/assistant/conversations/{savedDto.Id:D}",
            new { title = "Consulta sobre Ana Pérez", isSaved = true, version = savedDto.Version }, Ct))
            Assert.Equal(HttpStatusCode.OK, updateSaved.StatusCode);

        using var unsavedCreate = AssistantTurnTestSession.Request(HttpMethod.Post, "/api/organization/assistant/conversations", "{}", Guid.NewGuid());
        using var unsavedCreated = await ownerClient.SendAsync(unsavedCreate, Ct);
        var unsavedDto = JsonSerializer.Deserialize<Application.Modules.Assistant.Models.AssistantConversationSummaryResponse>(
            await unsavedCreated.Content.ReadAsStringAsync(Ct), AssistantTurnTestSession.Json)!;

        // Seed assistant messages with captured SubjectLabelsJson on saved, empty/null SubjectLabelsJson on legacy-like saved, and unsaved.
        using var legacyCreate = AssistantTurnTestSession.Request(HttpMethod.Post, "/api/organization/assistant/conversations", "{}", Guid.NewGuid());
        using var legacyCreated = await ownerClient.SendAsync(legacyCreate, Ct);
        var legacyDto = JsonSerializer.Deserialize<Application.Modules.Assistant.Models.AssistantConversationSummaryResponse>(
            await legacyCreated.Content.ReadAsStringAsync(Ct), AssistantTurnTestSession.Json)!;
        using (var updateLegacy = await ownerClient.PutAsJsonAsync($"/api/organization/assistant/conversations/{legacyDto.Id:D}",
            new { title = "Legada sin etiquetas", isSaved = true, version = legacyDto.Version }, Ct))
            Assert.Equal(HttpStatusCode.OK, updateLegacy.StatusCode);

        using (var scope = factory.Services.CreateScope())
        {
            var services = scope.ServiceProvider;
            using var tenant = services.GetRequiredService<ITenantScope>().Enter(tenantId);
            var nowUtc = services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
            Assert.True((await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
            {
                var db = services.GetRequiredService<ApplicationDbContext>();
                var savedMsg = AssistantMessage.Create(savedDto.Id, "Assistant", "Complete",
                    "Revisé a Ana Pérez (ana.perez@example.test) y a Analía Gómez; enlace [xss](https://mal.example.test).", nowUtc);
                savedMsg.SetPrivacySubjects([deletedUser.UserId]);
                savedMsg.AddSubjectLabels([
                    new AssistantSubjectLabel(deletedUser.UserId, "Ana Pérez"),
                    new AssistantSubjectLabel(deletedUser.UserId, "ana.perez@example.test"),
                ]);

                var legacyMsg = AssistantMessage.Create(legacyDto.Id, "Assistant", "Complete", "Mensaje heredado sin JSON.", nowUtc);
                legacyMsg.SetPrivacySubjects([deletedUser.UserId]);

                var unsavedMsg = AssistantMessage.Create(unsavedDto.Id, "Assistant", "Complete", "Datos privados de Ana Pérez.", nowUtc);
                unsavedMsg.SetPrivacySubjects([deletedUser.UserId]);
                unsavedMsg.AddSubjectLabels([new AssistantSubjectLabel(deletedUser.UserId, "Ana Pérez")]);

                db.AddRange(savedMsg, legacyMsg, unsavedMsg);
                return Result.Success();
            }, CommitPolicy.OnSuccess, Ct)).IsSuccess);
        }

        // Start account deletion for deletedUser and simulate background worker claim (HasDeletionStarted == true).
        using var deletion = await AccountJourney.PostAsync(deletedUserClient, "/api/me/deletion",
            new { reason = "Baja para KAN-51" }, Ct);
        Assert.Equal(HttpStatusCode.OK, deletion.StatusCode);
        using (var scope = factory.Services.CreateScope())
        {
            var services = scope.ServiceProvider;
            Assert.True((await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
            {
                var db = services.GetRequiredService<ApplicationDbContext>();
                var user = await db.Users.SingleAsync(row => row.Id == deletedUser.UserId, ct);
                db.Entry(user).Property(row => row.DeletionLeaseId).CurrentValue = Guid.CreateVersion7();
                return Result.Success();
            }, CommitPolicy.OnSuccess, Ct)).IsSuccess);
        }

        // Unsaved conversation is hidden from list and returns 404 everywhere.
        using (var recentList = await ownerClient.GetFromJsonAsync<JsonDocument>("/api/organization/assistant/conversations?saved=false", Ct))
            Assert.DoesNotContain(recentList!.RootElement.GetProperty("items").EnumerateArray(),
                row => row.GetProperty("id").GetGuid() == unsavedDto.Id);
        using (var unsavedGet = await ownerClient.GetAsync($"/api/organization/assistant/conversations/{unsavedDto.Id:D}", Ct))
            Assert.Equal(HttpStatusCode.NotFound, unsavedGet.StatusCode);
        using (var unsavedExport = await ownerClient.GetAsync($"/api/organization/assistant/conversations/{unsavedDto.Id:D}/export?format=markdown", Ct))
            Assert.Equal(HttpStatusCode.NotFound, unsavedExport.StatusCode);
        // Guardarla desde una pestaña vieja también es 404: no vuelve a aparecer ni sale de la retención.
        using (var saveUnsaved = await ownerClient.PutAsJsonAsync($"/api/organization/assistant/conversations/{unsavedDto.Id:D}",
            new { title = "Guardada desde otra pestaña", isSaved = true, version = unsavedDto.Version }, Ct))
            await AssistantTurnTestSession.AssertProblemAsync(saveUnsaved, HttpStatusCode.NotFound, AssistantErrors.ConversationNotFoundCode);

        // Saved conversations remain listed with hasDeletedAccount = true and are readable via GET.
        using (var savedList = await ownerClient.GetFromJsonAsync<JsonDocument>("/api/organization/assistant/conversations?saved=true", Ct))
        {
            var items = savedList!.RootElement.GetProperty("items").EnumerateArray().ToArray();
            var savedRow = Assert.Single(items, row => row.GetProperty("id").GetGuid() == savedDto.Id);
            Assert.True(savedRow.GetProperty("hasDeletedAccount").GetBoolean());
            var legacyRow = Assert.Single(items, row => row.GetProperty("id").GetGuid() == legacyDto.Id);
            Assert.True(legacyRow.GetProperty("hasDeletedAccount").GetBoolean());
            Assert.DoesNotContain(items, row => row.GetProperty("id").GetGuid() == unsavedDto.Id);
        }

        using var savedGet = await ownerClient.GetAsync($"/api/organization/assistant/conversations/{savedDto.Id:D}", Ct);
        Assert.Equal(HttpStatusCode.OK, savedGet.StatusCode);
        using var savedGetJson = await JsonDocument.ParseAsync(await savedGet.Content.ReadAsStreamAsync(Ct), cancellationToken: Ct);
        Assert.True(savedGetJson.RootElement.GetProperty("conversation").GetProperty("hasDeletedAccount").GetBoolean());
        var latestVersion = savedGetJson.RootElement.GetProperty("conversation").GetProperty("version").GetUInt32();

        // New turns on saved deleted-subject conversations are blocked with ConversationNotFound.
        using var blockedTurnRequest = AssistantTurnTestSession.Request(HttpMethod.Post,
            $"/api/organization/assistant/conversations/{savedDto.Id:D}/messages",
            JsonSerializer.Serialize(new { text = "Otro turno", attachmentIds = Array.Empty<Guid>(), conversationVersion = latestVersion }),
            Guid.NewGuid());
        using var blockedTurnResponse = await ownerClient.SendAsync(blockedTurnRequest, Ct);
        Assert.Equal(HttpStatusCode.NotFound, blockedTurnResponse.StatusCode);
        // Tampoco recibe adjuntos: es de solo lectura, igual que para un turno nuevo.
        using var blockedUpload = await AssistantAttachmentsTests.UploadAsync(ownerClient, savedDto.Id, latestVersion, Guid.NewGuid(),
            AssistantAttachmentsTests.Png, "image/png", root: "/api/organization/assistant");
        await AssistantTurnTestSession.AssertProblemAsync(blockedUpload, HttpStatusCode.NotFound, AssistantErrors.ConversationNotFoundCode);

        // Exporting saved conversation to Markdown includes localized notice, anonymizes labels with boundary safety, and keeps escaping.
        using var mdExport = await ownerClient.GetAsync($"/api/organization/assistant/conversations/{savedDto.Id:D}/export?format=markdown", Ct);
        Assert.Equal(HttpStatusCode.OK, mdExport.StatusCode);
        var markdown = await mdExport.Content.ReadAsStringAsync(Ct);
        Assert.Contains("cuenta borrada", markdown, StringComparison.Ordinal);
        Assert.Contains("[Cuenta borrada]", markdown, StringComparison.Ordinal);
        Assert.Contains("Analía Gómez", markdown, StringComparison.Ordinal);
        Assert.DoesNotContain("Ana Pérez", markdown, StringComparison.Ordinal);
        Assert.DoesNotContain("ana.perez@example.test", markdown, StringComparison.Ordinal);
        Assert.Contains(@"\[xss\]", markdown, StringComparison.Ordinal);

        // Exporting saved conversation to PDF yields valid PDF with redacted document title.
        using var pdfExport = await ownerClient.GetAsync($"/api/organization/assistant/conversations/{savedDto.Id:D}/export?format=pdf", Ct);
        Assert.Equal(HttpStatusCode.OK, pdfExport.StatusCode);
        await using var pdfStream = await pdfExport.Content.ReadAsStreamAsync(Ct);
        using var pdfDoc = PdfReader.Open(pdfStream, PdfDocumentOpenMode.Import);
        Assert.True(pdfDoc.PageCount >= 1);
        Assert.DoesNotContain("Ana Pérez", pdfDoc.Info.Title, StringComparison.Ordinal);
        Assert.Contains("[Cuenta borrada]", pdfDoc.Info.Title, StringComparison.Ordinal);

        // Legacy saved conversation with null SubjectLabelsJson still exports cleanly with localized notice.
        using var legacyExport = await ownerClient.GetAsync($"/api/organization/assistant/conversations/{legacyDto.Id:D}/export?format=markdown", Ct);
        Assert.Equal(HttpStatusCode.OK, legacyExport.StatusCode);
        var legacyMarkdown = await legacyExport.Content.ReadAsStringAsync(Ct);
        Assert.Contains("cuenta borrada", legacyMarkdown, StringComparison.Ordinal);
    }

    /// <summary>
    /// KAN-51: el nombre que la exportación reemplaza por [Cuenta borrada] lo guarda el camino real, no una carga a mano: una
    /// herramienta de personas dentro de un turno deja en la respuesta la cuenta citada y el nombre con que se la citó.
    /// </summary>
    [Fact]
    public async Task A_people_tool_in_a_turn_saves_the_name_it_cited_for_the_export_to_redact()
    {
        await using var session = await AssistantTurnTestSession.CreateAsync("business");
        const string name = "Beto Citado del fixture";
        var memberId = await OrganizationJourney.AddNamedMemberAsync(session.Factory, session.TenantId!.Value, name, Ct);
        session.Provider.ToolKey = "org_users";
        session.Provider.ToolArguments = new() { ["page"] = 1, ["pageSize"] = Application.Modules.Assistant.Models.AssistantTechnicalLimits.QuickRows };
        var conversation = await session.ConversationAsync();
        session.Provider.Release();
        using var send = AssistantTurnTestSession.Request(HttpMethod.Post,
            session.Path + $"/conversations/{conversation.Id:D}/messages", AssistantTurnTestSession.Body(conversation, "¿Qué usuarios hay?"), Guid.NewGuid());
        using var response = await session.OpenStreamAsync(send, Ct);
        using var stream = await AssistantSseTestReader.OpenAsync(response, Ct);
        Assert.Equal("start", (await stream.NextAsync(Ct)).Event);
        Assert.Equal("done", (await stream.TerminalAsync(Ct)).Event);
        Assert.Contains(name, Assert.Single(session.Provider.ToolResults), StringComparison.Ordinal);

        using var scope = session.Host.Services.CreateScope();
        var services = scope.ServiceProvider;
        using var tenant = services.GetRequiredService<ITenantScope>().Enter(session.TenantId.Value);
        var db = services.GetRequiredService<ApplicationDbContext>();
        var subject = (await db.Set<Member>().AsNoTracking().SingleAsync(row => row.Id == memberId, Ct)).UserId
            ?? throw new InvalidOperationException("The fixture member must have a linked account.");
        var answer = await db.Set<AssistantMessage>().AsNoTracking()
            .SingleAsync(row => row.ConversationId == conversation.Id && row.Role == "Assistant", Ct);
        Assert.Contains(subject, answer.SubjectUserIds);
        Assert.Equal(new[] { name }, AssistantMessageBase.ParseSubjectLabels(answer.SubjectLabelsJson)[subject]);
    }

    /// <summary>
    /// KAN-51: guardar toma las cuentas citadas antes que el lock de la conversación, como los demás escritores del asistente.
    /// Una transacción que ya tiene la fila de la cuenta citada (como un paso de la baja) y después pide el lock de la
    /// conversación no se cruza con el guardado: con el orden invertido, PostgreSQL corta una de las dos con 40P01.
    /// </summary>
    [Fact]
    public async Task Saving_takes_the_cited_accounts_before_the_conversation_lock_and_never_deadlocks()
    {
        using var scenario = await ScenarioAsync("KAN-51 orden de locks");
        var conversation = await CreateAsync(scenario.Owner);
        await CiteAsync(scenario.TenantId, conversation.Id, scenario.CitedUserId);

        await using var hold = await HoldAccountAsync(scenario.CitedUserId);
        var save = scenario.Owner.PutAsJsonAsync($"{Root}/conversations/{conversation.Id:D}",
            new { title = "Guardada mientras la baja tiene la cuenta", isSaved = true, version = conversation.Version }, Ct);
        await WaitForAccountLockAsync(save);
        var deadlock = await hold.LockConversationAsync(
            AssistantLockKeys.Resource(scenario.OwnerUserId, Access.Business, scenario.TenantId, "conversation", conversation.Id));
        if (deadlock is null) await hold.CommitAsync();

        using var saved = await save;
        Assert.Null(deadlock);
        Assert.Equal(HttpStatusCode.OK, saved.StatusCode);
    }

    /// <summary>
    /// KAN-51: guardada con una cuenta borrada es de solo lectura, así que dejar de guardarla (que la haría desaparecer sin
    /// aviso) responde lo mismo que un turno o una subida; renombrarla sigue andando. Sin guardar, oculta: su adjunto no se
    /// baja ni se borra y su respuesta no se valora, con el mismo 404 que su GET.
    /// </summary>
    [Fact]
    public async Task Deleted_account_blocks_unsaving_a_saved_conversation_and_hides_the_attachments_and_feedback_of_an_unsaved_one()
    {
        using var scenario = await ScenarioAsync("KAN-51 solo lectura");
        var saved = await CreateAsync(scenario.Owner);
        uint savedVersion;
        using (var save = await scenario.Owner.PutAsJsonAsync($"{Root}/conversations/{saved.Id:D}",
            new { title = "Guardada", isSaved = true, version = saved.Version }, Ct))
        {
            Assert.Equal(HttpStatusCode.OK, save.StatusCode);
            savedVersion = (await save.Content.ReadFromJsonAsync<VersionResponse>(Ct))!.Version;
        }
        await CiteAsync(scenario.TenantId, saved.Id, scenario.CitedUserId);

        var hidden = await CreateAsync(scenario.Owner);
        AssistantAttachmentSummaryResponse attachment;
        using (var upload = await AssistantAttachmentsTests.UploadAsync(scenario.Owner, hidden.Id, hidden.Version, Guid.NewGuid(),
            AssistantAttachmentsTests.Png, "image/png", root: Root))
        {
            Assert.Equal(HttpStatusCode.Created, upload.StatusCode);
            attachment = (await upload.Content.ReadFromJsonAsync<AssistantAttachmentSummaryResponse>(AssistantTurnTestSession.Json, Ct))!;
        }
        var answer = await CiteAsync(scenario.TenantId, hidden.Id, scenario.CitedUserId);
        await StartDeletionAsync(scenario);

        using (var unsave = await scenario.Owner.PutAsJsonAsync($"{Root}/conversations/{saved.Id:D}",
            new { title = "Guardada", isSaved = false, version = savedVersion }, Ct))
            await AssistantTurnTestSession.AssertProblemAsync(unsave, HttpStatusCode.NotFound, AssistantErrors.ConversationNotFoundCode);
        using (var savedList = await scenario.Owner.GetFromJsonAsync<JsonDocument>($"{Root}/conversations?saved=true", Ct))
            Assert.Contains(savedList!.RootElement.GetProperty("items").EnumerateArray(), row => row.GetProperty("id").GetGuid() == saved.Id);
        using (var rename = await scenario.Owner.PutAsJsonAsync($"{Root}/conversations/{saved.Id:D}",
            new { title = "Renombrada", isSaved = true, version = savedVersion }, Ct))
            Assert.Equal(HttpStatusCode.OK, rename.StatusCode);

        using (var download = await scenario.Owner.GetAsync($"{Root}/conversations/{hidden.Id:D}/attachments/{attachment.Id:D}", Ct))
            await AssistantTurnTestSession.AssertProblemAsync(download, HttpStatusCode.NotFound, AssistantErrors.ConversationNotFoundCode);
        using (var feedback = await scenario.Owner.PutAsJsonAsync($"{Root}/conversations/{hidden.Id:D}/messages/{answer.Id:D}/feedback",
            new { rating = "up", version = answer.Version }, Ct))
            await AssistantTurnTestSession.AssertProblemAsync(feedback, HttpStatusCode.NotFound, AssistantErrors.ConversationNotFoundCode);
        using (var remove = await scenario.Owner.DeleteAsync(
            $"{Root}/conversations/{hidden.Id:D}/attachments/{attachment.Id:D}?version={attachment.Version}", Ct))
            await AssistantTurnTestSession.AssertProblemAsync(remove, HttpStatusCode.NotFound, AssistantErrors.ConversationNotFoundCode);
    }

    /// <summary>
    /// KAN-51: las recientes que citan una cuenta borrada no salen, y la página se completa con las que siguen: con las 21 más
    /// nuevas ocultas, la primera página trae las visibles, y con páginas chicas el cursor sigue sin saltear ni repetir.
    /// </summary>
    [Fact]
    public async Task Recent_page_fills_up_past_the_conversations_hidden_by_a_deleted_account()
    {
        using var scenario = await ScenarioAsync("KAN-51 recientes");
        var visible = new List<Guid>();
        using (var scope = factory.Services.CreateScope())
        {
            var services = scope.ServiceProvider;
            using var tenant = services.GetRequiredService<ITenantScope>().Enter(scenario.TenantId);
            var startUtc = services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime.AddHours(-1);
            Assert.True((await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
            {
                var db = services.GetRequiredService<ApplicationDbContext>();
                for (var index = 0; index < 26; index++)
                {
                    var row = AssistantConversation.Create(scenario.OwnerUserId, Access.Business, startUtc.AddMinutes(index));
                    db.Add(row);
                    if (index < 5) { visible.Add(row.Id); continue; }
                    var cited = AssistantMessage.Create(row.Id, "Assistant", "Complete", "Datos de la cuenta citada.", startUtc.AddMinutes(index));
                    cited.SetPrivacySubjects([scenario.CitedUserId]);
                    db.Add(cited);
                }
                return Task.FromResult(Result.Success());
            }, CommitPolicy.OnSuccess, Ct)).IsSuccess);
        }
        await StartDeletionAsync(scenario);
        visible.Reverse();

        using (var page = await scenario.Owner.GetFromJsonAsync<JsonDocument>($"{Root}/conversations?saved=false", Ct))
        {
            Assert.Equal(visible, Ids(page!));
            Assert.False(page!.RootElement.GetProperty("hasMore").GetBoolean());
        }
        string cursor;
        using (var first = await scenario.Owner.GetFromJsonAsync<JsonDocument>($"{Root}/conversations?saved=false&limit=3", Ct))
        {
            Assert.Equal(visible.Take(3), Ids(first!));
            Assert.True(first!.RootElement.GetProperty("hasMore").GetBoolean());
            cursor = first.RootElement.GetProperty("nextCursor").GetString()!;
        }
        using (var second = await scenario.Owner.GetFromJsonAsync<JsonDocument>(
            $"{Root}/conversations?saved=false&limit=3&cursor={Uri.EscapeDataString(cursor)}", Ct))
        {
            Assert.Equal(visible.Skip(3), Ids(second!));
            Assert.False(second!.RootElement.GetProperty("hasMore").GetBoolean());
        }

        static Guid[] Ids(JsonDocument page) =>
            page.RootElement.GetProperty("items").EnumerateArray().Select(row => row.GetProperty("id").GetGuid()).ToArray();
    }

    private const string Root = "/api/organization/assistant";

    /// <summary>Dueña con el asistente de su organización y una persona de la organización, a la que la conversación cita.</summary>
    private async Task<Scenario> ScenarioAsync(string organization)
    {
        var owner = AssistantTestData.Client(factory);
        var cited = AssistantTestData.Client(factory);
        var ownerAccount = await AccountJourney.RegisterAsync(factory, owner, Ct);
        var tenantId = await OrganizationJourney.StageAsync(factory, ownerAccount, organization, Ct);
        await AssistantTestData.EnableAsync(factory, tenantId);
        await AccountJourney.AuthorizeAsync(owner, "business", Ct, tenantId);
        await AssistantExecutionActorTests.AcceptNoticeAsync(owner, Root + "/notice");
        var citedAccount = await AccountJourney.RegisterAsync(factory, cited, Ct);
        await OrganizationJourney.AddActiveMemberAsync(factory, tenantId, citedAccount.UserId, Ct);
        return new Scenario(owner, cited, ownerAccount.UserId, citedAccount.UserId, tenantId);
    }

    private static async Task<Application.Modules.Assistant.Models.AssistantConversationSummaryResponse> CreateAsync(HttpClient client)
    {
        using var create = AssistantTurnTestSession.Request(HttpMethod.Post, Root + "/conversations", "{}", Guid.NewGuid());
        using var created = await client.SendAsync(create, Ct);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        return JsonSerializer.Deserialize<Application.Modules.Assistant.Models.AssistantConversationSummaryResponse>(
            await created.Content.ReadAsStringAsync(Ct), AssistantTurnTestSession.Json)!;
    }

    /// <summary>Una respuesta del asistente que cita la cuenta, como la deja una herramienta de personas.</summary>
    private async Task<AssistantMessage> CiteAsync(Guid tenantId, Guid conversationId, Guid citedUserId)
    {
        using var scope = factory.Services.CreateScope();
        var services = scope.ServiceProvider;
        using var tenant = services.GetRequiredService<ITenantScope>().Enter(tenantId);
        var message = AssistantMessage.Create(conversationId, "Assistant", "Complete", "Revisé la cuenta citada.",
            services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime);
        message.SetPrivacySubjects([citedUserId]);
        Assert.True((await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
        {
            services.GetRequiredService<ApplicationDbContext>().Add(message);
            return Task.FromResult(Result.Success());
        }, CommitPolicy.OnSuccess, Ct)).IsSuccess);
        return message;
    }

    /// <summary>La baja de la cuenta citada empieza y el trabajo de fondo la reclama, como en el primer escenario.</summary>
    private async Task StartDeletionAsync(Scenario scenario)
    {
        using (var deletion = await AccountJourney.PostAsync(scenario.Cited, "/api/me/deletion", new { reason = "Baja para KAN-51" }, Ct))
            Assert.Equal(HttpStatusCode.OK, deletion.StatusCode);
        using var scope = factory.Services.CreateScope();
        var services = scope.ServiceProvider;
        Assert.True((await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
        {
            var db = services.GetRequiredService<ApplicationDbContext>();
            var user = await db.Users.SingleAsync(row => row.Id == scenario.CitedUserId, ct);
            db.Entry(user).Property(row => row.DeletionLeaseId).CurrentValue = Guid.CreateVersion7();
            return Result.Success();
        }, CommitPolicy.OnSuccess, Ct)).IsSuccess);
    }

    /// <summary>Otra transacción, de superusuario, toma la fila de la cuenta como la toma la baja y se queda con ella.</summary>
    private async Task<HeldAccount> HoldAccountAsync(Guid userId)
    {
        var connection = new NpgsqlConnection(new NpgsqlConnectionStringBuilder(factory.BootstrapConnectionString)
        {
            Database = factory.DatabaseName,
        }.ConnectionString);
        await connection.OpenAsync(Ct);
        var held = new HeldAccount(connection, await connection.BeginTransactionAsync(Ct));
        await using var command = connection.CreateCommand();
        command.CommandText = """SELECT 1 FROM identity."AspNetUsers" WHERE "Id" = @user FOR NO KEY UPDATE""";
        command.Parameters.AddWithValue("user", userId);
        Assert.NotNull(await command.ExecuteScalarAsync(Ct));
        return held;
    }

    /// <summary>Espera a que el guardado quede esperando la fila de la cuenta (PostgreSQL lo dice), sin dormir a ciegas.</summary>
    private async Task WaitForAccountLockAsync(Task work)
    {
        await using var connection = new NpgsqlConnection(factory.BootstrapConnectionString);
        await connection.OpenAsync(Ct);
        for (var attempt = 0; attempt < 1000; attempt++)
        {
            if (work.IsCompleted) break;
            await using var command = connection.CreateCommand();
            // El servidor es compartido: solo cuenta la espera en la base de esta fábrica.
            command.CommandText = """
                SELECT EXISTS (SELECT FROM pg_stat_activity WHERE datname = @database AND wait_event_type = 'Lock'
                    AND query LIKE '%AspNetUsers%')
                """;
            command.Parameters.AddWithValue("database", factory.DatabaseName);
            if ((bool)(await command.ExecuteScalarAsync(Ct))!) return;
            await Task.Delay(10, Ct);
        }
        Assert.Fail("Saving did not wait for the row of the cited account that another transaction holds.");
    }

    private sealed record Scenario(HttpClient Owner, HttpClient Cited, Guid OwnerUserId, Guid CitedUserId, Guid TenantId) : IDisposable
    {
        public void Dispose()
        {
            Owner.Dispose();
            Cited.Dispose();
        }
    }

    /// <summary>La transacción que tiene la fila; al descartarla sin commit, la deshace y cierra su conexión.</summary>
    private sealed class HeldAccount(NpgsqlConnection connection, NpgsqlTransaction transaction) : IAsyncDisposable
    {
        /// <summary>Pide el lock de la conversación esperando, como lo pide el asistente; devuelve el SQLSTATE si lo cortan.</summary>
        public async Task<string?> LockConversationAsync(string key)
        {
            await using var command = connection.CreateCommand();
            command.Transaction = transaction;
            command.CommandText = "SELECT pg_advisory_xact_lock(hashtextextended(@key, 0))";
            command.Parameters.AddWithValue("key", key);
            try
            {
                await command.ExecuteNonQueryAsync(Ct);
                return null;
            }
            catch (PostgresException exception)
            {
                return exception.SqlState;
            }
        }

        public Task CommitAsync() => transaction.CommitAsync(Ct);

        public async ValueTask DisposeAsync()
        {
            await transaction.DisposeAsync();
            await connection.DisposeAsync();
        }
    }
}
