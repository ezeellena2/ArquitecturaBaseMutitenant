using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Helpdesk;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Api.OpenApi;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Services;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Tenancy;

/// <summary>Comprueba las lecturas y escrituras con un pedido privado resuelto en la otra organización.</summary>
public sealed partial class RouteIsolationMatrixTests
{
    private const string HelpdeskRequests = "/api/organization/helpdesk/requests";
    private const string BusinessIncidents = "/api/organization/helpdesk/incidents";
    private const string PlatformIncidents = "/api/platform/helpdesk/incidents";

    static partial void InstallHelpdeskForAccessChecks(IWebHostBuilder builder) =>
        builder.ConfigureTestServices(services => services.AddSingleton(new HelpdeskAvailability(true, false)));

    static partial void AddHelpdeskSeed(List<Func<World, Task>> seeds) => seeds.Add(async world =>
    {
        using var host = HelpdeskTestHost.Installed(world.Factory);
        await SeedHelpdeskAsync(world, host.Services);
    });

    private static async Task SeedHelpdeskAsync(World world, IServiceProvider root)
    {
        await using var scope = root.CreateAsyncScope();
        var services = scope.ServiceProvider;
        services.GetRequiredService<ITenantAccessInitializer>().SetFromAccess(world.OrganizationB, TenantKind.Business);
        var member = await services.GetRequiredService<IMemberReader>().FindByUserIdAsync(world.OwnerB.UserId, Ct);
        var period = member!.PeriodId!.Value;
        var now = services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime.AddMinutes(-1);
        var row = HelpdeskRequest.Create(world.OwnerB.UserId, period, HelpdeskRequestOrigin.Web,
            HelpdeskRequestType.Problem, world.OrganizationMark, "Falla de prueba", HelpdeskVisibility.Private, now).Value;
        var key = row.Id.ToString("N")[^14..];
        Assert.True(row.LinkTicket(key, "SOP-" + key, now));
        var reply = row.RecordFact(HelpdeskFactKind.Reply, "comment:1", now);
        Assert.True(row.ApplyStatus(HelpdeskRequestStatus.Resolved, now.AddSeconds(1)));
        var resolution = row.RecordFact(HelpdeskFactKind.Resolution, "status:1", now.AddSeconds(1));
        var incident = HelpdeskIncident.Create(world.OrganizationB, key, now, now, world.OrganizationMark, 42, null);
        incident.MarkPublished();
        var grant = HelpdeskVideoGrant.Create(Guid.CreateVersion7(), world.OwnerB.UserId, period, 1, now,
            now.Add(HelpdeskVideoGrant.Lifetime), null);
        var saved = await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
        {
            services.GetRequiredService<IHelpdeskRequestRepository>().Add(row, HelpdeskParticipant.ForAuthor(row));
            services.GetRequiredService<ApplicationDbContext>().AddRange(reply, resolution, grant,
                HelpdeskVideoBlock.Create(grant, 0, 1, "temporary/" + grant.Id.ToString("N")),
                HelpdeskMessage.Publish(reply, "1", world.OrganizationMark, now), incident,
                HelpdeskIncidentSummary.From(incident.Id, incident.Reference, now, incident.Status));
            return Task.FromResult(Result.Success());
        }, CommitPolicy.OnSuccess, Ct);
        Assert.True(saved.IsSuccess);
        world.Foreign["helpdesk-request"] = row.Id;
        world.Foreign["helpdesk-video"] = grant.Id;
        world.Foreign["helpdesk-incident"] = incident.Id;
        world.Foreign["helpdesk-resolution"] = resolution.Id;
        world.ForeignText["helpdesk-version"] = row.Version.ToString(CultureInfo.InvariantCulture);
        world.ForeignText["helpdesk-revision"] = row.ConversationRevision.ToString(CultureInfo.InvariantCulture);
        world.ForeignText["helpdesk-receipt"] = services.GetRequiredService<HelpdeskSeenReceiptPolicy>()
            .Issue(world.OrganizationB, row.Id, world.OwnerB.UserId, period, row.ConversationRevision);
        world.Foreign["helpdesk-capture"] = await ContractExamplePhoto.StoreAsync(services, HelpdeskCapture.Use, "soporte.png",
            fileId => services.GetRequiredService<IHelpdeskRequestRepository>().AddCapture(HelpdeskRequestFile.Create(row.Id, fileId, 0)), Ct);
        world.SeededTables.AddRange(["tenant.HelpdeskRequests", "tenant.HelpdeskRequestFiles", "tenant.HelpdeskParticipants",
            "tenant.HelpdeskVideoGrants", "tenant.HelpdeskVideoBlocks",
            "tenant.HelpdeskFacts", "tenant.HelpdeskMessages", "tenant.HelpdeskIncidentSummaries", "platform.HelpdeskIncidents"]);
    }

    static partial void AddHelpdeskCases(Dictionary<string, RouteCase> cases)
    {
        AddRequests("organization", Caller.Business);
        AddRequests("platform", Caller.Platform);
        const string video = "/api/organization/helpdesk/videos/{grantid:guid}";
        static string Video(World w) => $"/api/organization/helpdesk/videos/{w.B("helpdesk-video")}";
        cases[$"PUT {video}/blocks/{{n:int}}"] = Foreign(w => Business(Video(w) + "/blocks/0", ContractRequestBody.Binary([1])));
        cases[$"POST {video}/complete"] = Foreign(w => Business(Video(w) + "/complete"));
        cases[$"GET {BusinessIncidents}/{{id:guid}}"] = Foreign(w => Business($"{BusinessIncidents}/{w.B("helpdesk-incident")}"));
        // Plataforma puede diagnosticar incidentes de cualquier organización, pero no abrir un pedido privado como incidente.
        cases[$"GET {PlatformIncidents}/{{id:guid}}"] = Foreign(w => Platform($"{PlatformIncidents}/{w.B("helpdesk-request")}"));
        // El pedido de la organización existe, pero no tiene ficha en la bandeja de Plataforma.
        const string intervention = "/api/platform/helpdesk/requests/{id:guid}/intervention";
        static string Decision(World w) => $"/api/platform/helpdesk/requests/{w.B("helpdesk-request")}/intervention";
        cases[$"GET {intervention}"] = Foreign(w => Platform(Decision(w)));
        cases[$"PUT {intervention}"] = Foreign(w => Platform(Decision(w), new
        {
            action = "Resume",
            version = uint.Parse(w.ForeignText["helpdesk-version"], CultureInfo.InvariantCulture),
            reason = "Revisé la entrega",
        }));
        const string request = HelpdeskRequests + "/{id:guid}";
        static string Theirs(World w) => $"{HelpdeskRequests}/{w.B("helpdesk-request")}";
        cases[$"GET {request}/messages"] = Foreign(w => Business(Theirs(w) + "/messages"));
        cases[$"PUT {request}/mute"] = Foreign(w => Business(Theirs(w) + "/mute", new { untilUtc = (DateTime?)null, version = 0u }));
        cases[$"POST {request}/joins"] = Foreign(w => Business(Theirs(w) + "/joins", new
        {
            text = "Me pasa al guardar",
            version = uint.Parse(w.ForeignText["helpdesk-version"], CultureInfo.InvariantCulture),
        }));
        cases[$"POST {request}/replies"] = Foreign(w => Business(Theirs(w) + "/replies", new { text = "Respuesta de prueba" }));
        cases[$"POST {request}/confirmation"] = Foreign(w => Business(Theirs(w) + "/confirmation",
            new { @fixed = true, resolution = w.B("helpdesk-resolution") }));
        cases[$"POST {request}/refresh"] = Foreign(w => Business(Theirs(w) + "/refresh"));
        cases[$"DELETE {request}"] = Foreign(w => Business($"{Theirs(w)}?version={w.ForeignText["helpdesk-version"]}"));
        cases[$"PUT {request}/seen"] = Foreign(w => Business(Theirs(w) + "/seen", new
        {
            seenRevision = long.Parse(w.ForeignText["helpdesk-revision"], CultureInfo.InvariantCulture),
            receipt = w.ForeignText["helpdesk-receipt"],
        }));

        void AddRequests(string access, Caller caller)
        {
            var path = $"/api/{access}/helpdesk/requests";
            cases[$"GET {path}/{{id:guid}}"] = Foreign(w => new(caller, $"{path}/{w.B("helpdesk-request")}"));
            cases[$"GET {path}/{{id:guid}}/captures/{{fileid:guid}}"] =
                Foreign(w => new(caller, $"{path}/{w.B("helpdesk-request")}/captures/{w.B("helpdesk-capture")}"));
            cases[$"POST {path}/{{id:guid}}/captures/{{fileid:guid}}/playback"] =
                Foreign(w => new(caller, $"{path}/{w.B("helpdesk-request")}/captures/{w.B("helpdesk-capture")}/playback"));
        }
    }

    [Fact]
    public void Helpdesk_details_and_captures_are_implemented_and_have_isolation_probes()
    {
        var temporary = new Dictionary<string, RouteCase>();
        AddHelpdeskCases(temporary);
        var routes = Endpoints().Where(route => temporary.ContainsKey(route.Key)).ToArray();
        Assert.Equal(20, routes.Length);
        Assert.All(routes, route =>
        {
            Assert.NotEmpty(temporary[route.Key].Probes);
            Assert.DoesNotContain(route.Endpoint.Metadata.GetOrderedMetadata<ProducesProblemAttribute>(),
                problem => problem.StatusCode == 501);
        });
    }

    // La matriz general también corre cuando el módulo no está instalado. Acá el 404 debe ser del pedido.
    [Fact]
    public async Task Installed_helpdesk_rejects_foreign_requests_and_conversations_without_effects()
    {
        using var host = HelpdeskTestHost.Installed(factory);
        var a = await PersonAsync(host);
        var b = await PersonAsync(host);
        using var actor = a.Client;
        using var author = b.Client;
        var world = new World(factory)
        {
            OrganizationA = await HelpdeskRequestPersistenceTests.EnableAsync(host, actor, a.Account, "Soporte A"),
            OrganizationB = await HelpdeskRequestPersistenceTests.EnableAsync(host, author, b.Account, "Soporte B"),
            OwnerB = b.Account,
            PersonalB = b.Personal,
            OperatorB = await OperatorAccountAsync(),
        };
        await SeedHelpdeskAsync(world, host.Services);
        await AssertIncidentAccessAsync(host, world, author);
        using var own = await HelpdeskRequestPersistenceTests.SubmitAsync(actor, Guid.NewGuid().ToString("N"), "Falla propia");
        Assert.Equal(HttpStatusCode.Accepted, own.StatusCode);
        var ownId = (await own.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("id").GetGuid();
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(actor, "GET", $"{HelpdeskRequests}/{ownId}/messages", null)).Status);
        var path = $"{HelpdeskRequests}/{world.B("helpdesk-request")}";
        var detail = await author.GetFromJsonAsync<JsonElement>(path, Ct);
        Assert.Equal(world.B("helpdesk-resolution"), detail.GetProperty("resolution").GetGuid());
        Assert.Equal(world.ForeignText["helpdesk-version"], detail.GetProperty("version").GetRawText());
        var page = await author.GetFromJsonAsync<JsonElement>(path + "/messages", Ct);
        Assert.Equal(world.OrganizationMark, Assert.Single(page.GetProperty("items").EnumerateArray()).GetProperty("text").GetString());
        Assert.Equal(world.ForeignText["helpdesk-revision"], page.GetProperty("seenRevision").GetRawText());
        world.ForeignText["helpdesk-receipt"] = page.GetProperty("receipt").GetString()!;
        Assert.False(string.IsNullOrWhiteSpace(world.ForeignText["helpdesk-receipt"]));

        using var manager = HelpdeskIncidentPersistenceTests.Client(host);
        await HelpdeskSettingsPersistenceTests.AuthorizeAsync(host, manager, PlatformPermissions.Helpdesk.Manage);
        var before = await ForeignRowsAsync(world);
        var control = world.Control();
        var cases = new Dictionary<string, RouteCase>();
        AddHelpdeskCases(cases);
        foreach (var (route, item) in cases)
        {
            var method = route[..route.IndexOf(' ', StringComparison.Ordinal)];
            foreach (var build in item.Probes)
            {
                var probe = build(world);
                if (probe.Caller != Caller.Business && !probe.Path.EndsWith("/intervention", StringComparison.Ordinal)) continue;
                var client = probe.Caller == Caller.Business ? actor : manager;
                var (status, body) = await SendAsync(client, method, probe.Path, probe.Body);
                Assert.True(status == HttpStatusCode.NotFound && Code(body) == HelpdeskRequestErrors.NotFoundCode,
                    $"{route}: {(int)status} {Code(body)}");
                Assert.Null(world.Leaks(body, probe.Caller));
                var missing = build(control);
                var absent = await SendAsync(client, method, missing.Path, missing.Body);
                Assert.Equal(status, absent.Status);
                Assert.Equal(Code(body), Code(absent.Body));
            }
        }
        var after = await ForeignRowsAsync(world);
        Assert.All(before, row => Assert.Equal(row.Value, after[row.Key]));
    }

    private static async Task AssertIncidentAccessAsync(WebApplicationFactory<Program> host, World world, HttpClient author)
    {
        var incident = world.B("helpdesk-incident");
        var summary = await author.GetFromJsonAsync<JsonElement>($"{BusinessIncidents}/{incident}", Ct);
        Assert.Equal($"S-{incident:N}", summary.GetProperty("reference").GetString());
        Assert.DoesNotContain(world.OrganizationMark, summary.GetRawText());
        var path = $"{PlatformIncidents}/{incident}";
        Assert.Equal(HttpStatusCode.Forbidden, (await SendAsync(author, "GET", path, null)).Status);
        using var reader = HelpdeskIncidentPersistenceTests.Client(host);
        await HelpdeskSettingsPersistenceTests.AuthorizeAsync(host, reader, PlatformPermissions.Helpdesk.Read);
        var diagnosis = await reader.GetFromJsonAsync<JsonElement>(path, Ct);
        Assert.Equal(world.OrganizationMark, diagnosis.GetProperty("diagnosis").GetProperty("category").GetString());
        var privateId = world.B("helpdesk-request");
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(reader, "GET", $"{PlatformIncidents}/{privateId}", null)).Status);
    }
}
