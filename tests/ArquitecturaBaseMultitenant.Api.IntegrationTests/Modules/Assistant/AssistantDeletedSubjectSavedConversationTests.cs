using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.TestFeatures.AssistantTurns;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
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
            session.Path + $"/conversations/{conversation.Id:D}/messages", AssistantTurnTestSession.Body(conversation), Guid.NewGuid());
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
}
