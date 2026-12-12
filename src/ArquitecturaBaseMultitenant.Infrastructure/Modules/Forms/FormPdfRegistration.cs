using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Modules.Forms.Persistence.Repositories;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Forms;

internal static class FormPdfRegistration
{
    internal static void AddFormPdfInfrastructure(this IServiceCollection services)
    {
        services.AddScoped<IFormPdfDesignRepository, FormPdfDesignRepository>();
        services.AddScoped<IFormRecordDocumentRepository, FormRecordDocumentRepository>();
        services.AddSingleton<IFormPdfRenderer, FormPdfRenderer>();
    }
}
