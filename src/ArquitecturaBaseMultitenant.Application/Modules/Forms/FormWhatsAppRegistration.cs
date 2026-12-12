using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;
using ArquitecturaBaseMultitenant.Domain.Forms;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms;

internal static class FormWhatsAppRegistration
{
    internal static void AddFormWhatsAppNotices(this IServiceCollection services)
    {
        services.AddScoped<FormWhatsAppRecipientBuilder>();
        services.AddScoped<FormWhatsAppNoticeBuilder>();
        services.AddScoped<FormWhatsAppActionNotifier>();
        services.AddScoped<IFormActionRecipientRetryChannel>(sp => sp.GetRequiredService<FormWhatsAppActionNotifier>());
        services.AddScoped<IStructuredActionSettlementObserver, FormWhatsAppSettlementWriter>();
        foreach (var kind in new[] { FormRuleActionKind.NotifySubmitter, FormRuleActionKind.NotifyRole, FormRuleActionKind.NotifyMember,
                     FormRuleActionKind.SendCustomerPdf })
            services.AddScoped<IFormActionEffect>(sp => new FormWhatsAppActionIssuer(sp.GetRequiredService<FormWhatsAppActionNotifier>(), kind));
    }
}
