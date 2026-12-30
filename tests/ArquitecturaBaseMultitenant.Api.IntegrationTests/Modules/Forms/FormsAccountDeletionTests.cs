using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Legal;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Legal;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.Users;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ClosedXML.Excel;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Forms;

/// <summary>
/// E14 (B11, §6.9, §10 y decisión 23): <c>FormsAccountDeletionParticipant</c> exige la transacción y el alcance del llamador, limpia
/// <c>RespondentUserId</c> en <c>FormRecords</c>, las barreras vigentes de la cuenta y sus ajustes del tablero (E15, B9), y conserva las
/// respuestas y todos sus <c>FormRecordValues</c> (incluido <c>ChoiceLabel</c>).
/// </summary>
[Collection(ApiTestGroup.Name)]
public sealed partial class FormsAccountDeletionTests(ApiFactory factory)
{
    private const string FormsRoot = FormsTestData.Forms;
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Forms_deletion_participant_requires_transaction_and_matching_scope_and_clears_respondent_user_preserving_records_and_values()
    {
        var channel = new FormPublicationsTests.FakeFormChannel();
        using var host = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<IStructuredFormChannel>();
            services.AddScoped<IStructuredFormChannel>(_ => channel);
        }));

        // 1. Guarda de transacción y alcance del llamador.
        await using (var guardScope = host.Services.CreateAsyncScope())
        {
            var services = guardScope.ServiceProvider;
            var participant = GetFormsParticipant(services);
            var now = services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
            var expectedTenant = Guid.CreateVersion7();
            var businessCtx = new AccountDeletionContext(Guid.CreateVersion7(), now, expectedTenant, TenantKind.Business);

            await Assert.ThrowsAsync<InvalidOperationException>(() => participant.ExecuteAsync(businessCtx, Ct));

            using (services.GetRequiredService<ITenantScope>().Enter(Guid.CreateVersion7()))
            {
                await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
                {
                    await Assert.ThrowsAsync<InvalidOperationException>(() => participant.ExecuteAsync(businessCtx, ct));
                    await Assert.ThrowsAsync<InvalidOperationException>(() =>
                        participant.ExecuteAsync(new AccountDeletionContext(businessCtx.UserId, now), ct));
                    return Result.Success();
                }, CommitPolicy.OnSuccess, Ct);
            }
        }

        // 2. Preparación de organización, dos miembros respondientes y un formulario publicado.
        var (ownerClient, tenantId, _) = await FormsTestData.BusinessAsync(factory, host, "Baja cuenta Forms");
        using var owner = ownerClient;

        using var leavingClient = FormsTestData.Client(factory);
        var leavingAccount = await AccountJourney.RegisterAsync(factory, leavingClient, Ct);
        var leavingMemberId = await OrganizationJourney.AddActiveMemberAsync(factory, tenantId, leavingAccount.UserId, Ct);

        using var stayingClient = FormsTestData.Client(factory);
        var stayingAccount = await AccountJourney.RegisterAsync(factory, stayingClient, Ct);
        var stayingMemberId = await OrganizationJourney.AddActiveMemberAsync(factory, tenantId, stayingAccount.UserId, Ct);

        await GrantCreateRecordsRoleAsync(host.Services, tenantId, [leavingMemberId, stayingMemberId]);

        Guid formId;
        using (var createReq = new HttpRequestMessage(HttpMethod.Post, FormsRoot)
        {
            Content = JsonContent.Create(new
            {
                name = "Parte diario",
                audience = "Employees",
                submitLabel = "Enviar",
                questions = new object[]
                {
                    new { type = "ShortText", label = "Observación", required = true, maxLength = 80 },
                    new
                    {
                        type = "Choice",
                        label = "Supervisor",
                        required = true,
                        options = new[] { new { label = "Ana Gómez" } },
                    },
                    new { type = "Location", label = "Ubicación", required = false },
                },
            }),
        })
        {
            createReq.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString("D"));
            using var createRes = await owner.SendAsync(createReq, Ct);
            Assert.Equal(HttpStatusCode.Created, createRes.StatusCode);
            using var doc = JsonDocument.Parse(await createRes.Content.ReadAsStringAsync(Ct));
            formId = doc.RootElement.GetProperty("id").GetGuid();
        }

        string hash;
        using (var checkRes = await owner.PostAsync($"{FormsRoot}/{formId}/publication-checks", null, Ct))
        {
            Assert.Equal(HttpStatusCode.OK, checkRes.StatusCode);
            using var checkDoc = JsonDocument.Parse(await checkRes.Content.ReadAsStringAsync(Ct));
            hash = checkDoc.RootElement.GetProperty("contentHash").GetString()!;
        }

        using (var pubReq = new HttpRequestMessage(HttpMethod.Post, $"{FormsRoot}/{formId}/publications")
        {
            Content = JsonContent.Create(new { contentHash = hash }),
        })
        {
            pubReq.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString("D"));
            using var pubRes = await owner.SendAsync(pubReq, Ct);
            Assert.Equal(HttpStatusCode.Accepted, pubRes.StatusCode);
            await FormPublicationsTests.RunPublicationAsync(host.Services, pubRes);
        }

        var detail = await owner.GetFromJsonAsync<JsonElement>($"{FormsRoot}/{formId}", Ct);
        var versionId = detail.GetProperty("activeVersion").GetProperty("id").GetGuid();
        var textFieldId = detail.GetProperty("questions")[0].GetProperty("fieldId").GetGuid();
        var choiceFieldId = detail.GetProperty("questions")[1].GetProperty("fieldId").GetGuid();
        var choiceOptionId = detail.GetProperty("questions")[1].GetProperty("options")[0].GetProperty("choiceId").GetGuid();
        var locationFieldId = detail.GetProperty("questions")[2].GetProperty("fieldId").GetGuid();

        // Capturamos una respuesta del miembro que se da de baja y otra del miembro que permanece, más una barrera vigente y los ajustes
        // del tablero de cada uno.
        Guid leavingRecordId = await CaptureMemberRecordAsync(
            host.Services,
            tenantId,
            formId,
            versionId,
            leavingAccount.UserId,
            textFieldId,
            "Relevamiento de Juan Pérez",
            choiceFieldId,
            choiceOptionId,
            "Ana Gómez",
            locationFieldId);
        Guid stayingRecordId = await CaptureMemberRecordAsync(
            host.Services,
            tenantId,
            formId,
            versionId,
            stayingAccount.UserId,
            textFieldId,
            "Relevamiento de Sofía Ruiz",
            choiceFieldId,
            choiceOptionId,
            "Ana Gómez",
            locationFieldId);

        var nowUtc = host.Services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
        var directory = FormCatalog.CreateMembers("Integrantes sellados", null,
            new FormCatalogFilters(1, [], false, null, null, null));
        var manual = FormCatalog.CreateManual("Personas externas", null, FormCatalogValueType.Text);
        await using (var leaseScope = host.Services.CreateAsyncScope())
        {
            using var enter = leaseScope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(tenantId);
            await leaseScope.ServiceProvider.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
            {
                var db = leaseScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
                var member = await db.Set<Member>().SingleAsync(row => row.Id == leavingMemberId, ct);
                Assert.True(member.Deactivate().IsSuccess);
                db.AddRange(directory, manual);
                var blockId = Guid.NewGuid();
                db.AddRange(
                    FormRecordRowValue.From(blockId, 0, FormRecordValue.ForChoice(stayingRecordId, choiceFieldId,
                        FormQuestionType.Choice, 0, leavingMemberId, "Integrante que se dio de baja", directory.Id)),
                    FormRecordRowValue.From(blockId, 1, FormRecordValue.ForChoice(stayingRecordId, choiceFieldId,
                        FormQuestionType.Choice, 0, stayingMemberId, "Integrante que sigue", directory.Id)),
                    FormRecordRowValue.From(blockId, 2, FormRecordValue.ForChoice(stayingRecordId, choiceFieldId,
                        FormQuestionType.Choice, 0, leavingMemberId, "Opción a mano", manual.Id)));
                db.AddRange(
                    FormWorkLease.Create(leavingAccount.UserId, FormWorkLeaseKind.Export, nowUtc),
                    FormWorkLease.Create(stayingAccount.UserId, FormWorkLeaseKind.Preview, nowUtc));
                db.AddRange(
                    FormDashboardSettings.Create(leavingAccount.UserId, formId, ["received"], new Dictionary<string, string>(), nowUtc).Value,
                    FormDashboardSettings.Create(stayingAccount.UserId, formId, ["respondents"], new Dictionary<string, string>(), nowUtc).Value);
                return Result.Success();
            }, CommitPolicy.OnSuccess, Ct);
        }

        // 3. Ejecutamos la baja de leavingAccount dos veces seguidas (idempotencia) en la organización y en el alcance global.
        for (var repeat = 0; repeat < 2; repeat++)
        {
            await using var delScope = host.Services.CreateAsyncScope();
            var services = delScope.ServiceProvider;
            using (services.GetRequiredService<ITenantScope>().Enter(tenantId))
            {
                var participant = GetFormsParticipant(services);
                await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
                {
                    await participant.ExecuteAsync(
                        new AccountDeletionContext(leavingAccount.UserId, nowUtc, tenantId, TenantKind.Business),
                        ct);
                    return Result.Success();
                }, CommitPolicy.OnSuccess, Ct);
            }

            await using var globalScope = host.Services.CreateAsyncScope();
            var globalServices = globalScope.ServiceProvider;
            await globalServices.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
            {
                await GetFormsParticipant(globalServices).ExecuteAsync(
                    new AccountDeletionContext(leavingAccount.UserId, nowUtc),
                    ct);
                return Result.Success();
            }, CommitPolicy.OnSuccess, Ct);
        }

        // 4. Verificación: RespondentUserId queda en null en la respuesta del miembro dado de baja; FormRecords y FormRecordValues se conservan;
        //    la respuesta, la barrera y los ajustes del tablero del otro miembro quedan intactos.
        await using var verifyScope = host.Services.CreateAsyncScope();
        using var verifyTenant = verifyScope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(tenantId);
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        var leavingRecord = await verifyDb.Set<FormRecord>().AsNoTracking().SingleAsync(r => r.Id == leavingRecordId, Ct);
        Assert.Equal(FormRespondentKind.Member, leavingRecord.RespondentKind);
        Assert.Null(leavingRecord.RespondentUserId);
        Assert.Null(leavingRecord.LocationAccountId);
        Assert.Equal(1, leavingRecord.Number);

        var leavingValues = await verifyDb.Set<FormRecordValue>().AsNoTracking()
            .Where(v => v.RecordId == leavingRecordId)
            .OrderBy(v => v.FieldId)
            .ToArrayAsync(Ct);
        Assert.Equal(2, leavingValues.Length);
        Assert.Contains(leavingValues, v => v.TextValue == "Relevamiento de Juan Pérez");
        Assert.Contains(leavingValues, v => v.ChoiceLabel == "Ana Gómez");

        var stayingRecord = await verifyDb.Set<FormRecord>().AsNoTracking().SingleAsync(r => r.Id == stayingRecordId, Ct);
        Assert.Equal(stayingAccount.UserId, stayingRecord.RespondentUserId);
        Assert.Equal(stayingAccount.UserId, stayingRecord.LocationAccountId);
        Assert.Equal(3, await verifyDb.Set<FormRecordValue>().CountAsync(value => value.RecordId == stayingRecordId
            && value.FieldId == locationFieldId && value.Type == FormQuestionType.Location, Ct));
        var rows = await verifyDb.Set<FormRecordRowValue>().AsNoTracking().Where(row => row.RecordId == stayingRecordId)
            .OrderBy(row => row.RowPosition).ToArrayAsync(Ct);
        Assert.Equal(["", "Integrante que sigue", "Opción a mano"], rows.Select(row => row.ChoiceLabel));
        Assert.Equal(leavingMemberId, rows[0].ChoiceId);

        Assert.False(await verifyDb.Set<FormWorkLease>().AnyAsync(l => l.UserId == leavingAccount.UserId, Ct));
        Assert.True(await verifyDb.Set<FormWorkLease>().AnyAsync(l => l.UserId == stayingAccount.UserId, Ct));

        Assert.False(await verifyDb.Set<FormDashboardSettings>().AnyAsync(s => s.UserId == leavingAccount.UserId, Ct));
        Assert.True(await verifyDb.Set<FormDashboardSettings>().AnyAsync(s => s.UserId == stayingAccount.UserId, Ct));
    }

    [Fact]
    public async Task Deleting_a_verified_customer_erases_only_their_locations_and_blocks_a_capture_started_before_deletion()
    {
        var (ownerClient, tenantId, ownerId) = await FormsTestData.BusinessAsync(factory, "Baja cliente con ubicación");
        using var owner = ownerClient;
        using var customerClient = FormsTestData.Client(factory);
        var customer = await AccountJourney.RegisterAsync(factory, customerClient, Ct);
        var nowUtc = factory.Services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
        var definition = FormDefinition.Create("Visita de cliente", "VIS", FormAudience.Customers, "Enviar",
            [new(null, FormQuestionType.Location, "Ubicación", null, false, null, null, null, null, null, null, [])], []).Value;
        var version = FormVersion.Seal(definition, 1, ownerId, nowUtc).Value;
        var state = FormDefinitionState.Create(definition.Id);
        state.LockPrefix(nowUtc);
        var publication = FormPublication.Create(definition.Id, version.Id, ownerId, nowUtc);
        Assert.True(publication.BeginPreparing().IsSuccess);
        Assert.True(publication.PublishAndActivate(state, nowUtc).IsSuccess);
        await using (var setup = factory.Services.CreateAsyncScope())
        {
            var services = setup.ServiceProvider;
            using var tenant = services.GetRequiredService<ITenantScope>().Enter(tenantId);
            var saved = await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
            {
                services.GetRequiredService<ApplicationDbContext>().AddRange(definition, version, state, publication);
                return Task.FromResult(Result.Success());
            }, CommitPolicy.OnSuccess, Ct);
            Assert.True(saved.IsSuccess);
        }

        var contactId = Guid.NewGuid();
        var otherContactId = Guid.NewGuid();
        var fieldId = version.ReadQuestions()[0].FieldId;
        var capture = new StructuredRecordCapture("whatsapp:" + Guid.NewGuid().ToString("D"), definition.Id, version.Id,
            StructuredRecipient.Contact(contactId), nowUtc,
            [new(fieldId, Location: new StructuredRecordLocation(-34.6m, -58.4m, null))], "es-AR")
        { LocationAccountId = customer.UserId };
        var lateCapture = capture with { SourceKey = "whatsapp:" + Guid.NewGuid().ToString("D") };
        var otherCapture = capture with
        {
            SourceKey = "whatsapp:" + Guid.NewGuid().ToString("D"),
            Respondent = StructuredRecipient.Contact(otherContactId),
            LocationAccountId = null,
        };

        async Task<Result<StructuredRecordReceipt>> CaptureAsync(StructuredRecordCapture input)
        {
            await using var scope = factory.Services.CreateAsyncScope();
            var services = scope.ServiceProvider;
            services.GetRequiredService<ITenantAccessInitializer>().SetFromAccess(tenantId, TenantKind.Business);
            return await services.GetRequiredService<IStructuredRecordSink>().CaptureAsync(input, Ct);
        }

        var captured = await CaptureAsync(capture);
        var other = await CaptureAsync(otherCapture);
        Assert.True(captured.IsSuccess, captured.Error.Code);
        Assert.True(other.IsSuccess, other.Error.Code);
        var workflow = await AddLocationWorkflowAsync(tenantId, definition.Id, captured.Value.RecordId, other.Value.RecordId,
            ownerId, customer.UserId, nowUtc);

        await using (var account = factory.Services.CreateAsyncScope())
        {
            var services = account.ServiceProvider;
            var uow = services.GetRequiredService<IUnitOfWork>();
            var requested = await uow.ExecuteInTransactionAsync(async ct =>
            {
                var result = await services.GetRequiredService<IUserRepository>()
                    .RequestDeletionAsync(customer.UserId, "Fixture de privacidad", nowUtc, 30, ct);
                if (result.IsFailure) return result;
                var db = services.GetRequiredService<ApplicationDbContext>();
                var identity = await db.Users.SingleAsync(row => row.Id == customer.UserId, ct);
                db.Entry(identity).Property(row => row.DeletionScheduledForUtc).CurrentValue = nowUtc.AddDays(-30);
                return Result.Success();
            }, CommitPolicy.OnSuccess, Ct);
            Assert.True(requested.IsSuccess);
        }

        // La baja entera: la cuenta nunca fue miembro de esta organización, que aparece por la ubicación que dejó al responder.
        await DueDeletions.RunAsync(factory.Services, Ct);

        await using var verify = factory.Services.CreateAsyncScope();
        var verification = verify.ServiceProvider;
        Assert.Equal(UserStatus.Deleted, (await verification.GetRequiredService<IUserRepository>().GetByIdAsync(customer.UserId, Ct))!.Status);
        using var enter = verification.GetRequiredService<ITenantScope>().Enter(tenantId);
        var late = await CaptureAsync(lateCapture);
        Assert.Equal(FormRecordErrors.NotAllowed.Code, late.Error.Code);

        var stored = verification.GetRequiredService<ApplicationDbContext>();
        var record = await stored.Set<FormRecord>().AsNoTracking().SingleAsync(row => row.Id == captured.Value.RecordId, Ct);
        Assert.Equal(contactId, record.RespondentContactId);
        Assert.Null(record.RespondentUserId);
        Assert.Null(record.LocationAccountId);
        Assert.False(await stored.Set<FormRecord>().AnyAsync(row => row.SourceKey == lateCapture.SourceKey, Ct));
        Assert.False(await stored.Set<FormRecordValue>().AnyAsync(row => row.RecordId == record.Id && row.FieldId == fieldId, Ct));
        Assert.True(await stored.Set<FormRecordValue>().AnyAsync(row => row.RecordId == other.Value.RecordId && row.FieldId == fieldId, Ct));
        await AssertWorkflowPurgedAsync(verification, workflow, record.Id, customer.UserId);
    }

    [Fact]
    public async Task Sealed_member_choices_keep_their_ids_without_names_after_account_deletion()
    {
        const string leavingName = "Ana Ficticia";
        const string stayingName = "Bruno Ficticio";
        const string leavingDescription = "Turno de Ana Ficticia";
        const string stayingDescription = "Turno de Bruno Ficticio";
        const string anonymousLabel = "Persona sin información";
        var (ownerClient, tenantId, ownerId) = await FormsTestData.BusinessAsync(factory, "Oferta sellada y baja");
        using var owner = ownerClient;
        using var leavingClient = FormsTestData.Client(factory);
        var leaving = await AccountJourney.RegisterAsync(factory, leavingClient, Ct);
        var leavingMemberId = await OrganizationJourney.AddActiveMemberAsync(factory, tenantId, leaving.UserId, Ct);
        var recipient = StructuredRecipient.Member(ownerId);
        var nowUtc = factory.Services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
        var catalog = FormCatalog.CreateMembers("Integrantes", null, new FormCatalogFilters(1, [], false, null, null, null));
        FormVersion version;
        Guid stayingMemberId;
        await using (var seed = factory.Services.CreateAsyncScope())
        {
            var services = seed.ServiceProvider;
            using var tenant = services.GetRequiredService<ITenantScope>().Enter(tenantId);
            var blockAlias = Guid.NewGuid();
            var definition = FormDefinition.Create("Relevamiento", "REL", FormAudience.Employees, "Enviar",
                [
                    new(null, FormQuestionType.Rows, "Tareas", null, false, null, null, null, null, null, null, [])
                        { ClientFieldId = blockAlias, Rows = new(2, 2) },
                    new(null, FormQuestionType.Choice, "Responsable", null, true, null, null, null, null, catalog.Id, null, [])
                        { RowsOf = blockAlias },
                ], []).Value;
            var state = FormDefinitionState.Create(definition.Id);
            state.LockPrefix(nowUtc);
            version = FormVersion.Seal(definition, 1, ownerId, nowUtc).Value;
            var publication = FormPublication.Create(definition.Id, version.Id, ownerId, nowUtc);
            Assert.True(publication.BeginPreparing().IsSuccess);
            Assert.True(publication.PublishAndActivate(state, nowUtc).IsSuccess);
            var db = services.GetRequiredService<ApplicationDbContext>();
            stayingMemberId = await db.Set<Member>().Where(member => member.UserId == ownerId).Select(member => member.Id).SingleAsync(Ct);
            var saved = await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
            {
                db.AddRange(catalog, definition, state, version, publication);
                return Task.FromResult(Result.Success());
            }, CommitPolicy.OnSuccess, Ct);
            Assert.True(saved.IsSuccess);
        }

        var form = FormStructuredVersionBuilder.ToStructuredVersion(version, "REL");
        var blockId = form.Questions[0].FieldId;
        var choiceId = form.Questions[1].FieldId;
        var flow = WhatsAppFlowBuilder.Build(form);
        var offer = JsonSerializer.Serialize(new[]
        {
            new WhatsAppStoredFieldOffer(choiceId,
                [new("o1", catalog.Id, leavingMemberId, leavingName, leavingDescription, null, null),
                 new("o2", catalog.Id, stayingMemberId, stayingName, stayingDescription, null, null)]),
        }, JsonSerializerOptions.Web);
        var fieldKey = WhatsAppFlowBuilder.FieldKey(choiceId);
        var answer = JsonSerializer.Serialize(new Dictionary<string, string> { [fieldKey + "_r1"] = "o1", [fieldKey + "_r2"] = "o2" });
        var recordsUrl = $"{FormsRoot}/{version.DefinitionId}/records";
        var historical = await CaptureAsync($"whatsapp:{Guid.NewGuid():D}");
        await AssertChoicesAsync(historical.RecordId, leavingName, leavingDescription);

        await using (var request = factory.Services.CreateAsyncScope())
        {
            var services = request.ServiceProvider;
            var requested = await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(ct =>
                services.GetRequiredService<IUserRepository>().RequestDeletionAsync(leaving.UserId, "Baja ficticia KAN-478",
                    nowUtc.AddDays(-31), 30, ct), CommitPolicy.OnSuccess, Ct);
            Assert.True(requested.IsSuccess);
        }

        AccountDeletionWork work;
        await using (var claim = factory.Services.CreateAsyncScope())
        {
            var deletions = claim.ServiceProvider.GetRequiredService<IAccountDeletionProcessingService>();
            var claimed = await deletions.ClaimAsync(leaving.UserId, Ct);
            Assert.True(claimed.IsSuccess);
            Assert.NotNull(claimed.Value);
            var planned = await deletions.PlanAsync(claimed.Value, Ct);
            Assert.True(planned.IsSuccess);
            work = planned.Value;
        }

        Assert.Contains(work.Tenants, tenant => tenant.TenantId == tenantId);
        foreach (var tenant in work.Tenants)
        {
            await using var cleanup = factory.Services.CreateAsyncScope();
            Assert.True((await cleanup.ServiceProvider.GetRequiredService<IAccountDeletionProcessingService>()
                .ProcessTenantAsync(work, tenant, Ct)).IsSuccess);
        }

        await AssertChoicesAsync(historical.RecordId, anonymousLabel);
        var duringDeletion = await CaptureAsync($"whatsapp:{Guid.NewGuid():D}");
        await using (var complete = factory.Services.CreateAsyncScope())
        {
            Assert.True((await complete.ServiceProvider.GetRequiredService<IAccountDeletionProcessingService>().CompleteAsync(work, Ct)).IsSuccess);
        }

        var pendingKey = $"whatsapp:{Guid.NewGuid():D}";
        var afterDeletion = await CaptureAsync(pendingKey);
        Assert.Equal(afterDeletion.RecordId, (await CaptureAsync(pendingKey)).RecordId);
        Assert.Equal([1, 2, 3], new[] { historical.Number, duringDeletion.Number, afterDeletion.Number });
        await AssertChoicesAsync(afterDeletion.RecordId, anonymousLabel);
        await AssertChoicesAsync(duringDeletion.RecordId, anonymousLabel);

        await using (var verify = factory.Services.CreateAsyncScope())
        {
            var services = verify.ServiceProvider;
            using var tenant = services.GetRequiredService<ITenantScope>().Enter(tenantId);
            Guid[] recordIds = [historical.RecordId, duringDeletion.RecordId, afterDeletion.RecordId];
            var values = await services.GetRequiredService<ApplicationDbContext>().Set<FormRecordRowValue>().AsNoTracking()
                .Where(row => recordIds.Contains(row.RecordId) && row.ChoiceId == leavingMemberId)
                .Select(row => new { row.ChoiceLabel, row.ChoiceDetail }).ToArrayAsync(Ct);
            Assert.Equal(3, values.Length);
            Assert.All(values, value =>
            {
                Assert.Equal(string.Empty, value.ChoiceLabel);
                Assert.Null(value.ChoiceDetail);
            });
        }

        using var export = await owner.PostAsJsonAsync($"{recordsUrl}/export", new { rowsPer = "item", sort = "number" }, Ct);
        Assert.Equal(HttpStatusCode.OK, export.StatusCode);
        using var workbook = new XLWorkbook(await export.Content.ReadAsStreamAsync(Ct));
        var sheet = Assert.Single(workbook.Worksheets);
        var responsibleColumn = Assert.Single(sheet.Row(1).CellsUsed(), cell => cell.GetString() == "Responsable").Address.ColumnNumber;
        Assert.Equal(7, sheet.LastRowUsed()!.RowNumber());
        var labels = Enumerable.Range(2, 6).Select(row => sheet.Cell(row, responsibleColumn).GetString()).ToArray();
        Assert.Equal([anonymousLabel, stayingName, anonymousLabel, stayingName, anonymousLabel, stayingName], labels);
        Assert.DoesNotContain(sheet.CellsUsed(), cell => cell.GetString().Contains(leavingName, StringComparison.Ordinal));

        async Task<StructuredRecordReceipt> CaptureAsync(string sourceKey)
        {
            var verified = WhatsAppFlowReplyVerifier.Verify(answer, flow.Profile, flow.FieldMapJson, "es-AR", offer);
            Assert.Equal(WhatsAppFlowReplyVerifyOutcome.Verified, verified.Outcome);
            Assert.Equal(leavingName, Assert.Single(Assert.Single(verified.Rows!.Items[0]).Choices!).Label);
            await using var capture = factory.Services.CreateAsyncScope();
            var services = capture.ServiceProvider;
            services.GetRequiredService<ITenantAccessInitializer>().SetFromAccess(tenantId, TenantKind.Business);
            var captured = await services.GetRequiredService<IStructuredRecordSink>().CaptureAsync(
                new StructuredRecordCapture(sourceKey, version.DefinitionId, version.Id, recipient, nowUtc, verified.Values!, "es-AR")
                { Rows = verified.Rows, InvalidFieldIds = verified.InvalidFieldIds }, Ct);
            Assert.True(captured.IsSuccess, captured.IsFailure ? captured.Error.Code : null);
            return captured.Value;
        }

        async Task AssertChoicesAsync(Guid recordId, string expectedLeavingLabel, string? expectedLeavingDescription = null)
        {
            var detail = await owner.GetFromJsonAsync<JsonElement>($"{recordsUrl}/{recordId}", Ct);
            var rows = detail.GetProperty("values").GetProperty(blockId.ToString("D")).GetProperty("rows");
            Assert.Collection(rows.EnumerateArray(),
                row => AssertChoice(row, leavingMemberId, expectedLeavingLabel, expectedLeavingDescription),
                row => AssertChoice(row, stayingMemberId, stayingName, stayingDescription));
        }

        void AssertChoice(JsonElement row, Guid expectedMemberId, string expectedLabel, string? expectedDescription)
        {
            var choice = Assert.Single(row.GetProperty("values").GetProperty(choiceId.ToString("D")).GetProperty("choices").EnumerateArray());
            Assert.Equal(expectedMemberId, choice.GetProperty("id").GetGuid());
            Assert.Equal(expectedLabel, choice.GetProperty("label").GetString());
            Assert.Equal(expectedDescription, choice.GetProperty("detail").GetString());
        }
    }

    /// <summary>
    /// Quien respondió formularios durante años tiene miles de respuestas: su baja las desvincula con las mismas consultas que si tuviera una.
    /// Volver a leerlas de a una no entraría en el plazo del aviso, y la cuenta no se borraría nunca.
    /// </summary>
    [Fact]
    public async Task The_responses_of_a_member_never_multiply_the_queries_of_their_deletion()
    {
        await using var stage = await FormQueryCountStage.OpenAsync(factory, "Baja con muchas respuestas");
        var sql = new QueryCounter();
        using var host = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            services.AddDbContext<ApplicationDbContext>(options => options.AddInterceptors(sql))));
        var members = await stage.MembersAsync(2, "Responde", Ct);
        FormQueryForm? form = null;
        await stage.SaveAsync((db, _, _) =>
        {
            form = FormQueryCountStage.Publish(db, "Parte diario", "PDQ", stage.OwnerId, FormQueryCountStage.TextQuestion());
            FormQueryCountStage.AddRecord(db, form, members[0].UserId, minute: 0);
            for (var minute = 1; minute <= 20; minute++) FormQueryCountStage.AddRecord(db, form, members[1].UserId, minute);
            return Task.CompletedTask;
        }, Ct);

        Assert.Equal(await DeleteAsync(members[0].UserId), await DeleteAsync(members[1].UserId));

        await stage.SaveAsync(async (db, _, ct) =>
        {
            var respondents = await db.Set<FormRecord>().Where(row => row.DefinitionId == form!.Id).Select(row => row.RespondentUserId).ToArrayAsync(ct);
            Assert.Equal(Enumerable.Repeat<Guid?>(null, 21), respondents);
        }, Ct);

        async Task<int> DeleteAsync(Guid userId)
        {
            await using var scope = host.Services.CreateAsyncScope();
            var services = scope.ServiceProvider;
            using var tenant = services.GetRequiredService<ITenantScope>().Enter(stage.TenantId, TenantKind.Business);
            var commands = 0;
            Assert.True((await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
            {
                sql.Target = services.GetRequiredService<ApplicationDbContext>();
                sql.Reset();
                await GetFormsParticipant(services).ExecuteAsync(new AccountDeletionContext(userId, FormQueryCountStage.StartUtc, stage.TenantId,
                    TenantKind.Business), ct);
                commands = sql.Commands;
                return Result.Success();
            }, CommitPolicy.OnSuccess, Ct)).IsSuccess);
            return commands;
        }
    }

    private static IAccountDeletionParticipant GetFormsParticipant(IServiceProvider services) =>
        Assert.Single(services.GetServices<IAccountDeletionParticipant>(),
            candidate => candidate.GetType().Name == "FormsAccountDeletionParticipant");

    private static async Task GrantCreateRecordsRoleAsync(IServiceProvider rootServices, Guid tenantId, Guid[] memberIds)
    {
        await using var scope = rootServices.CreateAsyncScope();
        var services = scope.ServiceProvider;
        using var enter = services.GetRequiredService<ITenantScope>().Enter(tenantId);
        await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
        {
            var role = Role.Create("Respondientes", null, RoleScope.Organization, null, [Permissions.Forms.RecordsCreate]).Value;
            var db = services.GetRequiredService<ApplicationDbContext>();
            db.Add(role);
            foreach (var memberId in memberIds)
            {
                db.Add(RoleAssignment.Assign(memberId, role.Id, role.Scope, null, null).Value);
            }

            return Task.FromResult(Result.Success());
        }, CommitPolicy.OnSuccess, Ct);
    }

    private static async Task<Guid> CaptureMemberRecordAsync(
        IServiceProvider rootServices,
        Guid tenantId,
        Guid definitionId,
        Guid versionId,
        Guid userId,
        Guid textFieldId,
        string textValue,
        Guid choiceFieldId,
        Guid choiceOptionId,
        string choiceLabel,
        Guid locationFieldId)
    {
        await using var scope = rootServices.CreateAsyncScope();
        var services = scope.ServiceProvider;
        services.GetRequiredService<ITenantAccessInitializer>().SetFromAccess(tenantId, TenantKind.Business);
        var nowUtc = services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
        var capture = new StructuredRecordCapture(
            "whatsapp:" + Guid.NewGuid().ToString("D"),
            definitionId,
            versionId,
            StructuredRecipient.Member(userId),
            nowUtc,
            [
                new StructuredCapturedValue(textFieldId, Text: textValue),
                new StructuredCapturedValue(choiceFieldId, Choices: [new StructuredChosenOption(choiceOptionId, choiceLabel)]),
                new StructuredCapturedValue(locationFieldId, Location: new StructuredRecordLocation(-34.603722m, -58.381592m, 10m)),
            ],
            "es-AR");

        var captured = await services.GetRequiredService<IStructuredRecordSink>().CaptureAsync(capture, Ct);
        Assert.True(captured.IsSuccess, captured.IsFailure ? captured.Error.Code : null);
        return captured.Value.RecordId;
    }
}
