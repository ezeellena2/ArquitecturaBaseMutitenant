using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.IdentityModel.Tokens;
using Npgsql;
using OpenIddict.Server;
using System.Security.Cryptography;
using ArquitecturaBaseMultitenant.Infrastructure.Modules.Forms;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.TestFeatures.Idempotency;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.TestFeatures.Isolation;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Idempotency;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using Testcontainers.PostgreSql;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;

/// <summary>
/// Hospeda la API de integración sobre su propia base, copiada de la plantilla del PostgreSQL compartido de la corrida
/// (<see cref="SharedPostgres"/>), y el Redis compartido. La base ya trae roles, migraciones y esquema de aislamiento; la
/// fábrica suma el correo pickup para probar HTTP, persistencia y RLS sin usar Development.
/// </summary>
public sealed class ApiFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    // Las claves de OpenIddict, una vez por proceso. En «Testing» cada host generaba dos RSA de 4096 bits (las efímeras, en su
    // primer pedido), y la corrida levanta cientos de hosts. Cada host importa su copia: no comparten el objeto RSA.
    private static readonly Lazy<RSAParameters> TokenEncryptionKey = new(CreateRsaKey);
    private static readonly Lazy<RSAParameters> TokenSigningKey = new(CreateRsaKey);

    private readonly PostgreSqlContainer? _postgres;
    private readonly IsolatedDatabaseConnections? _external;
    private readonly string _ownerPassword = SharedPostgres.OwnerPassword;
    private readonly string _runtimePassword = SharedPostgres.RuntimePassword;
    private readonly string _pickupDirectory = Path.Combine(Path.GetFullPath(Path.GetTempPath()),
        $"mt-tests-{Guid.NewGuid():N}");
    private string? _sharedDatabase;
    private Type? OmittedModuleDataSeed { get; init; }

    public ApiFactory()
    {
        ClientOptions.BaseAddress = new Uri("https://localhost");
    }

    /// <summary>
    /// Con un PostgreSQL propio y su base <c>appdb</c>, para la prueba que cambia los roles del servidor, crea bases con
    /// nombre fijo o corre el bootstrap sobre una base externa: en el compartido tocaría a las fábricas que corren a la vez.
    /// Como fixture de clase va envuelta en <see cref="OwnServerFixture"/>.
    /// </summary>
    public static ApiFactory WithOwnServer() =>
        new(new PostgreSqlBuilder("postgres:18.3").WithDatabase("postgres").Build());

    internal static ApiFactory WithStatementStatistics() =>
        new(new PostgreSqlBuilder("postgres:18.3").WithDatabase("postgres")
            .WithCommand("-c", "shared_preload_libraries=pg_stat_statements").Build());

    private ApiFactory(PostgreSqlContainer postgres)
    {
        _postgres = postgres;
        ClientOptions.BaseAddress = new Uri("https://localhost");
    }

    /// <summary>
    /// Prepara datos con la API actual sin sembrar el catálogo que protege la migración posterior de entidades bancarias.
    /// </summary>
    internal static ApiFactory ForMigrationBeforeBankEntities(bool backgroundJobs = true) => new()
    {
        OmittedModuleDataSeed = typeof(FormBankEntitySeed),
        BackgroundJobs = backgroundJobs,
    };

    public static ApiFactory ForIsolatedDatabase(IsolatedDatabaseConnections external) => new(external);

    private ApiFactory(IsolatedDatabaseConnections external)
    {
        ArgumentNullException.ThrowIfNull(external);
        external.Validate();
        _external = external;
        ClientOptions.BaseAddress = new Uri("https://localhost");
    }

    public string BootstrapConnectionString => _external?.Bootstrap ?? new NpgsqlConnectionStringBuilder(ServerConnectionString)
    {
        Database = "postgres",
    }.ConnectionString;

    /// <summary>
    /// La base de esta fábrica: <c>appdb</c> en un servidor propio o externo, y su copia de la plantilla en el compartido.
    /// Una conexión de superusuario a la base de la prueba sale de <see cref="BootstrapConnectionString"/> con este nombre.
    /// </summary>
    public string DatabaseName => _external is not null || _postgres is not null
        ? "appdb"
        : _sharedDatabase ?? throw new InvalidOperationException("InitializeAsync creates the factory database.");

    public string AdminConnectionString => _external?.Admin ?? RoleConnectionString("mt_owner", _ownerPassword);

    public string RuntimeConnectionString => _external?.Runtime ?? RoleConnectionString("mt_app", _runtimePassword);

    public string ConnectionString => RuntimeConnectionString;

    /// <summary>
    /// Con <c>false</c> el host arranca sin <see cref="IHostedService"/>: ningún trabajo de fondo corre con el reloj real
    /// sobre la base o los archivos de esta fábrica, y la prueba llama a mano la pasada que mide (<see cref="ManualJobsFixture"/>).
    /// </summary>
    public bool BackgroundJobs { get; init; } = true;

    /// <summary>
    /// La caché compartida (ADR 0052): el recorrido aislado usa el Redis efímero de su AppHost; las pruebas, el de la
    /// corrida, donde la identidad de cada base separa sus entradas de las de otro fixture.
    /// </summary>
    public string CacheConnectionString =>
        _external is not null && Environment.GetEnvironmentVariable("ConnectionStrings__cache") is { Length: > 0 } isolated
            ? isolated
            : SharedRedis.ConnectionStringAsync().GetAwaiter().GetResult();

    public ValueTask InitializeAsync() => InitializeDatabaseAsync(TestContext.Current.CancellationToken);

    public async ValueTask InitializeDatabaseAsync(CancellationToken ct)
    {
        if (_external is null && _postgres is null)
        {
            _sharedDatabase ??= await SharedPostgres.CreateDatabaseAsync(ct);
            return;
        }

        if (_postgres is not null) await _postgres.StartAsync(ct);
        await DatabaseBootstrapExtensions.BootstrapAsync(
            BootstrapConnectionString,
            AdminConnectionString,
            RuntimeConnectionString,
            ct);

        if (_postgres is not null)
        {
            await using var connection = new NpgsqlConnection(AdminConnectionString);
            await IsolationSchema.ApplyAsync(connection, ct);
        }
    }

    public override async ValueTask DisposeAsync()
    {
        try
        {
            await base.DisposeAsync();
            if (_postgres is not null) await _postgres.DisposeAsync();
            if (_sharedDatabase is not null) await SharedPostgres.DropDatabaseAsync(_sharedDatabase);
        }
        finally
        {
            if (Directory.Exists(_pickupDirectory))
            {
                var target = Path.GetFullPath(_pickupDirectory);
                var parent = Path.GetDirectoryName(target);
                if (string.Equals(parent?.TrimEnd(Path.DirectorySeparatorChar),
                        Path.GetFullPath(Path.GetTempPath()).TrimEnd(Path.DirectorySeparatorChar),
                        StringComparison.OrdinalIgnoreCase)
                    && Path.GetFileName(target).StartsWith("mt-tests-", StringComparison.Ordinal))
                    Directory.Delete(target, recursive: true);
            }
        }
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing").IsolateHangfire();
        // Aísla los hosts Development de Phone personal; una fixture puede sobrescribirlo explícitamente.
        builder.UseSetting("Seed:PlatformOwner:Phone", string.Empty);
        builder.UseSetting("Email:Delivery", "PickupDirectory");
        builder.UseSetting("WhatsApp:PhoneNumberId", string.Empty);
        // Desde la E11 la cola de entrada sirve a cualquier número: cada prueba la procesa a mano, sin que otro host compita.
        builder.UseSetting("Messaging:Outbox:DrainInBackground", "false");
        builder.UseSetting("WhatsApp:ProcessInboundInBackground", "false");
        // Los hosts auxiliares de preparación no ejecutan turnos de otro host con configuración/proveedor propios.
        builder.UseSetting("Assistant:TurnWorkerEnabled", "false");
        builder.UseSetting("Forms:PublicationWorkerEnabled", "false");
        builder.UseSetting("Forms:ActionWorkerEnabled", "false");
        builder.UseSetting("Authentication:Google:ClientId", string.Empty);
        builder.UseSetting("Authentication:Google:ClientSecret", string.Empty);
        // Como Development: cada registro se construye al arrancar, así una dependencia sin registrar rompe la suite
        // entera. ValidateScopes queda apagado porque hay pruebas que leen servicios scoped desde la raíz.
        builder.UseDefaultServiceProvider(options => options.ValidateOnBuild = true);
        builder.UseSetting("ConnectionStrings:postgres-bootstrap", BootstrapConnectionString);
        builder.UseSetting("ConnectionStrings:appdb-admin", AdminConnectionString);
        builder.UseSetting("ConnectionStrings:appdb", RuntimeConnectionString);
        builder.UseSetting("ConnectionStrings:cache", CacheConnectionString);
        builder.UseSetting("Authentication:Issuer", "https://localhost:5174/");
        builder.UseSetting("Authentication:LoginCode:HashKey",
            Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)));
        builder.UseSetting("Authentication:PlatformRecovery:HashKey",
            Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)));
        // La suite comparte la IP del TestServer entre casos; las pruebas de cuotas fijan las suyas en una base y un
        // ambiente de Redis propios (E9).
        foreach (var (key, value) in TestRateLimits.Settings) builder.UseSetting(key, value);
        foreach (var (key, value) in TestMessageQuotas.Settings) builder.UseSetting(key, value);
        builder.UseSetting("Email:PickupDirectory", _pickupDirectory);
        // La consola de las pruebas no imprime cada comando SQL de EF: con la suite entera junta cientos de megas y
        // `dotnet test` se queda sin memoria al armar la salida. Los tests que miran el SQL usan sus interceptores.
        builder.UseSetting("Logging:Console:LogLevel:Microsoft.EntityFrameworkCore.Database.Command", "Warning");
        builder.UseSetting("Files:RootPath", Path.Combine(_pickupDirectory, "private-files"));
        builder.UseSetting("Queues:TypeLoadMode", "Dynamic");
        builder.UseSetting("Authentication:Clients:Web:RedirectUris:0", "https://localhost:5174/auth/callback");
        builder.UseSetting("Authentication:Clients:Web:PostLogoutRedirectUris:0", "https://localhost:5174/");
        builder.UseSetting("Authentication:Clients:Web:PostLogoutRedirectUris:1", "https://localhost:5174/invitacion");
        builder.ConfigureLogging(logging => logging.ClearProviders().AddConsole());
        // En «Testing» las claves del proceso reemplazan a las efímeras de OpenIddict, que así nunca llegan a generarse.
        builder.ConfigureTestServices(services => services.AddOptions<OpenIddictServerOptions>()
            .Configure<IHostEnvironment>((options, environment) =>
            {
                if (!environment.IsEnvironment("Testing")) return;
                options.EncryptionCredentials.Clear();
                options.SigningCredentials.Clear();
                options.EncryptionCredentials.Add(new EncryptingCredentials(ImportRsaKey(TokenEncryptionKey.Value),
                    SecurityAlgorithms.RsaOAEP, SecurityAlgorithms.Aes256CbcHmacSha512));
                options.SigningCredentials.Add(new SigningCredentials(ImportRsaKey(TokenSigningKey.Value),
                    SecurityAlgorithms.RsaSha256));
            }));
        if (OmittedModuleDataSeed is { } omitted)
        {
            builder.ConfigureTestServices(services =>
            {
                services.Remove(services.Single(registration =>
                    registration.ServiceType == typeof(IModuleDataSeedContributor) && registration.ImplementationType == omitted));
                // ForMigrationBeforeBankEntities prepara datos para versiones que todavía no tenían la cola outbox.
                // Mantener las filas de negocio sin generar avisos modernos al crear las cuentas de la prueba.
                // Los sobres explícitos y las guardas de Down sobre las colas reales siguen intactos.
                services.AddScoped(_ => new Lazy<IMessageQueue?>(() => null));
            });
        }
        if (!BackgroundJobs)
        {
            builder.ConfigureTestServices(RemoveNonWolverineHostedServices);
        }
        if (_external is null)
            builder.ConfigureTestServices(services =>
            {
                services.AddScoped<IDurableIdempotencyContributor, DurableCreatedProbeContributor>();
                services.AddScoped<IDurableIdempotencyContributor, DurableOkProbeContributor>();
                services.AddScoped<IDurableIdempotencyContributor, DurableAcceptedProbeContributor>();
                services.AddScoped<IDurableIdempotencyContributor, DurablePlatformProbeContributor>();
                services.AddControllers().ConfigureApplicationPartManager(parts =>
                    parts.ApplicationParts.Add(new TestControllerApplicationPart()));
            });
    }

    internal static void RemoveNonWolverineHostedServices(IServiceCollection services)
    {
        for (var index = services.Count - 1; index >= 0; index--)
        {
            if (services[index].ServiceType == typeof(IHostedService) && !IsWolverineHostedService(services[index]))
            {
                services.RemoveAt(index);
            }
        }
    }

    private static bool IsWolverineHostedService(ServiceDescriptor descriptor)
    {
        if (IsWolverineOrJasperFxType(descriptor.ImplementationType)
            || IsWolverineOrJasperFxType(descriptor.ImplementationInstance?.GetType())
            || IsWolverineOrJasperFxType(descriptor.ImplementationFactory?.Method.ReturnType)
            || IsWolverineOrJasperFxType(descriptor.ImplementationFactory?.Method.DeclaringType))
        {
            return true;
        }

        if (descriptor.ImplementationFactory?.Target is { } target)
        {
            var targetType = target.GetType();
            if (IsWolverineOrJasperFxType(targetType))
            {
                return true;
            }

            foreach (var field in targetType.GetFields(
                         System.Reflection.BindingFlags.Instance
                         | System.Reflection.BindingFlags.Public
                         | System.Reflection.BindingFlags.NonPublic))
            {
                if (IsWolverineOrJasperFxType(field.FieldType))
                {
                    return true;
                }

                if (field.GetValue(target) is Delegate innerDelegate
                    && (IsWolverineOrJasperFxType(innerDelegate.Method.ReturnType)
                        || IsWolverineOrJasperFxType(innerDelegate.Method.DeclaringType)
                        || IsWolverineOrJasperFxType(innerDelegate.Target?.GetType())))
                {
                    return true;
                }
            }
        }

        return false;
    }

    private static bool IsWolverineOrJasperFxType(Type? type)
    {
        if (type is null)
        {
            return false;
        }

        if (type.Namespace is { } ns
            && (ns.StartsWith("Wolverine", StringComparison.Ordinal)
                || ns.StartsWith("JasperFx", StringComparison.Ordinal)))
        {
            return true;
        }

        if (type.IsGenericType)
        {
            foreach (var argument in type.GetGenericArguments())
            {
                if (IsWolverineOrJasperFxType(argument))
                {
                    return true;
                }
            }
        }

        return false;
    }

    private static RSAParameters CreateRsaKey()
    {
        using var rsa = RSA.Create(2048);
        return rsa.ExportParameters(includePrivateParameters: true);
    }

    private static RsaSecurityKey ImportRsaKey(RSAParameters parameters)
    {
        var rsa = RSA.Create();
        rsa.ImportParameters(parameters);
        return new RsaSecurityKey(rsa);
    }

    private string ServerConnectionString => _postgres?.GetConnectionString() ?? SharedPostgres.ServerConnectionString;

    private string RoleConnectionString(string role, string password) =>
        new NpgsqlConnectionStringBuilder(ServerConnectionString)
        {
            Database = DatabaseName,
            Username = role,
            Password = password,
        }.ConnectionString;
}
