using ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Helpdesk;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Api.OpenApi;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Tenancy;

/// <summary>Comprueba las lecturas con un pedido privado persistido en la otra organización.</summary>
public sealed partial class RouteIsolationMatrixTests
{
    static partial void InstallHelpdeskForAccessChecks(IWebHostBuilder builder) =>
        builder.ConfigureTestServices(services => services.AddSingleton(new HelpdeskAvailability(true, false)));

    static partial void AddHelpdeskSeed(List<Func<World, Task>> seeds) => seeds.Add(async world =>
    {
        using var host = HelpdeskTestHost.Installed(world.Factory);
        await using var scope = host.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        services.GetRequiredService<ITenantAccessInitializer>().SetFromAccess(world.OrganizationB, TenantKind.Business);
        var member = await services.GetRequiredService<IMemberReader>().FindByUserIdAsync(world.OwnerB.UserId, Ct);
        var row = HelpdeskRequest.Create(world.OwnerB.UserId, member!.PeriodId!.Value, HelpdeskRequestOrigin.Web,
            HelpdeskRequestType.Problem, world.OrganizationMark, "Falla de prueba", HelpdeskVisibility.Private,
            services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime).Value;
        var saved = await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
        {
            services.GetRequiredService<IHelpdeskRequestRepository>().Add(row, HelpdeskParticipant.ForAuthor(row));
            return Task.FromResult(Result.Success());
        }, CommitPolicy.OnSuccess, Ct);
        Assert.True(saved.IsSuccess);
        world.Foreign["helpdesk-request"] = row.Id;
        world.Foreign["helpdesk-capture"] = await ContractExamplePhoto.StoreAsync(services, HelpdeskCapture.Use, "soporte.png",
            fileId => services.GetRequiredService<IHelpdeskRequestRepository>().AddCapture(HelpdeskRequestFile.Create(row.Id, fileId, 0)), Ct);
        world.SeededTables.Add("tenant.HelpdeskRequests");
        world.SeededTables.Add("tenant.HelpdeskRequestFiles");
    });

    static partial void AddHelpdeskCases(Dictionary<string, RouteCase> cases)
    {
        AddRequests("organization", Caller.Business);
        AddRequests("platform", Caller.Platform);

        void AddRequests(string access, Caller caller)
        {
            var path = $"/api/{access}/helpdesk/requests";
            cases[$"GET {path}/{{id:guid}}"] = Foreign(w => new(caller, $"{path}/{w.B("helpdesk-request")}"));
            cases[$"GET {path}/{{id:guid}}/captures/{{fileid:guid}}"] =
                Foreign(w => new(caller, $"{path}/{w.B("helpdesk-request")}/captures/{w.B("helpdesk-capture")}"));
        }
    }

    [Fact]
    public void Helpdesk_details_and_captures_are_implemented_and_have_isolation_probes()
    {
        var temporary = new Dictionary<string, RouteCase>();
        AddHelpdeskCases(temporary);
        var routes = Endpoints().Where(route => temporary.ContainsKey(route.Key)).ToArray();
        Assert.Equal(4, routes.Length);
        Assert.All(routes, route =>
        {
            Assert.NotEmpty(temporary[route.Key].Probes);
            Assert.DoesNotContain(route.Endpoint.Metadata.GetOrderedMetadata<ProducesProblemAttribute>(),
                problem => problem.StatusCode == 501);
        });
    }
}
