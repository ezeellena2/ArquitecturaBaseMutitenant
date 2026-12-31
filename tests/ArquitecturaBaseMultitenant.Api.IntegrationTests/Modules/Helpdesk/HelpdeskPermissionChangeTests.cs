using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Services;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Helpdesk;

/// <summary>Otra copia retira un solo permiso durante la petición. La entrada anterior sigue en Redis.</summary>
[Collection(ApiTestGroup.Name)]
public sealed class HelpdeskPermissionChangeTests(ApiFactory factory)
{
    private const string Requests = "/api/organization/helpdesk/requests";
    private const string Title = "Asunto reservado";
    private const string Detail = "Detalle confidencial";
    private const string Reply = "Mensaje privado";
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(20);
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public enum Operation { S1List, S1Detail, S2Messages, S2Delete }

    [Theory]
    [InlineData(Operation.S1List, true, HttpStatusCode.Forbidden)]
    [InlineData(Operation.S1List, false, HttpStatusCode.OK)]
    [InlineData(Operation.S1Detail, true, HttpStatusCode.NotFound)]
    [InlineData(Operation.S1Detail, false, HttpStatusCode.OK)]
    [InlineData(Operation.S2Messages, true, HttpStatusCode.NotFound)]
    [InlineData(Operation.S2Messages, false, HttpStatusCode.OK)]
    [InlineData(Operation.S2Delete, true, HttpStatusCode.Forbidden)]
    [InlineData(Operation.S2Delete, false, HttpStatusCode.NoContent)]
    public async Task Permission_is_checked_again_before_delivery_or_deletion(Operation operation, bool revoke, HttpStatusCode expected)
    {
        var deleting = operation == Operation.S2Delete;
        string[] permissions = deleting
            ? [Permissions.Helpdesk.ReadAll, Permissions.Helpdesk.Delete]
            : [Permissions.Roles.Read, Permissions.Helpdesk.ReadAll];
        var permission = deleting ? Permissions.Helpdesk.Delete : Permissions.Helpdesk.ReadAll;
        await new HelpdeskPermissionChange(factory).RunAsync(permissions, revoke ? permission : null,
            (_, services, author) => SeedAsync(services, author), async pending =>
            {
                var scenario = pending.Data;
                var path = $"{Requests}/{scenario.Request}";
                var detail = await pending.Actor.GetFromJsonAsync<JsonElement>(path, Ct);
                var version = detail.GetProperty("version").GetUInt32();
                Assert.Equal(deleting, detail.GetProperty("can").GetProperty("delete").GetBoolean());
                using var result = deleting
                    ? await DeleteWhileLockedAsync(pending.Services, pending.Actor, scenario, $"{path}?version={version}", pending.WhileHeld)
                    : await pending.ReadAsync(operation switch
                    {
                        Operation.S1List => Requests,
                        Operation.S1Detail => path,
                        _ => $"{path}/messages",
                    });
                await AssertStorageAsync(pending.Services, scenario, version, present: !deleting || revoke);
                Assert.Equal(expected, result.StatusCode);
                if (!deleting) await AssertContentAsync(result, operation, revoke);
            });
    }

    [Theory]
    [InlineData(Operation.S1List, true, HttpStatusCode.Forbidden)]
    [InlineData(Operation.S1List, false, HttpStatusCode.OK)]
    [InlineData(Operation.S1Detail, true, HttpStatusCode.NotFound)]
    [InlineData(Operation.S1Detail, false, HttpStatusCode.OK)]
    public async Task Private_content_requires_read_all_after_the_final_member_read(Operation operation, bool revoke, HttpStatusCode expected)
    {
        await new HelpdeskPermissionChange(factory).RunAsync([Permissions.Helpdesk.Request, Permissions.Helpdesk.ReadAll],
            revoke ? Permissions.Helpdesk.ReadAll : null, (_, services, author) => SeedAsync(services, author), async pending =>
            {
                var path = operation == Operation.S1List ? Requests : $"{Requests}/{pending.Data.Request}";
                using var result = await pending.ReadAsync(path);
                await AssertContentAsync(result, operation, revoke);
                Assert.Equal(expected, result.StatusCode);
            }, holdFinalMember: true);
    }

    private static async Task AssertContentAsync(HttpResponseMessage result, Operation operation, bool denied)
    {
        var body = await result.Content.ReadAsStringAsync(Ct);
        if (denied)
        {
            Assert.DoesNotContain(Title, body);
            Assert.DoesNotContain(Detail, body);
            Assert.DoesNotContain(Reply, body);
            Assert.DoesNotContain("totalCount", body);
            Assert.DoesNotContain("receipt", body);
        }
        else
        {
            Assert.Contains(operation switch
            {
                Operation.S1List => Title,
                Operation.S1Detail => Detail,
                _ => Reply,
            }, body);
        }
    }

