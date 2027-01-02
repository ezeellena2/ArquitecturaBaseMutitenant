using ArquitecturaBaseMultitenant.Api.Authentication;
using ArquitecturaBaseMultitenant.Api;
using ArquitecturaBaseMultitenant.Api.Hosting;
using ArquitecturaBaseMultitenant.Api.Modules.Integrations;
using ArquitecturaBaseMultitenant.Api.Modules.Integrations.Mcp;
using ArquitecturaBaseMultitenant.Api.Features;
using ArquitecturaBaseMultitenant.Api.Localization;
using ArquitecturaBaseMultitenant.Api.Legal;
using ArquitecturaBaseMultitenant.Api.OpenApi;
using ArquitecturaBaseMultitenant.Api.RateLimiting;
using ArquitecturaBaseMultitenant.Api.RequestContext;
using ArquitecturaBaseMultitenant.Api.Tenancy;
using ArquitecturaBaseMultitenant.Application;
using ArquitecturaBaseMultitenant.Application.Common.Formatting;
using ArquitecturaBaseMultitenant.Application.Modules.Integrations.Services;
using ArquitecturaBaseMultitenant.Infrastructure.Modules.Integrations;
using ArquitecturaBaseMultitenant.Application.Interfaces.ReferenceData;
using ArquitecturaBaseMultitenant.Infrastructure;
using ArquitecturaBaseMultitenant.Infrastructure.Files;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Rls;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Seed;
using ArquitecturaBaseMultitenant.Infrastructure.Queues;
using ArquitecturaBaseMultitenant.Infrastructure.Scheduling;

if (args is [PdfInspectionWorker.Command])
{
    Environment.ExitCode = await PdfInspectionWorker.RunAsync();
    return;
}

// Compone la API y su pipeline; prepara la base y sus datos antes de aceptar peticiones.
var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults();
builder.Services.AddTrustedForwardedHeaders(builder.Configuration);

builder.Services
    .AddApplication()
    .AddInfrastructure(builder.Configuration, builder.Environment)
    .AddPdfInspection(typeof(Program).Assembly.Location)
    .AddPresentation();

ArquitecturaBaseMultitenant.Api.Modules.WhatsApp.WhatsAppApiModule.AddWhatsAppModule(
    ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp.WhatsAppInfrastructureModule.AddWhatsAppModule(
        ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.WhatsAppModule.AddWhatsAppModule(builder.Services), builder.Configuration));

ArquitecturaBaseMultitenant.Api.Modules.Assistant.AssistantApiModule.AddAssistantModule(
    ArquitecturaBaseMultitenant.Infrastructure.Modules.Assistant.AssistantModule.AddAssistantModule(
        ArquitecturaBaseMultitenant.Application.Modules.Assistant.AssistantModule.AddAssistantModule(builder.Services)));

builder.Services.AddRequestTimeouts();
builder.Services.AddIntegrations().AddIntegrationsModule().AddIntegrationsApiModule();

ArquitecturaBaseMultitenant.Api.Modules.Forms.FormsApiModule.AddFormsModule(
    ArquitecturaBaseMultitenant.Infrastructure.Modules.Forms.FormsModule.AddFormsModule(
        ArquitecturaBaseMultitenant.Application.Modules.Forms.FormsModule.AddFormsModule(builder.Services)));

// El exportador OpenAPI de MSBuild construye el host sin Aspire ni conexiones.
var isOpenApiExporter = System.Reflection.Assembly.GetEntryAssembly()?.GetName().Name is "GetDocument.Insider";
var app = BuildValidatedApi(builder, isOpenApiExporter);

// Junto con el OpenAPI, el build publica acciones, pantallas y matriz de capacidades; CopyVersionedOpenApi los copia a docs/contracts.
if (isOpenApiExporter)
    AssistantActionContractWriter.WriteAll(builder.Services, Path.GetDirectoryName(typeof(Program).Assembly.Location)!);
