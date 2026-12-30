using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Forms;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.WhatsApp;

/// <summary>
/// El retiro con Formularios y WhatsApp de verdad (trabajo 13), por las rutas que usa una persona y con RabbitMQ: cada cambio que deja una
/// versión sin uso retira sus Flows, sin ningún trabajo por reloj, y la versión activa sigue publicada.
/// </summary>
public sealed class WhatsAppFlowRetirementJourneyTests
{
    private const string Forms = FormsTestData.Forms;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Replacing_deactivating_and_deleting_a_form_retire_its_flows()
    {
        await using var world = await FlowRetirementWorld.StartAsync(realForms: true);
        using var owner = await StartAsync(world);
        var form = await owner.CreateAsync("Relevamiento");
        var first = await owner.PublishAsync(form);
        await owner.EditAsync(form, "Razón social");
        var second = await owner.PublishAsync(form);

        await world.AssertRetiredOnceAsync(first);
        Assert.Null((await world.ReadAsync(second)).DeprecationState);

        using (var deactivated = await owner.Client.PostAsync($"{Forms}/{form}/deactivation", null, Ct))
            Assert.Equal(HttpStatusCode.OK, deactivated.StatusCode);
        await world.AssertRetiredOnceAsync(first, second);

        var unused = await owner.CreateAsync("Prueba");
        var only = await owner.PublishAsync(unused);
        var version = (await owner.Client.GetFromJsonAsync<JsonElement>($"{Forms}/{unused}", Ct)).GetProperty("version").GetUInt32();
        using (var deleted = await owner.Client.DeleteAsync($"{Forms}/{unused}?version={version}", Ct))
            Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);
        await world.AssertRetiredOnceAsync(first, second, only);
    }

    [Fact]
    public async Task A_version_that_only_lives_in_the_app_or_without_a_number_also_retires_the_previous_one()
    {
        await using var world = await FlowRetirementWorld.StartAsync(realForms: true);
        using var owner = await StartAsync(world);
        var form = await owner.CreateAsync("Solo en la app");
        var first = await owner.PublishAsync(form);
        await owner.EditAsync(form, "Cliente", appOnly: true);
        await owner.RequestPublicationAsync(form, HttpStatusCode.OK);
        await world.AssertRetiredOnceAsync(first);

        // El número pide reconectarse: la versión nueva sale solo en la app, y la anterior se retira con el token que quedó.
        var other = await owner.CreateAsync("Sin número");
        var published = await owner.PublishAsync(other);
        await world.ExecuteAsync("""UPDATE identity."WhatsAppChannels" SET "Status" = 'ReconnectRequired' """);
        await owner.EditAsync(other, "Obra");
        await owner.RequestPublicationAsync(other, HttpStatusCode.OK);
        await world.AssertRetiredOnceAsync(first, published);
    }

    [Theory]
    [InlineData(WhatsAppFlowDeprecationCheck.Published, 1)]
    [InlineData(WhatsAppFlowDeprecationCheck.Draft, 0)]
    [InlineData(WhatsAppFlowDeprecationCheck.Missing, 0)]
    public async Task Discarding_a_publication_that_was_never_confirmed_consults_meta_before_retiring_it(WhatsAppFlowDeprecationCheck remote, int asked)
    {
        await using var world = await FlowRetirementWorld.StartAsync(realForms: true);
        using var owner = await StartAsync(world);
        var form = await owner.CreateAsync("Descartado");
        var active = await owner.PublishAsync(form);
        await owner.EditAsync(form, "Obra");
        world.Meta.PublishOutcome = WhatsAppFlowHttpOutcome.Uncertain;
        world.Meta.CheckResult = remote;
        var publication = await owner.RequestPublicationAsync(form, HttpStatusCode.Accepted);
        await FormPublicationsTests.RunPublicationAsync(world.Host.Services, publication);

        using (var discarded = await owner.Client.PostAsync($"{Forms}/{form}/publications/{publication}/discard", null, Ct))
            Assert.Equal(HttpStatusCode.OK, discarded.StatusCode);

        // Pudo haber salido en Meta: se pregunta antes, y si nunca salió no hay nada que pedir.
        Assert.True(await FlowRetirementWorld.TryUntilAsync(async () => (await owner.FlowsAsync(form)).Count(flow =>
            flow.DeprecationState == WhatsAppFlowDeprecationState.Deprecated) == 1), "The discarded flow was never closed.");
        await world.QuietAsync();
        var flows = await owner.FlowsAsync(form);
        var unconfirmed = Assert.Single(flows, flow => flow.Id != active.Id);
        Assert.Equal((WhatsAppFlowDeprecationState.Deprecated, asked), (unconfirmed.DeprecationState, world.AskedFor(unconfirmed)));
        Assert.Single(world.Meta.Checks);
        Assert.Null(flows.Single(flow => flow.Id == active.Id).DeprecationState);
    }

    [Theory]
    [InlineData("reserva")]
    [InlineData("recuperación")]
    public async Task A_later_publication_holds_the_previous_versions_and_its_failure_as_the_last_change_lets_them_go(string failure)
    {
        // Las señales de la segunda versión se consumen cuando la tercera ya se está publicando: Formularios todavía no suelta ninguna.
        await using var world = await FlowRetirementWorld.StartAsync(transport: false, realForms: true);
        using var owner = await StartAsync(world);
        var form = await owner.CreateAsync("Tres versiones");
        var first = await owner.PublishAsync(form);
        await owner.EditAsync(form, "Obra");
        var second = await owner.PublishAsync(form);
        await owner.EditAsync(form, "Obra y sector");
        var third = await owner.RequestPublicationAsync(form, HttpStatusCode.Accepted);
        await using var next = world.NewHost();
        await FlowRetirementWorld.RunAsync(next);
        await world.QuietAsync();
        Assert.Null((await world.ReadAsync(first)).DeprecationState);
        Assert.Empty(await world.SignalsAsync());

        // Quien la pidió ya no puede publicar, así que nunca llega a Meta: ese es el último cambio del formulario.
        await using (var scope = world.Host.Services.CreateAsyncScope())
        {
            using var organization = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(owner.OrganizationId);
            var publications = scope.ServiceProvider.GetRequiredService<IFormPublicationService>();
            if (failure == "reserva") Assert.Null((await publications.ClaimAsync(third, Ct)).Value);
            else Assert.True((await publications.RecoverAsync(third, Ct)).IsSuccess);
        }

        var state = await owner.Client.GetFromJsonAsync<JsonElement>($"{Forms}/{form}/publications/{third}", Ct);
        Assert.Equal("Failed", state.GetProperty("state").GetString());
        await world.AssertRetiredOnceAsync(first);
        Assert.Null((await world.ReadAsync(second)).DeprecationState);
    }

    /// <summary>El Dueño de una organización con Formularios, WhatsApp y un número conectado.</summary>
    private static async Task<Owner> StartAsync(FlowRetirementWorld world)
    {
        var client = WhatsAppAttentionJourney.Client(world.Host);
        var (_, organizationId) = await WhatsAppAttentionJourney.OrganizationAsync(world.Host, world.Host, client, Ct);
        await FormsTestData.EnableAsync(world.Host, organizationId);
        using var connected = await WhatsAppAttentionJourney.ConnectAsync(client, WhatsAppAttentionJourney.NewNumberId(), Ct);
        Assert.Equal(HttpStatusCode.Created, connected.StatusCode);
        return new Owner(world, client, organizationId);
    }

    private sealed class Owner(FlowRetirementWorld world, HttpClient client, Guid organizationId) : IDisposable
    {
        public HttpClient Client => client;
        public Guid OrganizationId => organizationId;

        public async Task<Guid> CreateAsync(string name)
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, Forms)
            {
                Content = JsonContent.Create(new { name, audience = "Both", submitLabel = "Enviar", questions = new[] { Question(null, "Cliente") } }),
            };
            request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString("D"));
            using var created = await client.SendAsync(request, Ct);
            return (await ReadAsync(created, HttpStatusCode.Created)).GetProperty("id").GetGuid();
        }

        public async Task EditAsync(Guid formId, string label, bool appOnly = false)
        {
            var form = await client.GetFromJsonAsync<JsonElement>($"{Forms}/{formId}", Ct);
            using var saved = await client.PutAsJsonAsync($"{Forms}/{formId}/draft", new
            {
                name = form.GetProperty("name").GetString(),
                prefix = form.GetProperty("prefix").GetString(),
                audience = "Both",
                submitLabel = "Enviar",
                questions = new[] { Question(form.GetProperty("questions")[0].GetProperty("fieldId").GetGuid(), label) },
                version = form.GetProperty("version").GetUInt32(),
                appOnly,
            }, Ct);
            await ReadAsync(saved, HttpStatusCode.OK);
        }

        /// <summary>Publica el borrador y devuelve el Flow de la versión que quedó activa.</summary>
        public async Task<WhatsAppFlowBinding> PublishAsync(Guid formId)
        {
            var publication = await RequestPublicationAsync(formId, HttpStatusCode.Accepted);
            await FormPublicationsTests.RunPublicationAsync(world.Host.Services, publication);
            var active = (await client.GetFromJsonAsync<JsonElement>($"{Forms}/{formId}", Ct)).GetProperty("activeVersion").GetProperty("id").GetGuid();
            return (await FlowsAsync(formId)).Single(flow => flow.VersionId == active);
        }

        public async Task<Guid> RequestPublicationAsync(Guid formId, HttpStatusCode expected)
        {
            using var check = await client.PostAsync($"{Forms}/{formId}/publication-checks", null, Ct);
            var contentHash = (await ReadAsync(check, HttpStatusCode.OK)).GetProperty("contentHash").GetString();
            using var request = new HttpRequestMessage(HttpMethod.Post, $"{Forms}/{formId}/publications") { Content = JsonContent.Create(new { contentHash }) };
            request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString("D"));
            using var accepted = await client.SendAsync(request, Ct);
            return (await ReadAsync(accepted, expected)).GetProperty("publicationId").GetGuid();
        }

        /// <summary>Los Flows de todas las versiones del formulario, también los de una publicación que no salió.</summary>
        public async Task<IReadOnlyList<WhatsAppFlowBinding>> FlowsAsync(Guid formId)
        {
            await using var scope = world.Host.Services.CreateAsyncScope();
            using var organization = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(organizationId);
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var versions = await db.Set<Domain.Forms.FormVersion>().AsNoTracking().Where(row => row.DefinitionId == formId).Select(row => row.Id).ToArrayAsync(Ct);
            return await db.Set<WhatsAppFlowBinding>().AsNoTracking().Where(row => versions.Contains(row.VersionId)).ToArrayAsync(Ct);
        }

        public void Dispose() => client.Dispose();

        private static object Question(Guid? fieldId, string label) => new { fieldId, type = "ShortText", label, required = true, maxLength = 80 };

        private static async Task<JsonElement> ReadAsync(HttpResponseMessage response, HttpStatusCode expected)
        {
            Assert.True(response.StatusCode == expected, $"{(int)response.StatusCode} {await response.Content.ReadAsStringAsync(Ct)}");
            return await WhatsAppAttentionJourney.JsonAsync(response, Ct);
        }
    }
}
