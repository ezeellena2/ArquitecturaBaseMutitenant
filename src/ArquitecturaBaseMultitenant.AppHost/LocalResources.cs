using System.Security.Cryptography;
using Aspire.Hosting.JavaScript;

/// <summary>
/// El front, RabbitMQ y la Api del laboratorio de archivos, armados aparte para que <c>AppHost.cs</c> se lea como la lista de lo
/// que se levanta. Acá se decide qué cambia entre el entorno de todos los días y uno descartable.
/// </summary>
internal static class LocalResources
{
    internal static string IsolatedSetupProject(string appHostDirectory, string pickupDirectory, string readyFile)
    {
        if (!Path.IsPathFullyQualified(pickupDirectory) || !Path.IsPathFullyQualified(readyFile))
            throw new InvalidOperationException("The isolated E2E paths must be absolute.");
        return Path.GetFullPath(Path.Combine(appHostDirectory, "..", "..", "tools",
            "ArquitecturaBaseMultitenant.RealE2ESetup", "ArquitecturaBaseMultitenant.RealE2ESetup.csproj"));
    }

    internal static IResourceBuilder<ViteAppResource> AddFront(
        this IDistributedApplicationBuilder builder, string issuer, bool isolatedE2e)
    {
        return builder.AddViteApp("front", "../../../ArquitecturaBaseMutitenantFront")
            .WithNpm()
            .WithEnvironment("MT_E2E_ISOLATED", isolatedE2e ? "1" : "0")
            .WithEnvironment("VITE_AUTH_ISSUER", issuer)
            .WithHttpsEndpoint(port: 5174, env: "PORT", isProxied: false)
            .WithHttpsDeveloperCertificate()
            // El panel arma los links con localhost, pero el front solo reconoce el host del issuer: con localhost
            // muestra «Esta página no está disponible». El otro endpoint, el que agrega AddViteApp, Vite no lo atiende.
            .WithUrls(context =>
            {
                foreach (var url in context.Urls)
                {
                    if (url.Endpoint?.EndpointName == "https") url.Url = issuer;
                    else url.DisplayLocation = UrlDisplayLocation.DetailsOnly;
                }
            });
    }

    internal static bool UseFileSandbox(this IDistributedApplicationBuilder builder, bool isolatedE2e)
    {
        var sandbox = bool.TryParse(builder.Configuration["FileDispatch:Sandbox"], out var standalone) && standalone;
        if (sandbox && isolatedE2e) throw new InvalidOperationException("Choose either the file sandbox or isolated E2E.");
        return sandbox;
    }

    internal static IResourceBuilder<ProjectResource> AddFileSandboxApi(
        this IDistributedApplicationBuilder builder, IResourceBuilder<PostgresServerResource> postgres)
    {
        postgres.WithImageTag("18.3").WithArgs("-c", "max_connections=50", "-c", "reserved_connections=12",
            "-c", "shared_preload_libraries=pg_stat_statements");
        var directory = Path.Combine(Path.GetTempPath(), "mt-dispatch-" + Guid.NewGuid().ToString("N"));
        return builder.AddProject<Projects.ArquitecturaBaseMultitenant_Api>("api", launchProfileName: null)
            .WithHttpEndpoint()
            .WithEnvironment("DOTNET_ENVIRONMENT", "Development")
            .WithEnvironment("ASPNETCORE_ENVIRONMENT", "Development")
            .WithEnvironment("APPDATA", directory)
            .WithEnvironment("HOME", directory)
            .WithEnvironment("USERPROFILE", directory)
            .WithEnvironment("Files__RootPath", Path.Combine(directory, "files"))
            .WithEnvironment("Email__Delivery", "PickupDirectory")
            .WithEnvironment("Email__PickupDirectory", Path.Combine(directory, "mail"))
            .WithEnvironment("Seed__PlatformOwner__Email", "owner@example.invalid")
            .WithEnvironment("Seed__PlatformOwner__FirstName", "Prueba")
            .WithEnvironment("Seed__PlatformOwner__LastName", "Local")
            .WithEnvironment("Authentication__LoginCode__HashKey", Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)))
            .WithEnvironment("Authentication__PlatformRecovery__HashKey", Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)));
    }

    internal static void AddRabbitMqDispatch(this IDistributedApplicationBuilder builder,
        IResourceBuilder<ProjectResource> project, IResourceBuilder<PostgresServerResource> postgres, bool sandbox)
    {
        var endpoint = postgres.Resource.PrimaryEndpoint;
        var host = endpoint.Property(EndpointProperty.IPV4Host);
        var port = endpoint.Property(EndpointProperty.Port);
        var random = new GenerateParameterDefault { MinLength = 32, Special = false };
        var brokerPassword = builder.AddParameter("file-broker-password", random, secret: true, persist: !sandbox);
        var publisherPassword = builder.AddParameter("file-publisher-password", random, secret: true, persist: !sandbox);
        var receiverPassword = builder.AddParameter("file-receiver-password", random, secret: true, persist: !sandbox);
        // En Aspire y en Docker se ve como RabbitMQ y trae su panel web. La conexión sigue siendo `file-broker`, la que lee la Api.
        var broker = builder.AddRabbitMQ("rabbitmq", password: brokerPassword).WithImageTag("4.4")
            .WithManagementPlugin(port: sandbox ? null : 15672)
            .WithUrlForEndpoint("management", url => url.DisplayText = "Panel de RabbitMQ")
            .WithUrlForEndpoint("tcp", url => url.DisplayLocation = UrlDisplayLocation.DetailsOnly)
            .WithContainerRuntimeArgs("--hostname=mt-file-broker");
        if (!sandbox)
            // Aspire arma el nodo con el nombre del recurso, y las colas se guardan por nodo. Sin fijar el de siempre, el volumen
            // que ya existe arrancaría vacío.
            broker.WithContainerName("arquitecturabase-multitenant-rabbitmq")
                .WithDataVolume("arquitecturabase-multitenant-rabbitdata").WithLifetime(ContainerLifetime.Persistent)
                .WithEnvironment("RABBITMQ_NODENAME", "file-broker@localhost");

        var publisher = builder.AddConnectionString("file-publisher",
            ReferenceExpression.Create($"Host={host};Port={port};Database=appdb;Username=file_publisher;Password={publisherPassword}"));
        var receiver = builder.AddConnectionString("file-receiver",
            ReferenceExpression.Create($"Host={host};Port={port};Database=appdb;Username=file_receiver;Password={receiverPassword}"));
        project.WithReference(broker, "file-broker").WithReference(publisher).WithReference(receiver)
            .WithEnvironment("FileDispatch__Enabled", "true")
            .WithEnvironment("FileDispatch__Origin", "local")
            .WithEnvironment("FileDispatch__LocalCutover", builder.Configuration["FileDispatch:LocalCutover"] ?? "true")
            .WithEnvironment("FileDispatch__AdditionalQueues", builder.Configuration["FileDispatch:AdditionalQueues"] ?? string.Empty)
            .WaitFor(broker);
    }
}
