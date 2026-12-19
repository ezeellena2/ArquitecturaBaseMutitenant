using System.Data.Common;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Identity;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Users;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Seed;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using OpenIddict.Abstractions;
using static OpenIddict.Abstractions.OpenIddictConstants;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Auth;

/// <summary>
/// Comprueba el aislamiento de revocaciones entre sesiones, accesos y organizaciones. Revocar una
/// autorización no debe invalidar sesiones ajenas a su alcance.
/// </summary>
[Collection(ApiTestGroup.Name)]
public sealed class BrowserSessionAuthorizationTests(ApiFactory factory)
{
    [Fact]
    public async Task Revoking_one_browser_session_keeps_the_same_users_other_session_valid()
    {
        var ct = TestContext.Current.CancellationToken;
        using var client = factory.CreateClient();
        await factory.Services.SeedDatabaseAsync(ct);
        await using var scope = factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var unitOfWork = services.GetRequiredService<IUnitOfWork>();
        var store = services.GetRequiredService<IConnectAuthorizationStore>();
        var revoker = services.GetRequiredService<ITokenRevoker>();
        var authorizations = services.GetRequiredService<IOpenIddictAuthorizationManager>();
        var userId = Guid.NewGuid();
        string? firstId = null;
        string? secondId = null;
        var created = await unitOfWork.ExecuteInTransactionAsync(async inner =>
        {
            firstId = await store.CreateAsync(userId, Access.Consumer, null,
                "first-browser-session", "web", [Scopes.OpenId], inner);
            secondId = await store.CreateAsync(userId, Access.Consumer, null,
                "second-browser-session", "web", [Scopes.OpenId], inner);
            return Result.Success();
        }, CommitPolicy.OnSuccess, ct);
        Assert.True(created.IsSuccess);

        var revoked = await unitOfWork.ExecuteInTransactionAsync(async inner =>
        {
            await revoker.RevokeSessionAsync(userId, "first-browser-session", inner);
            return Result.Success();
        }, CommitPolicy.OnSuccess, ct);
        Assert.True(revoked.IsSuccess);

        var first = await authorizations.FindByIdAsync(firstId!, ct);
        var second = await authorizations.FindByIdAsync(secondId!, ct);
        Assert.NotNull(first);
        Assert.NotNull(second);
        Assert.Equal(Statuses.Revoked, await authorizations.GetStatusAsync(first, ct));
        Assert.Equal(Statuses.Valid, await authorizations.GetStatusAsync(second, ct));
    }

    [Fact]
    public async Task Revoking_business_access_keeps_consumer_authorization_valid()
    {
        var ct = TestContext.Current.CancellationToken;
        using var client = factory.CreateClient();
        await factory.Services.SeedDatabaseAsync(ct);
        await using var scope = factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var unitOfWork = services.GetRequiredService<IUnitOfWork>();
        var store = services.GetRequiredService<IConnectAuthorizationStore>();
        var revoker = services.GetRequiredService<ITokenRevoker>();
        var authorizations = services.GetRequiredService<IOpenIddictAuthorizationManager>();
        var userId = Guid.NewGuid();
        string? consumerId = null;
        string? businessId = null;

        await unitOfWork.ExecuteInTransactionAsync(async inner =>
        {
            consumerId = await store.CreateAsync(userId, Access.Consumer, null,
                "same-browser", "web", [Scopes.OpenId], inner);
            businessId = await store.CreateAsync(userId, Access.Business, Guid.NewGuid(),
                "same-browser", "web", [Scopes.OpenId], inner);
            return Result.Success();
        }, CommitPolicy.OnSuccess, ct);

        await unitOfWork.ExecuteInTransactionAsync(async inner =>
        {
            await revoker.RevokeAccessAsync(userId, Access.Business, inner);
            return Result.Success();
        }, CommitPolicy.OnSuccess, ct);

        var consumer = await authorizations.FindByIdAsync(consumerId!, ct);
        var business = await authorizations.FindByIdAsync(businessId!, ct);
        Assert.NotNull(consumer);
        Assert.NotNull(business);
        Assert.Equal(Statuses.Valid, await authorizations.GetStatusAsync(consumer, ct));
        Assert.Equal(Statuses.Revoked, await authorizations.GetStatusAsync(business, ct));
    }

