using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Forms;

/// <summary>
/// E17 · B12: los ejemplos del ciclo de vida, al final de la corrida para no cambiar los ids de los de antes. Lo que muestran los
/// diálogos de uno disponible con envíos abiertos y de uno dado de baja en cada estado del retiro, la lista y el detalle de los dados de
/// baja con su retiro, dar de baja, borrar, copiar y reactivar, cada uno con sus errores.
/// </summary>
public sealed partial class FormsContractExamplesTests
{
    private static readonly DateTime LifecycleStartUtc = new(2026, 11, 20, 13, 0, 0, DateTimeKind.Utc);

    private async Task RecordFormLifecycleExamplesAsync(FormPublicationsTests.FakeFormChannel channel, Guid tenantId, Guid ownerId)
    {
        const string FormsRoot = FormsTestData.Forms;
        const string FormWithId = FormsRoot + "/{id}";
        const string LifecyclePath = FormWithId + "/lifecycle";
        const string DeactivationPath = FormWithId + "/deactivation";
        const string CopyProposalPath = FormWithId + "/copy-proposal";
        const string CopiesPath = FormWithId + "/copies";
        var missing = Guid.NewGuid();

        var (gondola, _, _) = await FormsTestData.SeedPublishedFormAsync(factory, tenantId, ownerId, "Recorrido de góndola", "GON", 2,
            LifecycleStartUtc, "Pasillo 4");
        var retired = new Dictionary<StructuredDeprecationState, Guid>();
        foreach (var (state, name, prefix) in new[]
                 {
                     (StructuredDeprecationState.Pending, "Encuesta de verano", "VER"),
                     (StructuredDeprecationState.Uncertain, "Control de heladeras", "HEL"),
                     (StructuredDeprecationState.Deprecated, "Relevamiento 2025", "REL"),
                     (StructuredDeprecationState.NeedsAttention, "Pedido de muestras", "MUE"),
                 })
        {
            (retired[state], _, _) = await FormsTestData.SeedPublishedFormAsync(factory, tenantId, ownerId, name, prefix, 0, LifecycleStartUtc);
        }

        // Lo que dice el canal de la versión activa de cada uno: la de góndola tiene dos envíos abiertos, y la de la encuesta, uno que
        // el canal todavía no marcó retirado; las demás, en cada estado del retiro.
        var said = new Dictionary<Guid, StructuredRetirementState>();
        async Task<Guid> SayAsync(Guid formId, int openSends, StructuredDeprecationState? state, DateTime? deprecatedAtUtc)
        {
            var versionId = (await FormDetailAsync(formId)).GetProperty("activeVersion").GetProperty("id").GetGuid();
            said[versionId] = new StructuredRetirementState(versionId, openSends, openSends > 0 ? LifecycleStartUtc.AddDays(1) : null, state,
                deprecatedAtUtc);
            return versionId;
        }

        var gondolaVersionId = await SayAsync(gondola, 2, null, null);
        await SayAsync(retired[StructuredDeprecationState.Pending], 1, null, null);
        await SayAsync(retired[StructuredDeprecationState.Uncertain], 0, StructuredDeprecationState.Uncertain, null);
        await SayAsync(retired[StructuredDeprecationState.Deprecated], 0, StructuredDeprecationState.Deprecated, LifecycleStartUtc.AddHours(2));
        await SayAsync(retired[StructuredDeprecationState.NeedsAttention], 0, StructuredDeprecationState.NeedsAttention, null);
        channel.NextRetirement = ids => [.. ids.Where(said.ContainsKey).Select(id => said[id])];

        // Dar de baja, con sus errores.
        await PostEmptyAsync("Dar de baja un formulario", DeactivationPath, $"{FormsRoot}/{retired[StructuredDeprecationState.Pending]}/deactivation");
        foreach (var state in new[] { StructuredDeprecationState.Uncertain, StructuredDeprecationState.Deprecated, StructuredDeprecationState.NeedsAttention })
        {
            await PostEmptyAsync(null, DeactivationPath, $"{FormsRoot}/{retired[state]}/deactivation");
        }

        await PostEmptyAsync("Dar de baja uno ya dado de baja", DeactivationPath,
            $"{FormsRoot}/{retired[StructuredDeprecationState.Pending]}/deactivation");
        await PostEmptyAsync("Dar de baja un formulario que no está", DeactivationPath, $"{FormsRoot}/{missing}/deactivation");
        using (var created = await FormsTestData.PostIdempotentAsync(_client, FormsRoot, new
               {
                   name = "Checklist de apertura",
                   audience = "Both",
                   submitLabel = "Enviar",
                   questions = new object[] { new { type = "ShortText", label = "Sucursal", required = true, maxLength = 80 } },
               }))
        {
            Assert.True(created.StatusCode == HttpStatusCode.Created, await created.Content.ReadAsStringAsync(Ct));
            var draftId = (await created.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("id").GetGuid();
            await PostEmptyAsync("Dar de baja un borrador que nunca se publicó", DeactivationPath, $"{FormsRoot}/{draftId}/deactivation");
        }

        var (publishing, _, _) = await FormsTestData.SeedPublishedFormAsync(factory, tenantId, ownerId, "Inventario mensual", "INV", 0,
            LifecycleStartUtc);
        await OpenLifecyclePublicationAsync(tenantId, publishing, ownerId);
        await PostEmptyAsync("Dar de baja uno con una publicación en curso", DeactivationPath, $"{FormsRoot}/{publishing}/deactivation");

        // Lo que muestran los diálogos, la lista de los dados de baja y el detalle de uno, con su retiro.
        await GetAsync("Lo que muestran los diálogos de uno con envíos abiertos", LifecyclePath, $"{FormsRoot}/{gondola}/lifecycle");
        foreach (var (state, formId) in retired)
        {
            await GetAsync($"Lo que muestran los diálogos de uno dado de baja con el retiro {state}", LifecyclePath, $"{FormsRoot}/{formId}/lifecycle");
        }

        await GetAsync("Lo que muestran los diálogos de un formulario que no está", LifecyclePath, $"{FormsRoot}/{missing}/lifecycle");
        await GetAsync("Formularios dados de baja con su retiro", FormsRoot, $"{FormsRoot}?status=Deactivated&sort=name");
        await GetAsync("Un formulario dado de baja ya retirado de WhatsApp", FormWithId,
            $"{FormsRoot}/{retired[StructuredDeprecationState.Deprecated]}");

        // Borrar: sin version, uno que no está, con otra version, con una publicación en curso, con respuestas y con envíos abiertos.
        // Los envíos abiertos se leen antes que lo demás: los de góndola ya se cerraron, y la encuesta conserva el suyo.
        said[gondolaVersionId] = said[gondolaVersionId] with { OpenSends = 0, LastExpiresAtUtc = null };
        await DeleteFormAsync("Borrar sin la version", FormWithId, $"{FormsRoot}/{gondola}");
        await DeleteFormAsync("Borrar un formulario que no está", FormWithId, $"{FormsRoot}/{missing}?version=1");
        var gondolaVersion = (await FormDetailAsync(gondola)).GetProperty("version").GetUInt32();
        await DeleteFormAsync("Borrar con otra version", FormWithId, $"{FormsRoot}/{gondola}?version={gondolaVersion + 1}");
        await DeleteFormAsync("Borrar uno con una publicación en curso", FormWithId,
            $"{FormsRoot}/{publishing}?version={(await FormDetailAsync(publishing)).GetProperty("version").GetUInt32()}");
        await DeleteFormAsync("Borrar uno con respuestas", FormWithId, $"{FormsRoot}/{gondola}?version={gondolaVersion}");
        var pending = retired[StructuredDeprecationState.Pending];
        await DeleteFormAsync("Borrar uno con envíos abiertos", FormWithId,
            $"{FormsRoot}/{pending}?version={(await FormDetailAsync(pending)).GetProperty("version").GetUInt32()}");

        // Copiar: la propuesta y la copia, con sus errores.
        var proposal = await GetAsync("La propuesta para copiar un formulario", CopyProposalPath, $"{FormsRoot}/{gondola}/copy-proposal");
        await GetAsync("La propuesta para copiar un formulario que no está", CopyProposalPath, $"{FormsRoot}/{missing}/copy-proposal");
        await PostAsync("Copiar un formulario", CopiesPath, $"{FormsRoot}/{gondola}/copies", new
        {
            name = proposal.GetProperty("name").GetString(),
            prefix = proposal.GetProperty("prefix").GetString(),
        }, idempotent: true);
        await PostAsync("Copiar sin nombre", CopiesPath, $"{FormsRoot}/{gondola}/copies", new { name = "  ", prefix = "GON3" }, idempotent: true);
        await PostAsync("Copiar con un prefijo que no sirve", CopiesPath, $"{FormsRoot}/{gondola}/copies",
            new { name = "Recorrido de góndola 3", prefix = "gon-3" }, idempotent: true);
        await PostAsync("Copiar con un prefijo ocupado", CopiesPath, $"{FormsRoot}/{gondola}/copies",
            new { name = "Recorrido de góndola 3", prefix = "GON" }, idempotent: true);
        await PostAsync("Copiar un formulario que no está", CopiesPath, $"{FormsRoot}/{missing}/copies",
            new { name = "Recorrido de góndola 3", prefix = "GON3" }, idempotent: true);

        // Reactivar (revisión de la E17): el chequeo de uno dado de baja dice reactivates; publicarlo sin reactivate es un conflicto, y
        // con reactivate se acepta.
        const string ChecksPath = FormWithId + "/publication-checks";
        const string PublicationsPath = FormWithId + "/publications";
        var deactivated = retired[StructuredDeprecationState.Deprecated];
        var reactivationHash = (await PostEmptyAsync(null, ChecksPath, $"{FormsRoot}/{deactivated}/publication-checks"))
            .GetProperty("contentHash").GetString()!;
        _recorder.Replace(reactivationHash, "5e0f3c1a9b7d2e4f6a8c0b1d3e5f7a9c1b3d5f7e9a0c2e4f6b8d0a1c3e5f7b9d");
        await PostEmptyAsync("Comprobar qué se publica de uno dado de baja", ChecksPath, $"{FormsRoot}/{deactivated}/publication-checks");
        await PostAsync("Publicar uno dado de baja sin saber que reactiva", PublicationsPath, $"{FormsRoot}/{deactivated}/publications",
            new { contentHash = reactivationHash }, idempotent: true);
        await PostAsync("Reactivar un formulario dado de baja", PublicationsPath, $"{FormsRoot}/{deactivated}/publications",
            new { contentHash = reactivationHash, reactivate = true }, idempotent: true);
    }

    private async Task<JsonElement> FormDetailAsync(Guid formId)
    {
        using var detail = await _client.GetAsync($"{FormsTestData.Forms}/{formId}", Ct);
        Assert.True(detail.StatusCode == HttpStatusCode.OK, await detail.Content.ReadAsStringAsync(Ct));
        using var document = JsonDocument.Parse(await detail.Content.ReadAsStringAsync(Ct));
        return document.RootElement.Clone();
    }

    private async Task DeleteFormAsync(string name, string path, string url)
    {
        using var response = await _client.DeleteAsync(url, Ct);
        await _recorder.RecordAsync(name, "DELETE", path, response, Ct);
    }

    // Una publicación pedida y sin terminar de una versión 2, como la deja «Publicar» hasta que el canal contesta.
    private async Task OpenLifecyclePublicationAsync(Guid tenantId, Guid formId, Guid ownerId)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        using var tenant = services.GetRequiredService<ITenantScope>().Enter(tenantId);
        var db = services.GetRequiredService<ApplicationDbContext>();
        var saved = await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async _ =>
        {
            var definition = await db.Set<FormDefinition>().AsNoTracking().SingleAsync(row => row.Id == formId, Ct);
            var version = FormVersion.Seal(definition, 2, ownerId, LifecycleStartUtc).Value;
            db.AddRange(version, FormPublication.Create(formId, version.Id, ownerId, LifecycleStartUtc));
            return Result.Success();
        }, CommitPolicy.OnSuccess, Ct);
        Assert.True(saved.IsSuccess, saved.IsFailure ? saved.Error.Code : null);
    }
}
