using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Idempotency;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms;

internal static class FormRecordCorrectionsRegistration
{
    internal static void AddFormRecordCorrections(this IServiceCollection services)
    {
        services.AddScoped<IFormRecordCorrectionService, FormRecordCorrectionService>();
        services.AddScoped<IFormRecordHistoryService, FormRecordHistoryService>();
        services.AddScoped<FormRecordCorrectionResolver>();
        services.AddScoped<FormRecordCorrectionBuilder>();
        services.AddScoped<FormRecordCorrectionWriter>();
        services.AddScoped<IDurableIdempotencyContributor, FormRecordCorrectionIdempotencyContributor>();
    }
}
