using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Legal;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Legal;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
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
public sealed class FormsAccountDeletionTests(ApiFactory factory)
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
        }

        await FormPublicationsTests.RunWorkerIterationAsync(host.Services);

        var detail = await owner.GetFromJsonAsync<JsonElement>($"{FormsRoot}/{formId}", Ct);
        var versionId = detail.GetProperty("activeVersion").GetProperty("id").GetGuid();
        var textFieldId = detail.GetProperty("questions")[0].GetProperty("fieldId").GetGuid();
        var choiceFieldId = detail.GetProperty("questions")[1].GetProperty("fieldId").GetGuid();
        var choiceOptionId = detail.GetProperty("questions")[1].GetProperty("options")[0].GetProperty("choiceId").GetGuid();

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
            "Ana Gómez");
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
            "Ana Gómez");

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
        var rows = await verifyDb.Set<FormRecordRowValue>().AsNoTracking().Where(row => row.RecordId == stayingRecordId)
            .OrderBy(row => row.RowPosition).ToArrayAsync(Ct);
        Assert.Equal(["", "Integrante que sigue", "Opción a mano"], rows.Select(row => row.ChoiceLabel));
        Assert.Equal(leavingMemberId, rows[0].ChoiceId);

        Assert.False(await verifyDb.Set<FormWorkLease>().AnyAsync(l => l.UserId == leavingAccount.UserId, Ct));
        Assert.True(await verifyDb.Set<FormWorkLease>().AnyAsync(l => l.UserId == stayingAccount.UserId, Ct));

        Assert.False(await verifyDb.Set<FormDashboardSettings>().AnyAsync(s => s.UserId == leavingAccount.UserId, Ct));
        Assert.True(await verifyDb.Set<FormDashboardSettings>().AnyAsync(s => s.UserId == stayingAccount.UserId, Ct));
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
        string choiceLabel)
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
            ],
            "es-AR");

        var captured = await services.GetRequiredService<IStructuredRecordSink>().CaptureAsync(capture, Ct);
        Assert.True(captured.IsSuccess, captured.IsFailure ? captured.Error.Code : null);
        return captured.Value.RecordId;
    }
}
