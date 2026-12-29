using Aspire.Hosting.DevTunnels;
using System.Security.Cryptography;

// Orquesta Postgres, API y front para desarrollo; el recorrido E2E usa una base y correo pickup aislados.
var builder = DistributedApplication.CreateBuilder(args);

var isolatedE2e = Environment.GetEnvironmentVariable("MT_E2E_ISOLATED") == "1";
var sandbox = builder.UseFileSandbox(isolatedE2e);
var ephemeral = isolatedE2e || sandbox;
// La corrida efímera nunca lee parámetros guardados de Development.
var postgresPassword = ephemeral
    ? builder.AddParameter("e2e-postgres-password", Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)), secret: true)
    : builder.AddParameter("postgres-password", secret: true);
var ownerPassword = ephemeral
    ? builder.AddParameter("e2e-owner-password", Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)), secret: true)
    : builder.AddParameter("mt-owner-password", secret: true);
var runtimePassword = ephemeral
    ? builder.AddParameter("e2e-app-password", Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)), secret: true)
    : builder.AddParameter("mt-app-password", secret: true);
// ADR 0052: Redis es la caché compartida. En desarrollo la clave se genera una vez y queda en los user-secrets del AppHost.
var redisPassword = ephemeral
    ? builder.AddParameter("e2e-redis-password", Convert.ToHexString(RandomNumberGenerator.GetBytes(32)), secret: true)
    : builder.AddParameter("redis-password", new GenerateParameterDefault { MinLength = 32, Special = false },
        secret: true, persist: true);
var issuer = "https://localtest.me:5174/";

var postgres = builder.AddPostgres("postgres", password: postgresPassword, port: sandbox ? null : isolatedE2e ? 5435 : 5434);
if (!ephemeral)
{
    postgres.WithDataVolume("arquitecturabase-multitenant-pgdata")
        .WithLifetime(ContainerLifetime.Persistent);
}

var cache = builder.AddRedis("cache", password: redisPassword);
if (!ephemeral)
{
    cache.WithDataVolume("arquitecturabase-multitenant-redisdata")
        .WithLifetime(ContainerLifetime.Persistent);
}

var endpoint = postgres.Resource.PrimaryEndpoint;
// Docker publica el puerto solo en 127.0.0.1. Con "localhost", Windows prueba antes ::1 y tarda unos 2 s en rechazarlo
// por cada conexión nueva; el chequeo de la base corta a los 2 s y quedaba siempre en Unhealthy.
var host = endpoint.Property(EndpointProperty.IPV4Host);
var port = endpoint.Property(EndpointProperty.Port);
var postgresBootstrap = builder.AddConnectionString("postgres-bootstrap",
    ReferenceExpression.Create($"Host={host};Port={port};Database=postgres;Username=postgres;Password={postgresPassword}"));
var appDbAdmin = builder.AddConnectionString("appdb-admin",
    ReferenceExpression.Create($"Host={host};Port={port};Database=appdb;Username=mt_owner;Password={ownerPassword}"));
var appDb = builder.AddConnectionString("appdb",
    ReferenceExpression.Create($"Host={host};Port={port};Database=appdb;Username=mt_app;Password={runtimePassword}"));

// La prueba aislada levanta el proyecto real sin Vite, túnel ni los puertos y volúmenes de desarrollo.
if (sandbox)
{
    var standaloneApi = builder.AddFileSandboxApi(postgres)
        .WithReference(appDb).WithReference(appDbAdmin).WithReference(postgresBootstrap).WithReference(cache)
        .WaitFor(postgres).WaitFor(cache);
    builder.AddRabbitMqDispatch(standaloneApi, postgres, sandbox);
    builder.Build().Run();
    return;
}

var front = builder.AddFront(issuer, isolatedE2e);

if (isolatedE2e)
{
    var businessEmail = Environment.GetEnvironmentVariable("MT_E2E_BUSINESS_EMAIL")
        ?? throw new InvalidOperationException("MT_E2E_BUSINESS_EMAIL is required for the isolated E2E run.");
    var pickupDirectory = Environment.GetEnvironmentVariable("MT_E2E_PICKUP_DIR")
        ?? throw new InvalidOperationException("MT_E2E_PICKUP_DIR is required for the isolated E2E run.");
    var readyFile = Environment.GetEnvironmentVariable("MT_E2E_READY_FILE")
        ?? throw new InvalidOperationException("MT_E2E_READY_FILE is required for the isolated E2E run.");
    if (!Path.IsPathFullyQualified(pickupDirectory) || !Path.IsPathFullyQualified(readyFile))
        throw new InvalidOperationException("The isolated E2E paths must be absolute.");
    var setupProject = Path.GetFullPath(Path.Combine(builder.AppHostDirectory, "..", "..", "tools",
        "ArquitecturaBaseMultitenant.RealE2ESetup", "ArquitecturaBaseMultitenant.RealE2ESetup.csproj"));
    // La misma herramienta hospeda la API real Testing y prepara E7 en ese mismo IServiceProvider/base.
    var api = builder.AddExecutable("api", "dotnet", builder.AppHostDirectory,
            "run", "--project", setupProject, "--no-build", "--no-launch-profile", "--", "--recorrido-host")
        .WithReference(appDb).WithReference(appDbAdmin).WithReference(postgresBootstrap).WithReference(cache)
        .WithEnvironment("ASPNETCORE_ENVIRONMENT", "Testing")
        .WithEnvironment("DOTNET_ENVIRONMENT", "Testing")
        .WithEnvironment("MT_E2E_ISOLATED", "1")
        .WithEnvironment("MT_E2E_MENU_WHATSAPP", Environment.GetEnvironmentVariable("MT_E2E_MENU_WHATSAPP") == "1" ? "1" : "0")
        .WithEnvironment("MT_E2E_BUSINESS_EMAIL", businessEmail)
        .WithEnvironment("MT_E2E_PICKUP_DIR", pickupDirectory)
        .WithEnvironment("MT_E2E_READY_FILE", readyFile)
        .WithHttpsEndpoint(port: 7280, env: "MT_E2E_API_PORT", isProxied: false)
        .WaitFor(postgres).WaitFor(cache);
    front.WithReference(api.GetEndpoint("https")).WaitFor(api);
}
else
{
    var api = builder.AddProject<Projects.ArquitecturaBaseMultitenant_Api>("api")
        .WithEnvironment("Authentication__Issuer", issuer)
        .WithReference(appDb).WithReference(appDbAdmin).WithReference(postgresBootstrap).WithReference(cache)
        .WaitFor(postgres).WaitFor(cache);
    if (!bool.TryParse(builder.Configuration["FileDispatch:Enabled"], out var dispatch) || dispatch)
        builder.AddRabbitMqDispatch(api, postgres, sandbox);
    front.WithReference(api).WaitFor(api);
    // Copiado de ArquitecturaBase: el túnel local expone sólo HTTPS de la API para Meta.
    if (bool.TryParse(builder.Configuration["DevTunnel:Enabled"], out var enabled) && enabled)
    {
        var options = new DevTunnelOptions { Region = DevTunnelRegion.BrazilSouth };
        var id = builder.Configuration["DevTunnel:TunnelId"];
        builder.AddDevTunnel("tunnel", tunnelId: string.IsNullOrWhiteSpace(id) ? null : id, options: options)
            .WithReference(api.GetEndpoint("https"), allowAnonymous: true);
    }
}

builder.Build().Run();