    [Fact]
    public async Task Revoking_tenant_revokes_only_its_authorizations_through_the_tenant_index()
    {
        var ct = TestContext.Current.CancellationToken;
        var lookups = new TenantLookupCapture();
        using var host = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            services.AddDbContext<ApplicationDbContext>(options => options.AddInterceptors(lookups))));
        using var client = host.CreateClient();
        await host.Services.SeedDatabaseAsync(ct);
        await using var scope = host.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var unitOfWork = services.GetRequiredService<IUnitOfWork>();
        var store = services.GetRequiredService<IConnectAuthorizationStore>();
        var revoker = services.GetRequiredService<ITokenRevoker>();
        var authorizations = services.GetRequiredService<IOpenIddictAuthorizationManager>();
        var tenantId = Guid.NewGuid();
        var userId = Guid.NewGuid();
        string[] targetIds = [];
        string? otherId = null;
        string? consumerId = null;

        await unitOfWork.ExecuteInTransactionAsync(async inner =>
        {
            targetIds =
            [
                await store.CreateAsync(userId, Access.Business, tenantId, "target-browser", "web", [Scopes.OpenId], inner),
                await store.CreateAsync(Guid.NewGuid(), Access.Business, tenantId, "colleague-browser", "web", [Scopes.OpenId], inner),
            ];
            otherId = await store.CreateAsync(Guid.NewGuid(), Access.Business, Guid.NewGuid(),
                "other-browser", "web", [Scopes.OpenId], inner);
            consumerId = await store.CreateAsync(userId, Access.Consumer, null, "target-browser", "web", [Scopes.OpenId], inner);
            return Result.Success();
        }, CommitPolicy.OnSuccess, ct);

        await unitOfWork.ExecuteInTransactionAsync(async inner =>
        {
            await revoker.RevokeTenantAsync(tenantId, inner);
            return Result.Success();
        }, CommitPolicy.OnSuccess, ct);

        foreach (var targetId in targetIds)
            Assert.Equal(Statuses.Revoked, await StatusAsync(targetId));
        Assert.Equal(Statuses.Valid, await StatusAsync(otherId!));
        Assert.Equal(Statuses.Valid, await StatusAsync(consumerId!));

        // La búsqueda usa el índice por organización: con el recorrido secuencial apagado, el plan lo nombra.
        var lookup = Assert.Single(lookups.Commands);
        await using var connection = new NpgsqlConnection(factory.AdminConnectionString);
        await connection.OpenAsync(ct);
        await using (var noSequentialScan = new NpgsqlCommand("SET enable_seqscan = off", connection))
            await noSequentialScan.ExecuteNonQueryAsync(ct);
        await using var explain = new NpgsqlCommand("EXPLAIN " + lookup.Sql, connection);
        foreach (var (name, value) in lookup.Parameters) explain.Parameters.AddWithValue(name, value);
        await using var plan = await explain.ExecuteReaderAsync(ct);
        var lines = new List<string>();
        while (await plan.ReadAsync(ct)) lines.Add(plan.GetString(0));
        Assert.Contains(lines, line => line.Contains("IX_OpenIddictAuthorizations_TenantId", StringComparison.Ordinal));

        async Task<string?> StatusAsync(string id) =>
            await authorizations.GetStatusAsync(await authorizations.FindByIdAsync(id, ct) ?? throw new InvalidOperationException(id), ct);
    }

    /// <summary>
    /// KAN-739: otra pestaña o una copia de la cookie que llega después de «Salir» no vuelve a abrir esa sesión del navegador,
    /// ni la pública ni la de Plataforma, y el otro dispositivo de la misma cuenta sigue conectado (sin cambiar el sello).
    /// </summary>
    [Fact]
    public Task A_closed_personal_or_business_session_cannot_create_a_new_authorization() =>
        AssertClosedSessionStaysClosedAsync(Access.Consumer);

    /// <summary>KAN-739: lo mismo con la cookie de Plataforma, que es aparte (ADR 0044).</summary>
    [Fact]
    public Task A_closed_platform_session_cannot_create_a_new_authorization() =>
        AssertClosedSessionStaysClosedAsync(Access.Platform);

    private async Task AssertClosedSessionStaysClosedAsync(Access access)
    {
        var ct = TestContext.Current.CancellationToken;
        using var client = factory.CreateClient();
        await factory.Services.SeedDatabaseAsync(ct);
        var (userId, stamp) = await CreateUserAsync(factory.Services, ct);
        var closedSession = "closed-" + Guid.NewGuid().ToString("N");
        var otherDevice = "other-device-" + Guid.NewGuid().ToString("N");

        var signedOut = await LogoutAsync(factory.Services, userId, closedSession, ct);
        Assert.True(signedOut.IsSuccess);

        var reopened = await CreateAuthorizationAsync(factory.Services, userId, access, closedSession, stamp, ct);
        var other = await CreateAuthorizationAsync(factory.Services, userId, access, otherDevice, stamp, ct);

        // La sesión cerrada no crea una autorización nueva: responde como una cookie que ya no vale.
        Assert.Equal(UserErrors.NotFound.Code, reopened.IsFailure ? reopened.Error.Code : "authorization created");
        Assert.True(other.IsSuccess, other.IsFailure ? other.Error.Code : null);
    }

    /// <summary>
    /// KAN-739: la pestaña B ya validó la cookie y está creando su autorización cuando la pestaña A sale. El cierre espera a
    /// que B termine y revoca también la autorización nueva, aunque corran en dos copias de la Api.
    /// </summary>
    [Fact]
    public async Task Signing_out_while_another_tab_recovers_the_session_revokes_the_new_authorization()
    {
        var ct = TestContext.Current.CancellationToken;
        var gate = new CreationGate();
        using var host = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            var descriptor = Assert.Single(services, item => item.ServiceType == typeof(IConnectAuthorizationStore));
            services.Remove(descriptor);
            services.AddScoped<IConnectAuthorizationStore>(provider => new GatedAuthorizationStore(
                (IConnectAuthorizationStore)ActivatorUtilities.CreateInstance(provider, descriptor.ImplementationType!), gate));
        }));
        using var client = host.CreateClient();
        await host.Services.SeedDatabaseAsync(ct);
        var (userId, stamp) = await CreateUserAsync(host.Services, ct);
        var session = "racing-" + Guid.NewGuid().ToString("N");

        var recovery = CreateAuthorizationAsync(host.Services, userId, Access.Consumer, session, stamp, ct);
        await gate.Created.Task.WaitAsync(TimeSpan.FromSeconds(15), ct);
        var logout = LogoutAsync(host.Services, userId, session, ct);
        // El cierre espera a la autorización en curso; si no la espera, termina antes y la deja afuera.
        await Task.WhenAny(logout, Task.Delay(TimeSpan.FromSeconds(1), ct));
        gate.Release.TrySetResult();

        var created = await recovery;
        Assert.True((await logout).IsSuccess);
        if (created.IsSuccess)
        {
            await using var scope = host.Services.CreateAsyncScope();
            var authorizations = scope.ServiceProvider.GetRequiredService<IOpenIddictAuthorizationManager>();
            var authorization = await authorizations.FindByIdAsync(created.Value, ct);
            Assert.NotNull(authorization);
            Assert.Equal(Statuses.Revoked, await authorizations.GetStatusAsync(authorization, ct));
        }
    }

    private static async Task<(Guid UserId, string Stamp)> CreateUserAsync(IServiceProvider provider, CancellationToken ct)
    {
        await using var scope = provider.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var userId = Guid.Empty;
        var created = await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async inner =>
        {
            userId = (await services.GetRequiredService<IUserRepository>()
                .CreateAsync("Ana", "es-AR", "America/Argentina/Buenos_Aires", inner)).Id;
            return Result.Success();
        }, CommitPolicy.OnSuccess, ct);
        Assert.True(created.IsSuccess);
        return (userId, await services.GetRequiredService<ISignInService>().GetSecurityStampAsync(userId, ct));
    }

    private static async Task<Result> LogoutAsync(IServiceProvider provider, Guid userId, string sessionId, CancellationToken ct)
    {
        await using var scope = provider.CreateAsyncScope();
        var services = scope.ServiceProvider;
        // Salir limpia la continuación de una invitación en la respuesta: la petición es de mentira.
        services.GetRequiredService<IHttpContextAccessor>().HttpContext = new DefaultHttpContext { RequestServices = services };
        return await services.GetRequiredService<IConnectLogoutService>()
            .RevokeAsync(userId, sessionId, authorizationId: null, preserveInvitationContinuation: false, ct);
    }

    private static async Task<Result<string>> CreateAuthorizationAsync(IServiceProvider provider, Guid userId, Access access,
        string sessionId, string stamp, CancellationToken ct)
    {
        await using var scope = provider.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<IConnectAuthorizationService>()
            .CreateAsync(userId, access, null, sessionId, stamp, "web", [Scopes.OpenId], ct);
    }

    private sealed class CreationGate
    {
        public TaskCompletionSource Created { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    }

    /// <summary>Frena la autorización ya creada, con su transacción abierta, hasta que el test la suelta.</summary>
    private sealed class GatedAuthorizationStore(IConnectAuthorizationStore inner, CreationGate gate) : IConnectAuthorizationStore
    {
        public Task<ConnectAuthorizationValidation> LockActiveSessionAsync(Guid userId, Guid? tenantId, string securityStamp,
            CancellationToken cancellationToken) =>
            inner.LockActiveSessionAsync(userId, tenantId, securityStamp, cancellationToken);

        public async Task<string> CreateAsync(Guid userId, Access access, Guid? tenantId, string sessionId, string clientId,
            IReadOnlyCollection<string> scopes, CancellationToken cancellationToken)
        {
            var id = await inner.CreateAsync(userId, access, tenantId, sessionId, clientId, scopes, cancellationToken);
            gate.Created.TrySetResult();
            await gate.Release.Task.WaitAsync(TimeSpan.FromSeconds(15), cancellationToken);
            return id;
        }
    }

    /// <summary>Guarda las lecturas de autorizaciones por organización para comprobar su plan.</summary>
    private sealed class TenantLookupCapture : DbCommandInterceptor
    {
        public List<(string Sql, (string Name, object Value)[] Parameters)> Commands { get; } = [];

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand command,
            CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
        {
            if (command.CommandText.Contains("'tenant_id'", StringComparison.Ordinal))
                Commands.Add((command.CommandText, [.. command.Parameters.Cast<DbParameter>()
                    .Select(parameter => (parameter.ParameterName, parameter.Value ?? DBNull.Value))]));
            return ValueTask.FromResult(result);
        }
    }
}
