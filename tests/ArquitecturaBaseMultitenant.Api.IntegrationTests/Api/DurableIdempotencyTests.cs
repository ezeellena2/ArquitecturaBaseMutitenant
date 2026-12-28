using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.TestFeatures.Idempotency;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Services.Auth;
using ArquitecturaBaseMultitenant.Domain.Platform;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Idempotency;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Settings;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Infrastructure.BackgroundJobs;
using ArquitecturaBaseMultitenant.Infrastructure.Idempotency;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Api;

/// <summary>
/// ADR 0077 §3 (KAN-457): comprueba el motor común de idempotencia <c>DurableReference</c> en el núcleo:
/// commit/rollback atómico en la misma UoW, replay <c>200</c>/<c>201</c>/<c>202</c> aun después de borrar la reserva global,
/// <c>422</c> por cuerpo o ruta distintos, <c>409</c> en vuelo, revalidación de permisos y existencia (<c>403</c>/<c>404</c>),
/// aislamiento <c>FORCE RLS</c> y limpieza por vencimiento en <see cref="IdempotencyCleanupJob"/>.
/// </summary>
[Collection(ApiTestGroup.Name)]
public sealed class DurableIdempotencyTests(ApiFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Rollback_discards_the_binding_and_a_confirmed_commit_replays_201_200_and_202_even_after_transport_key_deletion()
    {
        using var client = CreateClient();
        var (userId, tenantId) = await ProvisionBusinessOwnerAsync(client, "Idempotencia durable atómica");

        var (gateId, gate) = DurableProbeRegistry.CreateIdentifiedGate();
        var key = Guid.CreateVersion7();

        // 1. Si la UoW revierte, no queda vínculo durable ni reserva completada; reintentar con la misma clave ejecuta.
        using (var rolledBack = await SendAsync(
                   client,
                   "/test/durable-idempotency/business/created",
                   new DurableProbeHttpRequest(gateId, "Fallido", Rollback: true),
                   key))
        {
            Assert.Equal(HttpStatusCode.BadRequest, rolledBack.StatusCode);
        }

        Assert.Equal(0, gate.Executions);
        Assert.Equal(0L, await CountTenantBindingsByKeyAsync(tenantId, key));

        // 2. El reintento con la misma clave confirma la entidad y el vínculo en la misma transacción (201 + Location).
        DurableProbeResponse createdPayload;
        Uri? createdLocation;
        using (var firstCreated = await SendAsync(
                   client,
                   "/test/durable-idempotency/business/created",
                   new DurableProbeHttpRequest(gateId, "Confirmado"),
                   key))
        {
            Assert.Equal(HttpStatusCode.Created, firstCreated.StatusCode);
            Assert.False(firstCreated.Headers.Contains("Idempotent-Replayed"));
            createdLocation = firstCreated.Headers.Location;
            createdPayload = (await firstCreated.Content.ReadFromJsonAsync<DurableProbeResponse>(Ct))!;
            Assert.Equal(new Uri($"/test/durable-idempotency/items/{createdPayload.Id:D}", UriKind.Relative), createdLocation);
        }

        Assert.Equal(1, gate.Executions);
        Assert.Equal(1L, await CountTenantBindingsByKeyAsync(tenantId, key));

        // Borramos la fila de transporte en platform.IdempotencyKeys (simulando vencimiento de 24 h o pérdida de Complete):
        // el vínculo durable en tenant.DurableIdempotencyBindings sigue respondiendo replay y 422 sin volver a ejecutar.
        await DeleteTransportReservationAsync(key);

        using (var replayedCreated = await SendAsync(
                   client,
                   "/test/durable-idempotency/business/created",
                   new DurableProbeHttpRequest(gateId, "Confirmado"),
                   key))
        {
            Assert.Equal(HttpStatusCode.Created, replayedCreated.StatusCode);
            Assert.Equal("true", replayedCreated.Headers.GetValues("Idempotent-Replayed").Single());
            Assert.Equal(createdLocation, replayedCreated.Headers.Location);
            var replayedPayload = (await replayedCreated.Content.ReadFromJsonAsync<DurableProbeResponse>(Ct))!;
            Assert.Equal(createdPayload.Id, replayedPayload.Id);
            Assert.Equal("Confirmado", replayedPayload.Name);
        }

        Assert.Equal(1, gate.Executions);

        // 3. Misma clave con otro cuerpo u otra ruta devuelve 422 Request.IdempotencyKeyReused desde el vínculo durable.
        using (var differentBody = await SendAsync(
                   client,
                   "/test/durable-idempotency/business/created",
                   new DurableProbeHttpRequest(gateId, "Otro cuerpo"),
                   key))
        {
            Assert.Equal(HttpStatusCode.UnprocessableEntity, differentBody.StatusCode);
            Assert.Equal("Request.IdempotencyKeyReused", await ErrorCodeAsync(differentBody));
        }

        using (var differentRoute = await SendAsync(
                   client,
                   "/test/durable-idempotency/business/created-alternate",
                   new DurableProbeHttpRequest(gateId, "Confirmado"),
                   key))
        {
            Assert.Equal(HttpStatusCode.UnprocessableEntity, differentRoute.StatusCode);
            Assert.Equal("Request.IdempotencyKeyReused", await ErrorCodeAsync(differentRoute));
        }

        // 4. Replay 200 OK y 202 Accepted (sin cuerpo) también reconstruyen estado y cuerpo tras expirar el transporte.
        var okKey = Guid.CreateVersion7();
        var (okGateId, okGate) = DurableProbeRegistry.CreateIdentifiedGate();
        using var firstOk = await SendAsync(
            client,
            "/test/durable-idempotency/business/ok",
            new DurableProbeHttpRequest(okGateId, "Respuesta 200"),
            okKey);
        Assert.Equal(HttpStatusCode.OK, firstOk.StatusCode);
        await DeleteTransportReservationAsync(okKey);

        using var replayedOk = await SendAsync(
            client,
            "/test/durable-idempotency/business/ok",
            new DurableProbeHttpRequest(okGateId, "Respuesta 200"),
            okKey);
        Assert.Equal(HttpStatusCode.OK, replayedOk.StatusCode);
        Assert.Equal("true", replayedOk.Headers.GetValues("Idempotent-Replayed").Single());
        Assert.Equal(1, okGate.Executions);

        var acceptedKey = Guid.CreateVersion7();
        var (acceptedGateId, acceptedGate) = DurableProbeRegistry.CreateIdentifiedGate();
        using var firstAccepted = await SendAsync(
            client,
            "/test/durable-idempotency/business/accepted",
            new DurableProbeHttpRequest(acceptedGateId, "Respuesta 202"),
            acceptedKey);
        Assert.Equal(HttpStatusCode.Accepted, firstAccepted.StatusCode);
        await DeleteTransportReservationAsync(acceptedKey);

        using var replayedAccepted = await SendAsync(
            client,
            "/test/durable-idempotency/business/accepted",
            new DurableProbeHttpRequest(acceptedGateId, "Respuesta 202"),
            acceptedKey);
        Assert.Equal(HttpStatusCode.Accepted, replayedAccepted.StatusCode);
        Assert.Equal("true", replayedAccepted.Headers.GetValues("Idempotent-Replayed").Single());
        Assert.Equal(string.Empty, await replayedAccepted.Content.ReadAsStringAsync(Ct));
        Assert.Equal(1, acceptedGate.Executions);
        _ = userId;
    }

    [Fact]
    public async Task In_flight_returns_409_and_replay_revalidates_current_permission_403_and_target_existence_404()
    {
        using var ownerClient = CreateClient();
        var (ownerUserId, tenantId) = await ProvisionBusinessOwnerAsync(ownerClient, "Idempotencia durable permisos");

        // 1. Mientras el primer pedido está en vuelo, un segundo pedido con la misma clave recibe 409 Request.InProgress.
        var (blockedGateId, blockedGate) = DurableProbeRegistry.CreateIdentifiedGate(blocked: true);
        var inFlightKey = Guid.CreateVersion7();
        var body = new DurableProbeHttpRequest(blockedGateId, "En vuelo");

        var firstTask = SendAsync(ownerClient, "/test/durable-idempotency/business/created", body, inFlightKey);
        await blockedGate.Started.Task.WaitAsync(TimeSpan.FromSeconds(15), Ct);
        try
        {
            using var concurrent = await SendAsync(ownerClient, "/test/durable-idempotency/business/created", body, inFlightKey);
            Assert.Equal(HttpStatusCode.Conflict, concurrent.StatusCode);
            Assert.Equal("Request.InProgress", await ErrorCodeAsync(concurrent));
        }
        finally
        {
            blockedGate.Release.TrySetResult();
        }

        using var completed = await firstTask;
        Assert.Equal(HttpStatusCode.Created, completed.StatusCode);
        var created = (await completed.Content.ReadFromJsonAsync<DurableProbeResponse>(Ct))!;

        // 2. Agregamos un segundo miembro con un rol propio que tiene Permissions.Roles.Read, ejecuta su operación durable
        //    y luego pierde el permiso: el replay responde 403 Forbidden sin devolver el payload anterior.
        using var memberClient = CreateClient();
        var memberAccount = await AccountJourney.RegisterAsync(factory, memberClient, Ct);
        var memberId = await OrganizationJourney.AddActiveMemberAsync(factory, tenantId, memberAccount.UserId, Ct);
        Guid customRoleId;
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var services = scope.ServiceProvider;
            using var entered = services.GetRequiredService<ITenantScope>().Enter(tenantId);
            var context = services.GetRequiredService<ApplicationDbContext>();
            var role = Role.Create("Lector temporal", null, RoleScope.Organization, null, [Permissions.Roles.Read]).Value;
            customRoleId = role.Id;
            await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(
                ct =>
                {
                    context.Roles.Add(role);
                    context.RoleAssignments.Add(RoleAssignment.Assign(memberId, role.Id, RoleScope.Organization, null, null).Value);
                    return Task.FromResult(Result.Success());
                },
                CommitPolicy.OnSuccess,
                Ct);
        }

        await AccountJourney.AuthorizeAsync(memberClient, "business", Ct);
        var memberKey = Guid.CreateVersion7();
        var (memberGateId, memberGate) = DurableProbeRegistry.CreateIdentifiedGate();
        var memberBody = new DurableProbeHttpRequest(memberGateId, "Con permiso inicial");

        DurableProbeResponse memberCreated;
        using (var initial = await SendAsync(memberClient, "/test/durable-idempotency/business/created", memberBody, memberKey))
        {
            Assert.Equal(HttpStatusCode.Created, initial.StatusCode);
            memberCreated = (await initial.Content.ReadFromJsonAsync<DurableProbeResponse>(Ct))!;
        }

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var services = scope.ServiceProvider;
            using var entered = services.GetRequiredService<ITenantScope>().Enter(tenantId);
            var context = services.GetRequiredService<ApplicationDbContext>();
            await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(
                async ct =>
                {
                    var assignment = await context.RoleAssignments
                        .SingleAsync(row => row.MemberId == memberId && row.RoleId == customRoleId, ct);
                    context.RoleAssignments.Remove(assignment);
                    return Result.Success();
                },
                CommitPolicy.OnSuccess,
                Ct);
        }

        using (var forbiddenReplay = await SendAsync(memberClient, "/test/durable-idempotency/business/created", memberBody, memberKey))
        {
            Assert.Equal(HttpStatusCode.Forbidden, forbiddenReplay.StatusCode);
        }

        Assert.Equal(1, memberGate.Executions);

        // 3. Si el recurso objetivo se borró, el vínculo técnico conserva la tombstone: otro cuerpo sigue dando 422 y el mismo
        //    pedido devuelve 404 NotFound sin volver a ejecutar el efecto.
        DurableProbeRegistry.Remove(created.Id);
        await DeleteTransportReservationAsync(inFlightKey);

        using (var deletedDifferentBody = await SendAsync(
                   ownerClient,
                   "/test/durable-idempotency/business/created",
                   body with { Name = "Intento con otro cuerpo" },
                   inFlightKey))
        {
            Assert.Equal(HttpStatusCode.UnprocessableEntity, deletedDifferentBody.StatusCode);
        }

        using (var deletedReplay = await SendAsync(ownerClient, "/test/durable-idempotency/business/created", body, inFlightKey))
        {
            Assert.Equal(HttpStatusCode.NotFound, deletedReplay.StatusCode);
        }

        Assert.Equal(1, blockedGate.Executions);
        _ = (ownerUserId, memberCreated);
    }

    [Fact]
    public async Task Force_rls_isolates_tenant_bindings_and_cleanup_job_purges_only_expired_tenant_and_platform_bindings()
    {
        using var clientA = CreateClient();
        var (ownerAUserId, tenantA) = await ProvisionBusinessOwnerAsync(clientA, "Organización A RLS");
        using var clientB = CreateClient();
        var (ownerBUserId, tenantB) = await ProvisionBusinessOwnerAsync(clientB, "Organización B RLS");

        var sharedKey = Guid.CreateVersion7();
        var (gateAId, _) = DurableProbeRegistry.CreateIdentifiedGate();
        var (gateBId, _) = DurableProbeRegistry.CreateIdentifiedGate();

        using var createdA = await SendAsync(
            clientA,
            "/test/durable-idempotency/business/created",
            new DurableProbeHttpRequest(gateAId, "De A"),
            sharedKey);
        Assert.Equal(HttpStatusCode.Created, createdA.StatusCode);

        // La misma clave en otra organización no choca ni reproduce la de A.
        using var createdB = await SendAsync(
            clientB,
            "/test/durable-idempotency/business/created",
            new DurableProbeHttpRequest(gateBId, "De B"),
            sharedKey);
        Assert.Equal(HttpStatusCode.Created, createdB.StatusCode);
        Assert.False(createdB.Headers.Contains("Idempotent-Replayed"));

        // RLS forzada en PostgreSQL sobre tenant."DurableIdempotencyBindings" y trigger prevent_tenant_change.
        await using (var runtime = new NpgsqlConnection(factory.RuntimeConnectionString))
        {
            await runtime.OpenAsync(Ct);
            await using (var withoutTenant = new NpgsqlCommand(
                             "SELECT count(*) FROM tenant.\"DurableIdempotencyBindings\"",
                             runtime))
            {
                Assert.Equal(0L, (long)(await withoutTenant.ExecuteScalarAsync(Ct))!);
            }

            await using (var setTenantB = new NpgsqlCommand(
                             "SELECT set_config('app.tenant_id', @tenant, false)",
                             runtime))
            {
                setTenantB.Parameters.AddWithValue("tenant", tenantB.ToString("D"));
                await setTenantB.ExecuteScalarAsync(Ct);
            }

            await using (var visibleInB = new NpgsqlCommand(
                             "SELECT \"TenantId\" FROM tenant.\"DurableIdempotencyBindings\"",
                             runtime))
            {
                await using var reader = await visibleInB.ExecuteReaderAsync(Ct);
                var seenTenants = new List<Guid>();
                while (await reader.ReadAsync(Ct))
                {
                    seenTenants.Add(reader.GetGuid(0));
                }

                Assert.All(seenTenants, seen => Assert.Equal(tenantB, seen));
            }
        }

        await using (var admin = new NpgsqlConnection(factory.AdminConnectionString))
        {
            await admin.OpenAsync(Ct);
            await using var tx = await admin.BeginTransactionAsync(Ct);
            await using (var setA = new NpgsqlCommand("SELECT set_config('app.tenant_id', @tenant, true)", admin, tx))
            {
                setA.Parameters.AddWithValue("tenant", tenantA.ToString("D"));
                await setA.ExecuteScalarAsync(Ct);
            }

            await using var mutateTenant = new NpgsqlCommand(
                "UPDATE tenant.\"DurableIdempotencyBindings\" SET \"TenantId\" = @other WHERE \"TenantId\" = @current",
                admin,
                tx);
            mutateTenant.Parameters.AddWithValue("other", tenantB);
            mutateTenant.Parameters.AddWithValue("current", tenantA);
            var pgError = await Assert.ThrowsAsync<PostgresException>(() => mutateTenant.ExecuteNonQueryAsync(Ct));
            Assert.Contains("Tenant columns cannot be changed", pgError.MessageText, StringComparison.Ordinal);
            await tx.RollbackAsync(Ct);
        }

        // Purga por vencimiento en IdempotencyCleanupJob (descubrimiento SECURITY DEFINER + platform).
        var activeUtc = factory.Services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
        var expiredUtc = activeUtc.AddDays(-35);
        var expiredTenantKey = Guid.CreateVersion7();
        var activeTenantKey = Guid.CreateVersion7();
        var expiredPlatformKey = Guid.CreateVersion7();
        var activePlatformKey = Guid.CreateVersion7();

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var services = scope.ServiceProvider;
            var context = services.GetRequiredService<ApplicationDbContext>();
            var work = services.GetRequiredService<IUnitOfWork>();

            await work.ExecuteInTransactionAsync(
                ct =>
                {
                    context.PlatformDurableIdempotencyBindings.AddRange(
                        PlatformDurableIdempotencyBinding.Create(ownerAUserId, expiredPlatformKey, "test:durable-platform", "/p", "H1", Guid.CreateVersion7(), expiredUtc),
                        PlatformDurableIdempotencyBinding.Create(ownerAUserId, activePlatformKey, "test:durable-platform", "/p", "H2", Guid.CreateVersion7(), activeUtc));
                    return Task.FromResult(Result.Success());
                },
                CommitPolicy.OnSuccess,
                Ct);

            using (services.GetRequiredService<ITenantScope>().Enter(tenantA))
            {
                await work.ExecuteInTransactionAsync(
                    ct =>
                    {
                        context.DurableIdempotencyBindings.AddRange(
                            DurableIdempotencyBinding.Create(ownerAUserId, expiredTenantKey, "test:durable-created", "/t", "H1", Guid.CreateVersion7(), expiredUtc),
                            DurableIdempotencyBinding.Create(ownerAUserId, activeTenantKey, "test:durable-created", "/t", "H2", Guid.CreateVersion7(), activeUtc));
                        return Task.FromResult(Result.Success());
                    },
                    CommitPolicy.OnSuccess,
                    Ct);
            }
        }

        // Un vencido de A tomado por otra transacción se saltea. Que el almacén de claves falle no frena a los demás carriles, y la
        // corrida informa la falla.
        var lockedKey = Guid.CreateVersion7();
        var expiredOfB = Guid.CreateVersion7();
        await InsertExpiredBindingAsync(tenantA, ownerAUserId, lockedKey, expiredUtc);
        await InsertExpiredBindingAsync(tenantB, ownerBUserId, expiredOfB, expiredUtc);
        await using (var locking = new NpgsqlConnection(factory.AdminConnectionString))
        {
            await locking.OpenAsync(Ct);
            await using var transaction = await locking.BeginTransactionAsync(Ct);
            await using (var take = new NpgsqlCommand("""
                SELECT set_config('app.tenant_id', @tenant, true);
                SELECT 1 FROM tenant."DurableIdempotencyBindings" WHERE "TenantId" = @id AND "Key" = @key FOR UPDATE
                """, locking, transaction))
            {
                take.Parameters.AddWithValue("tenant", tenantA.ToString("D"));
                take.Parameters.AddWithValue("id", tenantA);
                take.Parameters.AddWithValue("key", lockedKey);
                await take.ExecuteNonQueryAsync(Ct);
            }

            var unreachable = new IdempotencyStore("Host=127.0.0.1;Port=1;Database=x;Username=x;Password=x;Timeout=2", TimeProvider.System);
            var job = ActivatorUtilities.CreateInstance<IdempotencyCleanupJob>(factory.Services, unreachable);
            var result = await job.RunAsync(Ct);
            Assert.Equal(JobRunOutcome.Partial, result.Outcome);
            Assert.Equal(JobRunReason.ScopesFailed, result.Reason);
            Assert.Equal(1, result.FailedScopes);
            Assert.True(result.Affected >= 1);
        }

        Assert.Equal(1L, await CountTenantBindingsByKeyAsync(tenantA, lockedKey));
        Assert.Equal(0L, await CountTenantBindingsByKeyAsync(tenantB, expiredOfB));

        Assert.Equal(0L, await CountTenantBindingsByKeyAsync(tenantA, expiredTenantKey));
        Assert.Equal(1L, await CountTenantBindingsByKeyAsync(tenantA, activeTenantKey));
        Assert.Equal(1L, await CountTenantBindingsByKeyAsync(tenantB, sharedKey));
        Assert.Equal(0L, await CountPlatformBindingsByKeyAsync(expiredPlatformKey));
        Assert.Equal(1L, await CountPlatformBindingsByKeyAsync(activePlatformKey));
    }

    private async Task InsertExpiredBindingAsync(Guid tenantId, Guid ownerId, Guid key, DateTime createdAtUtc)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        using var entered = services.GetRequiredService<ITenantScope>().Enter(tenantId);
        await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(
            ct =>
            {
                services.GetRequiredService<ApplicationDbContext>().DurableIdempotencyBindings.Add(
                    DurableIdempotencyBinding.Create(ownerId, key, "test:durable-created", "/t", "H", Guid.CreateVersion7(), createdAtUtc));
                return Task.FromResult(Result.Success());
            },
            CommitPolicy.OnSuccess,
            Ct);
    }

    private HttpClient CreateClient() =>
        factory.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });

    private async Task<(Guid UserId, Guid TenantId)> ProvisionBusinessOwnerAsync(
        HttpClient client,
        string name)
    {
        var account = await AccountJourney.RegisterAsync(factory, client, Ct);
        var tenant = Tenant.CreateBusiness(name, requiresApproval: false);
        Assert.True(tenant.Activate().IsSuccess);

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var services = scope.ServiceProvider;
            using var entered = services.GetRequiredService<ITenantScope>().Enter(tenant.Id);
            await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(
                ct =>
                {
                    services.GetRequiredService<TenantSpaceProvisioner>().Stage(
                        tenant,
                        TenantSettings.Create("es-AR", "America/Argentina/Buenos_Aires", "ARS"),
                        [account.UserId]);
                    return Task.FromResult(Result.Success());
                },
                CommitPolicy.OnSuccess,
                Ct);
        }

        await AccountJourney.AuthorizeAsync(client, "business", Ct);
        return (account.UserId, tenant.Id);
    }

    private static async Task<HttpResponseMessage> SendAsync(
        HttpClient client,
        string path,
        DurableProbeHttpRequest body,
        Guid key)
    {
        using var message = new HttpRequestMessage(HttpMethod.Post, path)
        {
            Content = JsonContent.Create(body),
        };
        message.Headers.Add("Idempotency-Key", key.ToString("D"));
        return await client.SendAsync(message, Ct);
    }

    private async Task DeleteTransportReservationAsync(Guid key)
    {
        await using var connection = new NpgsqlConnection(factory.AdminConnectionString);
        await connection.OpenAsync(Ct);
        await using var command = new NpgsqlCommand(
            "DELETE FROM platform.\"IdempotencyKeys\" WHERE \"Key\" = @key",
            connection);
        command.Parameters.AddWithValue("key", key);
        await command.ExecuteNonQueryAsync(Ct);
    }

    private async Task<long> CountTenantBindingsByKeyAsync(Guid tenantId, Guid key)
    {
        await using var connection = new NpgsqlConnection(factory.AdminConnectionString);
        await connection.OpenAsync(Ct);
        await using var tx = await connection.BeginTransactionAsync(Ct);
        await using (var setTenant = new NpgsqlCommand("SELECT set_config('app.tenant_id', @tenant, true)", connection, tx))
        {
            setTenant.Parameters.AddWithValue("tenant", tenantId.ToString("D"));
            await setTenant.ExecuteScalarAsync(Ct);
        }

        await using var count = new NpgsqlCommand(
            "SELECT count(*) FROM tenant.\"DurableIdempotencyBindings\" WHERE \"TenantId\" = @tenant AND \"Key\" = @key",
            connection,
            tx);
        count.Parameters.AddWithValue("tenant", tenantId);
        count.Parameters.AddWithValue("key", key);
        var rows = (long)(await count.ExecuteScalarAsync(Ct))!;
        await tx.CommitAsync(Ct);
        return rows;
    }

    private async Task<long> CountPlatformBindingsByKeyAsync(Guid key)
    {
        await using var connection = new NpgsqlConnection(factory.AdminConnectionString);
        await connection.OpenAsync(Ct);
        await using var count = new NpgsqlCommand(
            "SELECT count(*) FROM platform.\"PlatformDurableIdempotencyBindings\" WHERE \"Key\" = @key",
            connection);
        count.Parameters.AddWithValue("key", key);
        return (long)(await count.ExecuteScalarAsync(Ct))!;
    }

    private static async Task<string?> ErrorCodeAsync(HttpResponseMessage response)
    {
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Ct));
        return json.RootElement.TryGetProperty("code", out var code) ? code.GetString() : null;
    }
}
