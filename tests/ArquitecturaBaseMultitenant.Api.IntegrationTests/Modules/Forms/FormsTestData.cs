using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Auditing;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Features;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Forms;

/// <summary>Lo que arman las pruebas de las rutas de Formularios: el módulo prendido y una organización con su dueño.</summary>
internal static class FormsTestData
{
    internal const string Forms = "/api/organization/forms";
    internal const string Catalogs = "/api/organization/forms/catalogs";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    internal static HttpClient Client(ApiFactory factory) =>
        factory.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });

    /// <summary>Prende <c>forms</c> en la organización, como lo deja Plataforma, con su evento de seguridad.</summary>
    internal static async Task EnableAsync(ApiFactory factory, Guid tenantId)
    {
        using var scope = factory.Services.CreateScope();
        var services = scope.ServiceProvider;
        var saved = await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
        {
            services.GetRequiredService<ITenantFeatureRepository>().Add(
                TenantFeature.Create(tenantId, "forms", true, TenantFeatureSource.Manual, null).Value);
            services.GetRequiredService<ISecurityEventRepository>().Add(SecurityEvent.ForTenantFeatures(AuditActorKind.System,
                Guid.Empty, tenantId, "Forms fixture grant", services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime));
            return Task.FromResult(Result.Success());
        }, CommitPolicy.OnSuccess, Ct);
        Assert.True(saved.IsSuccess, saved.IsFailure ? saved.Error.Code : null);
    }

    /// <summary>Una organización nueva con <c>forms</c> prendido y el cliente de su dueño, que entra como empresa.</summary>
    internal static Task<(HttpClient Client, Guid TenantId, Guid OwnerId)> BusinessAsync(ApiFactory factory, string name) =>
        BusinessAsync(factory, factory, name);

    /// <summary>
    /// Lo mismo con la cuenta en un host propio (por ejemplo, con <see cref="KestrelRequestFeatures"/>): el cliente entra por ese
    /// host y los datos van a la base de <paramref name="factory"/>, la misma.
    /// </summary>
    internal static async Task<(HttpClient Client, Guid TenantId, Guid OwnerId)> BusinessAsync(ApiFactory factory,
        WebApplicationFactory<Program> host, string name)
    {
        var client = host.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        var owner = await AccountJourney.RegisterAsync(host, client, Ct);
        var tenantId = await OrganizationJourney.StageAsync(factory, owner, name + " " + Guid.NewGuid().ToString("N")[..8], Ct);
        await EnableAsync(factory, tenantId);
        await AccountJourney.AuthorizeAsync(client, "business", Ct, tenantId);
        return (client, tenantId, owner.UserId);
    }

    /// <summary>Un catálogo a mano con sus opciones, guardado por el servicio con la organización en el alcance.</summary>
    internal static Task<FormCatalogResponse> CreateManualAsync(ApiFactory factory, Guid tenantId, string name,
        params (string Code, string Text)[] items) => CreateManualAsync(factory, tenantId, name, [], items);

    /// <summary>Lo mismo con sus campos (E13), que nacen sin valores.</summary>
    internal static async Task<FormCatalogResponse> CreateManualAsync(ApiFactory factory, Guid tenantId, string name,
        IReadOnlyList<FormCatalogFieldInput> fields, IReadOnlyList<(string Code, string Text)> items)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        using var tenant = services.GetRequiredService<ITenantScope>().Enter(tenantId);
        var created = await services.GetRequiredService<IFormCatalogService>().CreateAsync(new CreateFormCatalogRequest(name, null,
            FormCatalogSource.Manual, null,
            [.. items.Select((item, index) => new FormCatalogItemInput(null, $"n{index}", item.Code, item.Text, null, null, true))],
            null, null, null, fields), Ct);
        Assert.True(created.IsSuccess, created.IsFailure ? created.Error.Code : null);
        return created.Value.Catalog;
    }

    /// <summary>Un miembro de la organización que entra como empresa, sin roles o con un rol que da solo ese permiso.</summary>
    internal static Task<HttpClient> MemberAsync(ApiFactory factory, Guid tenantId, string? permission) =>
        MemberAsync(factory, tenantId, permission is null ? [] : [permission]);

    /// <summary>Un miembro de la organización que entra como empresa, sin roles o con un rol que da exactamente esos permisos.</summary>
    internal static async Task<HttpClient> MemberAsync(ApiFactory factory, Guid tenantId, params string[] permissions)
    {
        var client = Client(factory);
        var account = await AccountJourney.RegisterAsync(factory, client, Ct);
        var memberId = await OrganizationJourney.AddActiveMemberAsync(factory, tenantId, account.UserId, Ct);
        if (permissions.Length > 0)
        {
            using var scope = factory.Services.CreateScope();
            var services = scope.ServiceProvider;
            using var tenant = services.GetRequiredService<ITenantScope>().Enter(tenantId);
            var saved = await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
            {
                var role = Role.Create("Rol " + Guid.NewGuid().ToString("N")[..8], null, RoleScope.Organization, null, permissions).Value;
                var db = services.GetRequiredService<ApplicationDbContext>();
                db.Add(role);
                db.Add(RoleAssignment.Assign(memberId, role.Id, role.Scope, null, null).Value);
                return Task.FromResult(Result.Success());
            }, CommitPolicy.OnSuccess, Ct);
            Assert.True(saved.IsSuccess, saved.IsFailure ? saved.Error.Code : null);
        }
        await AccountJourney.AuthorizeAsync(client, "business", Ct, tenantId);
        return client;
    }

    /// <summary>
    /// Espera a que <paramref name="count"/> transacciones esperen el advisory lock de esa clave (<c>hashtextextended</c>, como
    /// <c>AcquireAdvisoryLocksAsync</c> y la barrera de archivos): así una prueba sabe que dos pedidos llegaron al lock a la vez.
    /// </summary>
    internal static async Task WaitForLockWaitersAsync(ApiFactory factory, string key, int count)
    {
        await using var connection = new NpgsqlConnection(factory.AdminConnectionString);
        await connection.OpenAsync(Ct);
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        deadline.CancelAfter(TimeSpan.FromSeconds(30));
        while (true)
        {
            await using var command = new NpgsqlCommand("""
                SELECT count(*) FROM pg_locks WHERE locktype = 'advisory' AND NOT granted
                AND database = (SELECT oid FROM pg_database WHERE datname = current_database())
                AND ((classid::bigint << 32) | objid::bigint) = hashtextextended(@key, 0)
                """, connection);
            command.Parameters.AddWithValue("key", key);
            if ((long)(await command.ExecuteScalarAsync(deadline.Token))! >= count) return;
            await Task.Delay(50, deadline.Token);
        }
    }

    /// <summary>
    /// Espera a que un pedido quede esperando una fila de <c>tenant."FormDefinitionStates"</c> que tiene otra transacción: así una
    /// prueba sabe en qué orden toma sus locks.
    /// </summary>
    internal static async Task WaitForFormStateWaiterAsync(ApiFactory factory)
    {
        await using var connection = new NpgsqlConnection(factory.AdminConnectionString);
        await connection.OpenAsync(Ct);
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        deadline.CancelAfter(TimeSpan.FromSeconds(30));
        while (true)
        {
            await using var command = new NpgsqlCommand("""
                SELECT count(*) FROM pg_locks waiting
                WHERE NOT waiting.granted AND waiting.locktype = 'transactionid'
                AND EXISTS (SELECT 1 FROM pg_locks row_lock WHERE row_lock.pid = waiting.pid AND row_lock.locktype = 'tuple'
                    AND row_lock.relation = 'tenant."FormDefinitionStates"'::regclass)
                """, connection);
            if ((long)(await command.ExecuteScalarAsync(deadline.Token))! > 0) return;
            await Task.Delay(50, deadline.Token);
        }
    }

    /// <summary>Toma la fila del estado de un formulario en una transacción propia, como una publicación que todavía no confirmó.</summary>
    internal static async Task<(NpgsqlConnection Connection, NpgsqlTransaction Transaction)> HoldFormStateAsync(ApiFactory factory,
        Guid tenantId, Guid formId, bool fixPrefix = false)
    {
        var connection = new NpgsqlConnection(factory.AdminConnectionString);
        await connection.OpenAsync(Ct);
        var transaction = await connection.BeginTransactionAsync(Ct);
        await using (var scope = new NpgsqlCommand("SELECT set_config('app.tenant_id', @tenant, true)", connection, transaction))
        {
            scope.Parameters.AddWithValue("tenant", tenantId.ToString("D"));
            await scope.ExecuteScalarAsync(Ct);
        }

        await using var command = new NpgsqlCommand(fixPrefix
            ? """UPDATE tenant."FormDefinitionStates" SET "PrefixLockedAtUtc" = now() WHERE "TenantId" = @tenant AND "DefinitionId" = @form"""
            : """SELECT 1 FROM tenant."FormDefinitionStates" WHERE "TenantId" = @tenant AND "DefinitionId" = @form FOR UPDATE""",
            connection, transaction);
        command.Parameters.AddWithValue("tenant", tenantId);
        command.Parameters.AddWithValue("form", formId);
        Assert.Equal(1, fixPrefix ? await command.ExecuteNonQueryAsync(Ct) : (int)(await command.ExecuteScalarAsync(Ct))!);
        return (connection, transaction);
    }

    /// <summary>Toma el advisory lock de esa clave en una transacción propia, que lo tiene hasta que se confirma o se descarta.</summary>
    internal static async Task<(NpgsqlConnection Connection, NpgsqlTransaction Transaction)> HoldLockAsync(ApiFactory factory, string key)
    {
        var connection = new NpgsqlConnection(factory.AdminConnectionString);
        await connection.OpenAsync(Ct);
        var transaction = await connection.BeginTransactionAsync(Ct);
        await using var command = new NpgsqlCommand("SELECT pg_advisory_xact_lock(hashtextextended(@key, 0))", connection, transaction);
        command.Parameters.AddWithValue("key", key);
        await command.ExecuteNonQueryAsync(Ct);
        return (connection, transaction);
    }
}
