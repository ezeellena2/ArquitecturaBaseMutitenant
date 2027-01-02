using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Files;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms;

/// <summary>Registra el diseño, el armado y la descarga del PDF de las respuestas.</summary>
internal static class FormPdfRegistration
{
    internal static void AddFormPdfServices(this IServiceCollection services)
    {
        services.AddScoped<IFormPdfDesignService, FormPdfDesignService>();
        services.AddScoped<IFormRecordPdfService, FormRecordPdfService>();
        services.AddScoped<FormPdfPreviewIssuer>();
        services.AddScoped<FormPdfIssuer>();
        services.AddScoped<FormPdfRecordBuilder>();
        services.AddScoped<FormPdfContentBuilder>();
        services.AddScoped<FormPdfDownloadGuard>();
        services.AddScoped<FormPdfPrivacyGuard>();
        services.AddScoped<IFileUseContributor, FormPdfFileUseContributor>();
        services.AddScoped<IStructuredFormDocumentSource, StructuredFormDocumentSource>();
        services.AddScoped<IFormActionEffect, FormPdfWriter>();
    }
}