if (!isOpenApiExporter)
{
    var runtimeConnection = app.Configuration.GetConnectionString("appdb")
        ?? throw new InvalidOperationException("Missing runtime database connection 'appdb'.");
    if (app.Environment.IsDevelopment())
    {
        await DatabaseBootstrapExtensions.BootstrapAsync(
            app.Configuration.GetConnectionString("postgres-bootstrap")
                ?? throw new InvalidOperationException("Missing bootstrap database connection."),
            app.Configuration.GetConnectionString("appdb-admin")
                ?? throw new InvalidOperationException("Missing administrator database connection."),
            runtimeConnection,
            CancellationToken.None);
        await app.Services.PrepareLocalDispatchAsync(CancellationToken.None);
    }
    else
    {
        await RuntimeRoleValidator.ValidateAsync(runtimeConnection, CancellationToken.None);
    }

    if (!app.Environment.IsEnvironment("Testing"))
    {
        await app.Services.SeedDatabaseAsync(CancellationToken.None);
    }
}

app.UseForwardedHeaders();
app.UseSecurityHeaders();
// E9: Secure, HttpOnly, SameSite Lax como mínimo y sin Domain para toda cookie de la Api.
app.UseCookiePolicy();

SupportedCultures cultures;
await using (var cultureScope = app.Services.CreateAsyncScope())
{
    cultures = await SupportedCultures.LoadAsync(
        cultureScope.ServiceProvider.GetRequiredService<ICultureCatalog>(), CancellationToken.None);
}
app.UseRequestLocalization(cultures.CreateRequestLocalizationOptions());

app.UseExceptionHandler();
app.UseStatusCodePages();
app.UseMiddleware<InstalledModuleRouteMiddleware>();

app.UseWhen(IntegrationCredentialEndpoint.IsPost, branch => branch.UseMiddleware<IntegrationCredentialMiddleware>());
// Registrarlo en el pipeline principal conserva los encabezados de las respuestas que emite OpenIddict.
app.UseAuthentication();
app.UseWhen(context => context.GetEndpoint()?.Metadata.GetMetadata<PlatformLiveNoticeSessionAttribute>() is not null,
    branch => branch.UseMiddleware<PlatformLiveNoticeSessionMiddleware>());
app.UseOpsDashboard();
// E9 + KAN-470 (tramo 1): IP, PublicIp, identidad firmada y cuotas de ruta por IP/identidad antes de consultar organización o sitio público.
app.UseMiddleware<RateLimitMiddleware>(RateLimitStage.PreTenancy);
app.UseMiddleware<TenantResolutionMiddleware>();
// KAN-470 (tramo 2): organización del claim y cuotas por organización solo cuando la membresía activa ya fue validada.
app.UseMiddleware<RateLimitMiddleware>(RateLimitStage.Tenant);
// Los ids de la persona y de la organización en el scope de los logs del pedido (N10).
app.UseMiddleware<RequestLogScopeMiddleware>();
app.UseMiddleware<TenantTelemetryMiddleware>();
app.UseMiddleware<PublicSiteResolutionMiddleware>();
app.UseMiddleware<LegalAcceptanceMiddleware>();
app.UseMiddleware<FeatureGateMiddleware>();
app.UseAuthorization();
app.UseRequestTimeouts();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApiDocumentation();
}
else
{
    app.UseHsts();
}

app.UseHttpsRedirection();
// En desarrollo sirve Vite; sin wwwroot no se registra el middleware de archivos estáticos.
if (Directory.Exists(app.Environment.WebRootPath))
{
    app.UseStaticFiles();
}

app.MapDefaultEndpoints();
app.MapControllers();
app.MapIntegrationsMcp();
app.UseSpaFallback();

await app.RunAsync();

/// <summary>Compone la API y valida los aportes instalados antes de abrir conexiones o recibir pedidos.</summary>
public partial class Program
{
    private static WebApplication BuildValidatedApi(WebApplicationBuilder builder, bool isOpenApiExporter)
    {
        var helpdesk = ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.HelpdeskModule.IsConfigured(builder.Configuration);
        ArquitecturaBaseMultitenant.Api.Modules.Helpdesk.HelpdeskApiModule.AddHelpdeskApiModule(
            ArquitecturaBaseMultitenant.Infrastructure.Modules.Helpdesk.HelpdeskModule.AddHelpdeskModule(
                ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.HelpdeskModule.AddHelpdeskModule(builder.Services, builder.Configuration, isOpenApiExporter),
                isOpenApiExporter || helpdesk,
                incidentWrites: helpdesk && builder.Configuration.GetValue<bool>("Helpdesk:IncidentWritesEnabled"),
                failureHost: helpdesk ? typeof(Program).Assembly : null,
                classification: helpdesk));

        var app = builder.Build();
        _ = app.Services.GetRequiredService<WorkFunctionCatalog>();
        return app;
    }
}