    private static async Task<HttpResponseMessage> DeleteWhileLockedAsync(IServiceProvider root, HttpClient actor,
        HelpdeskPermissionChange.Scenario scenario, string path, Func<Task> whileHeld)
    {
        await using var scope = HelpdeskPermissionChange.Open(root, scenario.Tenant);
        var services = scope.ServiceProvider;
        Task<HttpResponseMessage>? deleting = null;
        var held = await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
        {
            var repository = services.GetRequiredService<IHelpdeskRetentionRepository>();
            Assert.Single(await repository.LockAsync([scenario.Request], true, ct));
            var db = services.GetRequiredService<ApplicationDbContext>();
            var holder = ((NpgsqlConnection)db.Database.GetDbConnection()).ProcessID;
            deleting = actor.DeleteAsync(path, Ct);
            using var wait = CancellationTokenSource.CreateLinkedTokenSource(ct);
            wait.CancelAfter(Timeout);
            while (!deleting.IsCompleted)
            {
                await using var observer = root.CreateAsyncScope();
                var monitor = observer.ServiceProvider.GetRequiredService<ApplicationDbContext>();
                if (await monitor.Database.SqlQuery<bool>($"""
                    SELECT EXISTS (SELECT FROM pg_stat_activity WHERE datname = current_database()
                        AND {holder} = ANY(pg_blocking_pids(pid))) AS "Value"
                    """).SingleAsync(wait.Token))
                {
                    await whileHeld();
                    return Result.Success();
                }
                await Task.Delay(TimeSpan.FromMilliseconds(30), wait.Token);
            }
            throw new InvalidOperationException("El borrado no esperó el bloqueo del pedido.");
        }, CommitPolicy.OnSuccess, Ct);
        Assert.True(held.IsSuccess);
        return await deleting!;
    }

    // Los tres GET resuelven al autor después de leer la lista, el detalle o los mensajes del pedido.

    private static async Task<Guid> SeedAsync(IServiceProvider services, Guid author)
    {
        var member = await services.GetRequiredService<IMemberReader>().FindByUserIdAsync(author, Ct);
        var period = member!.PeriodId!.Value;
        var now = services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime.AddMinutes(-3);
        var request = HelpdeskRequest.Create(author, period, HelpdeskRequestOrigin.Web, HelpdeskRequestType.Problem,
            Title, Detail, HelpdeskVisibility.Private, now).Value;
        var key = request.Id.ToString("N")[^14..];
        Assert.True(request.LinkTicket(key, "SOP-" + key, now));
        var reply = HelpdeskMessage.Reply(request, author, period, Reply, now).Value;
        Assert.True(reply.BeginPost());
        Assert.True(reply.Acknowledge(reply.Id, "1"));
        Assert.True(request.ApplyStatus(HelpdeskRequestStatus.Resolved, now.AddSeconds(1)));
        var fact = request.RecordFact(HelpdeskFactKind.Resolution, "status:1", now.AddSeconds(1));
        var saved = await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
        {
            services.GetRequiredService<IHelpdeskRequestRepository>().Add(request, HelpdeskParticipant.ForAuthor(request));
            services.GetRequiredService<ApplicationDbContext>().AddRange(reply, fact);
            return Task.FromResult(Result.Success());
        }, CommitPolicy.OnSuccess, Ct);
        Assert.True(saved.IsSuccess);
        Assert.True((await services.GetRequiredService<IHelpdeskInboxService>().PublishAsync(request.Id, Ct)).IsSuccess);
        return request.Id;
    }

    private static async Task AssertStorageAsync(IServiceProvider root, HelpdeskPermissionChange.Scenario scenario, uint version, bool present)
    {
        await using var scope = HelpdeskPermissionChange.Open(root, scenario.Tenant);
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var id = scenario.Request;
        var current = await db.Set<HelpdeskRequest>().AsNoTracking().SingleOrDefaultAsync(row => row.Id == id, Ct);
        Assert.Equal(present, current is not null);
        if (present) Assert.Equal(version, current!.Version);
        Assert.Equal(present, await db.Set<HelpdeskTicket>().AnyAsync(row => row.Id == id, Ct));
        Assert.Equal(present, await db.Set<HelpdeskMessage>().AnyAsync(row => row.RequestId == id, Ct));
        Assert.Equal(present, await db.Set<HelpdeskParticipant>().AnyAsync(row => row.RequestId == id, Ct));
        Assert.Equal(present, await db.Set<HelpdeskFact>().AnyAsync(row => row.RequestId == id, Ct));
    }
}
