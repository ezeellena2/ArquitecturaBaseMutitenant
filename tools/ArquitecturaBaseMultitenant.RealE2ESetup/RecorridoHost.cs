using System.Globalization;
using System.Net;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.TestFeatures.Recorrido;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.TestFeatures.WhatsAppBrowser;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.TestFeatures.AssistantBrowser;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.TestFeatures.Carga;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Seed;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace ArquitecturaBaseMultitenant.RealE2ESetup;

/// <summary>Una API Testing real, preparación E7 y control E8 sobre el PostgreSQL efímero de Aspire.</summary>
internal static class RecorridoHost
{
    private static void ConfigureChannels(IWebHostBuilder builder)
    {
        RecorridoWhatsAppModule.Configure(builder);
        RecorridoAssistantModule.Configure(builder);
        if (Environment.GetEnvironmentVariable("MT_E2E_MENU_WHATSAPP") == "1")
            builder.ConfigureTestServices(RecorridoWhatsAppModule.EnableMenu);
    }

    public static async Task<int> RunAsync(Email email, string readyFile, CancellationToken ct)
    {
        if (Environment.GetEnvironmentVariable("MT_E2E_ISOLATED") != "1")
            throw new InvalidOperationException("Unified host requires isolated mode.");
        RecorridoPaths.Validate(readyFile);
        var pickup = Required("MT_E2E_PICKUP_DIR");
        if (!string.Equals(Path.GetFullPath(pickup), Path.GetDirectoryName(Path.GetFullPath(readyFile)), StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Pickup and control must share the owned temporary workspace.");
        var connections = new IsolatedDatabaseConnections(Required("ConnectionStrings__postgres-bootstrap"),
            Required("ConnectionStrings__appdb-admin"), Required("ConnectionStrings__appdb"));
        var port = int.Parse(Required("MT_E2E_API_PORT"), CultureInfo.InvariantCulture);
        if (port is <= 0 or > 65535) throw new InvalidOperationException("Invalid isolated API port.");
        var repository = new DirectoryInfo(AppContext.BaseDirectory);
        while (repository is not null && !File.Exists(Path.Combine(repository.FullName, "ArquitecturaBaseMultitenant.slnx"))) repository = repository.Parent;
        if (repository is null) throw new InvalidOperationException("Repository root missing.");

        await using var factory = ApiFactory.ForIsolatedDatabase(connections);
        await factory.InitializeDatabaseAsync(ct);
        // E12: las lecturas de las opciones que hace la API, para el EXPLAIN del E2E de Catálogos (FormsCommand).
        var formsCapture = new FormsItemCapture();
        await using var app = RecorridoApiHost.Configure(factory, repository.FullName, pickup, builder =>
        {
            ConfigureChannels(builder);
            // Verificación de catalogo-y-reportes: el modelo falso también pide un reporte y dice qué datasets recibió.
            builder.ConfigureTestServices(ReportScenario.Configure);
            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<IStructuredDocumentReader>();
                services.AddScoped<IStructuredDocumentReader, RecorridoDocumentReader>();
                services.RemoveAll<IPublicOrigin>();
                services.AddSingleton<IPublicOrigin, E2EPublicOrigin>();
                services.AddDbContext<ApplicationDbContext>(options => options.AddInterceptors(formsCapture));
            });
        });
        using var certificate = CreateCertificate();
        app.UseKestrel(options => options.Listen(IPAddress.Loopback, port, listen => listen.UseHttps(certificate)));
        using var startup = app.CreateClient();
        using var handler = new HttpClientHandler
        {
            ServerCertificateCustomValidationCallback = (_, peer, _, _) => peer?.GetCertHashString() == certificate.GetCertHashString(),
        };
        using var client = new HttpClient(handler) { BaseAddress = new Uri($"https://localhost:{port}/") };
        await app.Services.SeedDatabaseAsync(ct);
        var prepared = await E7Preparation.PrepareAsync(app.Services, email, ct);
        var bridge = new WhatsAppFileBridge(app.Services, readyFile, isolated: true);
        var assistant = new AssistantFileBridge(app.Services, readyFile, isolated: true);
        var quota = new RecorridoInvitationQuota(app.Services);
        var forms = new FormsCommand(formsCapture, client, factory.AdminConnectionString);
        var reports = new ReportsCommand(app.Services);
        // E18, KAN-728: la prueba de carga manual; cada operador ingresa con su propio cliente y sus cookies.
        using var load = new LoadCommand(app.Services, () => new HttpClientHandler
        {
            ServerCertificateCustomValidationCallback = (_, peer, _, _) => peer?.GetCertHashString() == certificate.GetCertHashString(),
        }, new Uri($"https://localhost:{port}/"), LoadVolumeSeeder.SuperuserConnectionString(factory));
        await using (var marker = new FileStream(readyFile, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            await marker.FlushAsync(ct);
        while (!ct.IsCancellationRequested)
        {
            await Task.Delay(TimeSpan.FromMilliseconds(250), ct);
            // B-4: una orden que falla le contesta su rechazo a quien la pidió; el host y la API siguen.
            await PrivateCommandGuard.RunAsync(readyFile, "legal", () => LegalVersionCommand.TryExecuteAsync(app.Services, readyFile, ct), ct);
            await PrivateCommandGuard.RunAsync(readyFile, "invitations",
                () => InvitationCommand.TryExecuteAsync(app.Services, readyFile, prepared.BusinessId, prepared.UserId, ct), ct);
            await PrivateCommandGuard.RunAsync(readyFile, "platform",
                () => PlatformCommand.TryExecuteAsync(app.Services, readyFile, prepared.BusinessId, prepared.UserId, ct), ct);
            await PrivateCommandGuard.RunAsync(readyFile, "legacy-session", () => LegacyBrowserSessionCommand.TryExecuteAsync(app.Services, readyFile, ct), ct);
            await PrivateCommandGuard.RunAsync(readyFile, "login-code", () => LoginCodeCommand.TryExecuteAsync(app.Services, readyFile, ct), ct);
            await PrivateCommandGuard.RunAsync(readyFile, "recent-proof", () => RecentProofCommand.TryExecuteAsync(app.Services, readyFile, ct), ct);
            await PrivateCommandGuard.RunAsync(readyFile, "whatsapp", () => bridge.TryExecuteAsync(client, ct), ct);
            await PrivateCommandGuard.RunAsync(readyFile, "assistant", () => assistant.TryExecuteAsync(ct), ct);
            // B-2 y B-3: los estados de la cola y el tope de quien invita que el entorno no deja solo.
            await PrivateCommandGuard.ExecuteAsync(readyFile, "delivery", (command, token) => DeliveryAsync(app.Services, command, prepared.BusinessId, token), ct);
            await PrivateCommandGuard.ExecuteAsync(readyFile, "invitation-quota", quota.ExecuteAsync, ct);
            // E12: lo que escribe un contacto con el nombre de su perfil y el plan de las lecturas de las opciones.
            await PrivateCommandGuard.ExecuteAsync(readyFile, "forms", forms.ExecuteAsync, ct);
            // catalogo-y-reportes: otra organización con su Dueña, para pedir desde ahí un reporte ajeno por su id.
            await PrivateCommandGuard.ExecuteAsync(readyFile, "reports", reports.ExecuteAsync, ct);
            await PrivateCommandGuard.ExecuteAsync(readyFile, "load", load.ExecuteAsync, ct);
            // Un único claim email por tick; WhatsApp cifrado permanece disponible para su control privado.
            await RecorridoEmailPump.ProcessOnceAsync(app.Services, ct);
        }
        return 0;
    }

    /// <summary>Certificado efímero propio. El cliente interno fija su huella; Vite conserva HTTPS5174.</summary>
    private static X509Certificate2 CreateCertificate()
    {
        using var key = RSA.Create(2048);
        var request = new CertificateRequest("CN=localhost", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        var san = new SubjectAlternativeNameBuilder();
        san.AddDnsName("localhost"); san.AddIpAddress(IPAddress.Loopback);
        request.CertificateExtensions.Add(san.Build());
        var now = TimeProvider.System.GetUtcNow();
        using var generated = request.CreateSelfSigned(now.AddDays(-1), now.AddDays(1));
        return X509CertificateLoader.LoadPkcs12(generated.Export(X509ContentType.Pfx), null, X509KeyStorageFlags.Exportable);
    }

    /// <summary>Un mensaje del chat es del módulo de WhatsApp; una invitación, del núcleo.</summary>
    private static Task<object> DeliveryAsync(IServiceProvider services, JsonElement command, Guid businessId, CancellationToken ct) =>
        command.TryGetProperty("kind", out var kind) && kind.ValueKind == JsonValueKind.String && kind.GetString() == "chatMessage"
            ? WhatsAppDeliveryControl.ExecuteAsync(services, command, businessId, ct)
            : RecorridoInvitationDelivery.ExecuteAsync(services, command, businessId, ct);

    private static string Required(string name) => Environment.GetEnvironmentVariable(name)
        is { Length: > 0 } value ? value : throw new InvalidOperationException("Required isolated host setting missing.");
}
