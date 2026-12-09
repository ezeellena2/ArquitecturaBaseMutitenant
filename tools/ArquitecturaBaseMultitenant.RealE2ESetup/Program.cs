using ArquitecturaBaseMultitenant.Application;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using ArquitecturaBaseMultitenant.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using ArquitecturaBaseMultitenant.RealE2ESetup;

// Prepara la cuenta, el espacio personal y la empresa de los recorridos E2E en su base aislada.
// Señala al runner cuándo puede empezar y atiende su orden de publicar nuevos términos de prueba.
// Con --capture-emails genera archivos HTML de los correos reales para revisar su aspecto.
if (args is ["--capture-emails", var emailCaptureDirectory])
    return await AccountEmailCaptures.WriteAsync(emailCaptureDirectory);

if (Environment.GetEnvironmentVariable("MT_E2E_ISOLATED") != "1")
{
    Console.Error.WriteLine("E2E setup requires the isolated database mode.");
    return 1;
}

if (args is ["--assistant-real-probe" or "--assistant-real-preflight", var assistantExportDirectory, ..])
{
    var availableModel = args is ["--assistant-real-probe", _, "--available-model", var model] ? model : null;
    if (args.Length != 2 && availableModel is null)
    {
        Console.Error.WriteLine("Invalid isolated assistant probe arguments.");
        return 1;
    }
    using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(10));
    return await ArquitecturaBaseMultitenant.Api.IntegrationTests.TestFeatures.AssistantBrowser.AssistantRealProviderFixture.RunAsync(assistantExportDirectory, timeout.Token,
        preparationOnly: args[0] == "--assistant-real-preflight", availableModel: availableModel);
}

if (args is ["--whatsapp-browser", var browserScript])
{
    try
    {
        var repository = new DirectoryInfo(AppContext.BaseDirectory);
        while (repository is not null && !File.Exists(Path.Combine(repository.FullName, "ArquitecturaBaseMultitenant.slnx"))) repository = repository.Parent;
        if (repository is null) throw new InvalidOperationException("Repository root missing.");
        using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(30));
        return await ArquitecturaBaseMultitenant.Api.IntegrationTests.TestFeatures.WhatsAppBrowser.WhatsAppBrowserFixture.RunAsync(repository.FullName, browserScript, timeout.Token);
    }
    catch (Exception exception) { Console.Error.WriteLine($"E8 browser fixture failed ({exception.GetType().Name})."); return 1; }
}

var configuredEmail = Environment.GetEnvironmentVariable("MT_E2E_BUSINESS_EMAIL");
var email = Email.Create(configuredEmail);
if (email.IsFailure || !email.Value.Value.EndsWith("@example.test", StringComparison.OrdinalIgnoreCase))
{
    Console.Error.WriteLine("E2E setup requires a valid test mailbox.");
    return 1;
}

var readyFile = Environment.GetEnvironmentVariable("MT_E2E_READY_FILE");
if (string.IsNullOrWhiteSpace(readyFile) || !Path.IsPathFullyQualified(readyFile)
    || !Path.GetFileName(readyFile).StartsWith("mt-e2e-", StringComparison.Ordinal)
    || !string.Equals(Path.GetExtension(readyFile), ".ready", StringComparison.Ordinal))
{
    Console.Error.WriteLine("E2E setup requires an absolute readiness file in the test workspace.");
    return 1;
}

try
{
    if (args is ["--recorrido-host"])
        return await RecorridoHost.RunAsync(email.Value, readyFile, CancellationToken.None);
    var builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings
    {
        EnvironmentName = "Testing",
    });
    builder.Logging.ClearProviders();
    builder.Services.AddApplication().AddInfrastructure(builder.Configuration, builder.Environment);
    builder.Services.AddSingleton<ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request.IPublicOrigin, E2EPublicOrigin>();
    using var host = builder.Build();
    await using var scope = host.Services.CreateAsyncScope();
    var services = scope.ServiceProvider;
    var cancellationToken = CancellationToken.None;
    var prepared = await E7Preparation.PrepareAsync(host.Services, email.Value, cancellationToken);
    await using (var marker = new FileStream(readyFile, FileMode.CreateNew, FileAccess.Write, FileShare.None))
        await marker.FlushAsync(cancellationToken);
    // El proceso conserva únicamente la conexión de la base efímera para la publicación legal del recorrido.
    var clock = services.GetRequiredService<TimeProvider>();
    while (!cancellationToken.IsCancellationRequested)
    {
        await Task.Delay(TimeSpan.FromMilliseconds(250), clock, cancellationToken);
        // B-4: como en el host del recorrido, una orden que falla contesta su rechazo y el preparador sigue.
        await PrivateCommandGuard.RunAsync(readyFile, "legal", () => LegalVersionCommand.TryExecuteAsync(host.Services, readyFile, cancellationToken), cancellationToken);
        await PrivateCommandGuard.RunAsync(readyFile, "invitations",
            () => InvitationCommand.TryExecuteAsync(host.Services, readyFile, prepared.BusinessId, prepared.UserId, cancellationToken), cancellationToken);
        await PrivateCommandGuard.RunAsync(readyFile, "platform",
            () => PlatformCommand.TryExecuteAsync(host.Services, readyFile, prepared.BusinessId, prepared.UserId, cancellationToken), cancellationToken);
        await PrivateCommandGuard.RunAsync(readyFile, "legacy-session",
            () => LegacyBrowserSessionCommand.TryExecuteAsync(host.Services, readyFile, cancellationToken), cancellationToken);
        await PrivateCommandGuard.RunAsync(readyFile, "login-code", () => LoginCodeCommand.TryExecuteAsync(host.Services, readyFile, cancellationToken), cancellationToken);
        await PrivateCommandGuard.RunAsync(readyFile, "recent-proof", () => RecentProofCommand.TryExecuteAsync(host.Services, readyFile, cancellationToken), cancellationToken);
    }
    return 0;
}
catch (DbUpdateException exception) when (exception.InnerException is PostgresException postgres)
{
    Console.Error.WriteLine($"E2E setup failed (PostgresException {postgres.SqlState}, constraint {postgres.ConstraintName ?? "none"}).");
    return 1;
}
catch (PostgresException exception)
{
    Console.Error.WriteLine($"E2E setup failed (PostgresException {exception.SqlState}, constraint {exception.ConstraintName ?? "none"}).");
    return 1;
}
catch (Exception exception)
{
    Console.Error.WriteLine($"E2E setup failed ({exception.GetType().Name}).");
    Console.Error.WriteLine($"E2E platform preparation phase: {PlatformCommand.Phase}.");
    return 1;
}
