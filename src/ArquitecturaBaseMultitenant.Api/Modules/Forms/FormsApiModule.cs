using ArquitecturaBaseMultitenant.Api.Features;
using ArquitecturaBaseMultitenant.Api.Mcp;
using ArquitecturaBaseMultitenant.Api.OpenApi;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Forms;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Configuration;
using Microsoft.AspNetCore.Http.Timeouts;
using Microsoft.Extensions.Options;
using OpenTelemetry.Trace;

namespace ArquitecturaBaseMultitenant.Api.Modules.Forms;

/// <summary>Las rutas de Formularios (E12), detrás de la funcionalidad <c>forms</c>.</summary>
public static class FormsApiModule
{
    internal const string ManagementRoute = "Forms.Management";

    /// <summary>Compone las tres capas del módulo con sus opciones. El exportador OpenAPI publica el contrato sin abrir escrituras.</summary>
    public static IServiceCollection AddFormsModule(this WebApplicationBuilder builder, bool isOpenApiExporter)
    {
        ArgumentNullException.ThrowIfNull(builder);
        var options = builder.Configuration.GetSection(FormsOptions.SectionName).Get<FormsOptions>() ?? new();
        Application.Modules.Forms.FormsModule.AddFormsModule(builder.Services, isOpenApiExporter, options);
        Infrastructure.Modules.Forms.FormsModule.AddFormsModule(builder.Services);
        return AddFormsModule(builder.Services);
    }

    public static IServiceCollection AddFormsModule(this IServiceCollection services)
    {
        services.AddSingleton<IHttpContractContributor, FormsContractContributor>();
        services.AddSingleton<FormsEntryUploadQueue>();
        services.AddScoped<IAssistantActionWriter, FormCatalogActionWriter>();
        services.AddScoped<IAssistantActionWriter, FormSettingsActionWriter>();
        services.AddScoped<IAssistantActionWriter, FormFolderActionWriter>();
        services.AddScoped<IAssistantActionWriter, FormPersonDataActionWriter>();
        services.AddScoped<IAssistantActionWriter, FormDocumentActionWriter>();
        services.AddScoped<IMcpActionWriter, FormCatalogMcpWriter>();
        services.AddScoped<IMcpActionWriter, FormSettingsMcpWriter>();
        services.AddScoped<IMcpActionWriter, FormMissingTopicMcpWriter>();
        services.AddScoped<IMcpActionWriter, FormFolderMcpWriter>();
        services.AddSingleton<IInstalledModuleRouteAvailability, ManagementAvailability>();
        services.ConfigureOpenTelemetryTracerProvider(tracing => tracing.AddSource(FormActionTracing.SourceName));
        services.AddOptions<RequestTimeoutOptions>().Configure<IOptions<FormsOptions>>((timeouts, forms) =>
            timeouts.AddPolicy(FormCatalogFileSlotAttribute.TimeoutPolicy, new RequestTimeoutPolicy
            {
                Timeout = forms.Value.CatalogFiles.RequestTimeout,
                TimeoutStatusCode = StatusCodes.Status408RequestTimeout,
            }));
        return services;
    }

    private sealed class ManagementAvailability : IInstalledModuleRouteAvailability
    {
        public string Key => ManagementRoute;
        public bool IsAvailable => true;
    }
}
