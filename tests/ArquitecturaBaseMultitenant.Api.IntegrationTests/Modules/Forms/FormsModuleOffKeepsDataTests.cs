using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Forms;

/// <summary>
/// Apagar no borra datos (ADR 0069 §5, E12 y E14 B11): Plataforma apaga Formularios de una organización con su <c>PUT</c>, sus rutas dan
/// 404, <c>FormPublicationWorker</c> no toma ni falla una publicación en curso mientras está apagado, y catálogos, opciones, formularios
/// publicados, publicaciones y respuestas siguen en la base; al prenderlo otra vez la publicación continúa donde estaba y todo se ve igual.
/// </summary>
[Collection(ApiTestGroup.Name)]
public sealed class FormsModuleOffKeepsDataTests(ApiFactory factory)
{
    private const string Catalogs = FormsTestData.Catalogs;
    private const string Forms = FormsTestData.Forms;
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Turning_it_off_hides_its_routes_pauses_open_publications_keeps_all_data_and_turning_it_on_resumes_them()
    {
        var channel = new FormPublicationsTests.FakeFormChannel();
        using var host = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<IStructuredFormChannel>();
            services.AddScoped<IStructuredFormChannel>(_ => channel);
        }));

        using var platform = host.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        var operatorAccount = await AccountJourney.RegisterAsync(host, platform, Ct);
        await PlatformOperators.GrantAsync(host.Services, operatorAccount.UserId, PlatformOperators.All, Ct);
        await AccountJourney.AuthorizeAsync(platform, "platform", Ct);

        using var client = host.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        var owner = await AccountJourney.RegisterAsync(host, client, Ct);
        var tenant = await OrganizationJourney.StageAsync(factory, owner, "Formularios apagados " + Guid.NewGuid().ToString("N")[..8], Ct);
        await AccountJourney.AuthorizeAsync(client, "business", Ct, tenant);

        // 1. Plataforma lo prende; la organización crea un catálogo a mano, publica la v1 de un formulario, captura una respuesta
        //    y deja aceptada una segunda publicación en curso (v2) sin procesarla todavía.
        var version = await TurnAsync(platform, tenant, true, 0);
        await AssertFileCapabilityAsync(client, available: true);
        var catalogId = await CreateCatalogAsync(client);
        var (formId, v1Id, fieldId) = await CreateAndPublishV1Async(client, host.Services);
        var recordId = await CaptureOwnerRecordAsync(host.Services, tenant, formId, v1Id, owner.UserId, fieldId);
        var v2PublicationId = await EditDraftAndStartOpenPublicationAsync(client, formId);

        var catalogBefore = await ViewCatalogAsync(client, catalogId);
        var countsBefore = await CountAsync(host.Services, tenant);
        Assert.Equal(new Counts(1, 2, 1, 2, 2, 1, 1), countsBefore);
        var publishCallsBeforeOff = channel.PublishCalls.Count;
        Assert.Equal(1, publishCallsBeforeOff);

        // 2. Apagado: sus rutas de Catálogos y de Formularios dan 404, y FormPublicationWorker no toma la publicación abierta ni la pasa a Failed.
        version = await TurnAsync(platform, tenant, false, version);
        await AssertFileCapabilityAsync(client, available: false);
        foreach (var path in new[]
                 {
                     Catalogs,
                     Catalogs + "/filter-counts",
                     $"{Catalogs}/{catalogId:D}",
                     $"{Catalogs}/{catalogId:D}/items",
                     $"{Catalogs}/{catalogId:D}/export",
                     Catalogs + "/template",
                     Forms,
                     Forms + "/settings",
                     Forms + "/filter-counts",
                     $"{Forms}/{formId:D}",
                     $"{Forms}/{formId:D}/publications/{v2PublicationId:D}",
                 })
        {
            using var hidden = await client.GetAsync(path, Ct);
            Assert.True(hidden.StatusCode == HttpStatusCode.NotFound, $"{path}: {(int)hidden.StatusCode}");
        }

        await FormPublicationsTests.RunPublicationAsync(host.Services, v2PublicationId);

        Assert.Equal(publishCallsBeforeOff, channel.PublishCalls.Count);
        Assert.Equal(countsBefore, await CountAsync(host.Services, tenant));
        var stateWhileOff = await ReadPublicationAndWorkStateAsync(host.Services, tenant, v2PublicationId);
        Assert.Equal((FormPublicationState.Accepted, FormPublicationWorkStatus.Pending, 0), stateWhileOff);

        // 3. Prendido otra vez: el catálogo, la respuesta y la publicación abierta siguen tal cual, y la siguiente vuelta del worker la publica.
        await TurnAsync(platform, tenant, true, version);
        await AssertFileCapabilityAsync(client, available: true);
        Assert.Equal(catalogBefore, await ViewCatalogAsync(client, catalogId));
        Assert.Equal(countsBefore, await CountAsync(host.Services, tenant));

        var pubBeforeResume = JsonDocument.Parse(await ReadAsync(client, $"{Forms}/{formId:D}/publications/{v2PublicationId:D}")).RootElement;
        Assert.Equal("Accepted", pubBeforeResume.GetProperty("state").GetString());

        await FormPublicationsTests.RunPublicationAsync(host.Services, v2PublicationId);

        Assert.Equal(publishCallsBeforeOff + 1, channel.PublishCalls.Count);
        var formAfterResume = JsonDocument.Parse(await ReadAsync(client, $"{Forms}/{formId:D}")).RootElement;
        Assert.Equal(2, formAfterResume.GetProperty("activeVersion").GetProperty("number").GetInt32());
        Assert.Equal("Published", formAfterResume.GetProperty("publication").GetProperty("state").GetString());

        await using var verifyScope = host.Services.CreateAsyncScope();
        using var verifyTenant = verifyScope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(tenant);
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var savedRecord = await verifyDb.Set<FormRecord>().AsNoTracking().SingleAsync(r => r.Id == recordId, Ct);
        var savedValue = await verifyDb.Set<FormRecordValue>().AsNoTracking().SingleAsync(v => v.RecordId == recordId, Ct);
        Assert.Equal(1, savedRecord.Number);
        Assert.Equal("Respuesta conservada", savedValue.TextValue);
    }

    private static async Task AssertFileCapabilityAsync(HttpClient client, bool available)
    {
        var profile = await client.GetFromJsonAsync<JsonElement>("/api/me", Ct);
        var capability = Assert.Single(profile.GetProperty("moduleCapabilities").EnumerateArray(),
            item => item.GetProperty("key").GetString() == "form-files");
        Assert.Equal(available, capability.GetProperty("available").GetBoolean());
        Assert.False(capability.GetProperty("canConfigure").GetBoolean());
        Assert.False(capability.GetProperty("canReadUsage").GetBoolean());
    }

    private static async Task<uint> TurnAsync(HttpClient platform, Guid tenant, bool enabled, uint version)
    {
        using var saved = await platform.PutAsJsonAsync($"/api/platform/tenants/{tenant:D}/features/forms",
            new { enabled, source = "Manual", version, reason = enabled ? "Prender Formularios" : "Apagar Formularios" }, Ct);
        return await SavedVersion.ReadAsync(saved, Ct);
    }

    private static async Task<Guid> CreateCatalogAsync(HttpClient client)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, Catalogs)
        {
            Content = JsonContent.Create(new
            {
                name = "Talles",
                source = "Manual",
                items = new[]
                {
                    new { localId = "n1", code = "S", text = "Chico", isActive = true },
                    new { localId = "n2", code = "M", text = "Mediano", isActive = true },
                },
            }),
        };
        request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString("D"));
        using var created = await client.SendAsync(request, Ct);
        var body = await created.Content.ReadAsStringAsync(Ct);
        Assert.True(created.StatusCode == HttpStatusCode.Created, $"{(int)created.StatusCode}: {body}");
        return JsonDocument.Parse(body).RootElement.GetProperty("catalog").GetProperty("id").GetGuid();
    }

    private static async Task<(Guid FormId, Guid VersionId, Guid FieldId)> CreateAndPublishV1Async(HttpClient client, IServiceProvider services)
    {
        Guid formId;
        using (var createReq = new HttpRequestMessage(HttpMethod.Post, Forms)
        {
            Content = JsonContent.Create(new
            {
                name = "Control de ingreso",
                audience = "Both",
                submitLabel = "Confirmar",
                questions = new object[]
                {
                    new { type = "ShortText", label = "Nota", required = true, maxLength = 80 },
                },
            }),
        })
        {
            createReq.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString("D"));
            using var created = await client.SendAsync(createReq, Ct);
            Assert.Equal(HttpStatusCode.Created, created.StatusCode);
            formId = JsonDocument.Parse(await created.Content.ReadAsStringAsync(Ct)).RootElement.GetProperty("id").GetGuid();
        }

        using var checkRes = await client.PostAsync($"{Forms}/{formId:D}/publication-checks", null, Ct);
        Assert.Equal(HttpStatusCode.OK, checkRes.StatusCode);
        var hash = JsonDocument.Parse(await checkRes.Content.ReadAsStringAsync(Ct)).RootElement.GetProperty("contentHash").GetString()!;

        using (var pubReq = new HttpRequestMessage(HttpMethod.Post, $"{Forms}/{formId:D}/publications")
        {
            Content = JsonContent.Create(new { contentHash = hash }),
        })
        {
            pubReq.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString("D"));
            using var accepted = await client.SendAsync(pubReq, Ct);
            Assert.Equal(HttpStatusCode.Accepted, accepted.StatusCode);
            await FormPublicationsTests.RunPublicationAsync(services, accepted);
        }

        var detail = JsonDocument.Parse(await ReadAsync(client, $"{Forms}/{formId:D}")).RootElement;
        return (
            formId,
            detail.GetProperty("activeVersion").GetProperty("id").GetGuid(),
            detail.GetProperty("questions")[0].GetProperty("fieldId").GetGuid());
    }

    private static async Task<Guid> EditDraftAndStartOpenPublicationAsync(HttpClient client, Guid formId)
    {
        var detail = JsonDocument.Parse(await ReadAsync(client, $"{Forms}/{formId:D}")).RootElement;
        var draftVersion = detail.GetProperty("version").GetUInt32();
        var prefix = detail.GetProperty("prefix").GetString()!;
        var fieldId = detail.GetProperty("questions")[0].GetProperty("fieldId").GetGuid();

        using (var putRes = await client.PutAsJsonAsync($"{Forms}/{formId:D}/draft", new
        {
            name = "Control de ingreso",
            prefix,
            audience = "Both",
            submitLabel = "Enviar ahora",
            version = draftVersion,
            questions = new object[]
            {
                new { fieldId, type = "ShortText", label = "Nota actualizada", required = true, maxLength = 80 },
            },
            titles = Array.Empty<object>(),
        }, Ct))
        {
            Assert.Equal(HttpStatusCode.OK, putRes.StatusCode);
        }

        using var checkRes = await client.PostAsync($"{Forms}/{formId:D}/publication-checks", null, Ct);
        Assert.Equal(HttpStatusCode.OK, checkRes.StatusCode);
        var hash = JsonDocument.Parse(await checkRes.Content.ReadAsStringAsync(Ct)).RootElement.GetProperty("contentHash").GetString()!;

        using var pubReq = new HttpRequestMessage(HttpMethod.Post, $"{Forms}/{formId:D}/publications")
        {
            Content = JsonContent.Create(new { contentHash = hash }),
        };
        pubReq.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString("D"));
        using var accepted = await client.SendAsync(pubReq, Ct);
        Assert.Equal(HttpStatusCode.Accepted, accepted.StatusCode);
        return JsonDocument.Parse(await accepted.Content.ReadAsStringAsync(Ct)).RootElement.GetProperty("publicationId").GetGuid();
    }

    private static async Task<Guid> CaptureOwnerRecordAsync(
        IServiceProvider rootServices,
        Guid tenantId,
        Guid formId,
        Guid versionId,
        Guid ownerUserId,
        Guid fieldId)
    {
        await using var scope = rootServices.CreateAsyncScope();
        var services = scope.ServiceProvider;
        services.GetRequiredService<ITenantAccessInitializer>().SetFromAccess(tenantId, TenantKind.Business);
        var nowUtc = services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
        var captured = await services.GetRequiredService<IStructuredRecordSink>().CaptureAsync(
            new StructuredRecordCapture(
                "whatsapp:" + Guid.NewGuid().ToString("D"),
                formId,
                versionId,
                StructuredRecipient.Member(ownerUserId),
                nowUtc,
                [new StructuredCapturedValue(fieldId, Text: "Respuesta conservada")],
                "es-AR"),
            Ct);
        Assert.True(captured.IsSuccess, captured.IsFailure ? captured.Error.Code : null);
        return captured.Value.RecordId;
    }

    private static async Task<(FormPublicationState State, FormPublicationWorkStatus WorkStatus, int Attempts)> ReadPublicationAndWorkStateAsync(
        IServiceProvider rootServices,
        Guid tenantId,
        Guid publicationId)
    {
        await using var scope = rootServices.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var work = await db.Set<FormPublicationWork>().AsNoTracking().SingleAsync(w => w.Id == publicationId, Ct);
        using var enter = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(tenantId);
        var publication = await db.Set<FormPublication>().AsNoTracking().SingleAsync(p => p.Id == publicationId, Ct);
        return (publication.State, work.Status, work.Attempts);
    }

    private static async Task<(string Row, string Detail, string Items)> ViewCatalogAsync(HttpClient client, Guid catalogId)
    {
        using var list = JsonDocument.Parse(await ReadAsync(client, Catalogs));
        var row = list.RootElement.GetProperty("items").EnumerateArray().Single(item => item.GetProperty("id").GetGuid() == catalogId);
        return (row.GetRawText(), await ReadAsync(client, $"{Catalogs}/{catalogId:D}"),
            await ReadAsync(client, $"{Catalogs}/{catalogId:D}/items?status=All"));
    }

    private static async Task<string> ReadAsync(HttpClient client, string path)
    {
        using var response = await client.GetAsync(path, Ct);
        var body = await response.Content.ReadAsStringAsync(Ct);
        Assert.True(response.StatusCode == HttpStatusCode.OK, $"{path}: {(int)response.StatusCode} {body}");
        return body;
    }

    private static async Task<Counts> CountAsync(IServiceProvider rootServices, Guid tenant)
    {
        await using var scope = rootServices.CreateAsyncScope();
        using var enter = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(tenant);
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        return new Counts(
            await db.Set<FormCatalog>().CountAsync(Ct),
            await db.Set<FormCatalogItem>().CountAsync(Ct),
            await db.Set<FormDefinition>().CountAsync(Ct),
            await db.Set<FormVersion>().CountAsync(Ct),
            await db.Set<FormPublication>().CountAsync(Ct),
            await db.Set<FormRecord>().CountAsync(Ct),
            await db.Set<FormRecordValue>().CountAsync(Ct));
    }

    private sealed record Counts(
        int Catalogs,
        int Items,
        int Definitions,
        int Versions,
        int Publications,
        int Records,
        int RecordValues);
}
