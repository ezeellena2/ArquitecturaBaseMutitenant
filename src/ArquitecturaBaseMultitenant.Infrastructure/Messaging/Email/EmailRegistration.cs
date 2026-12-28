using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Domain.Messaging;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace ArquitecturaBaseMultitenant.Infrastructure.Messaging.Email;

/// <summary>Elige y registra el transporte de correo, los renderizadores y las opciones de envío. Development puede escribir archivos .eml; el envío real usa SMTP.</summary>
internal static class EmailRegistration
{
    internal static IServiceCollection AddEmail(this IServiceCollection services,
        IConfiguration configuration, IHostEnvironment environment)
    {
        var email = services.AddOptions<EmailOptions>()
            .BindConfiguration(EmailOptions.SectionName)
            .ValidateDataAnnotations();
        if (environment.IsEnvironment("Testing") &&
            configuration[$"{EmailOptions.SectionName}:Delivery"] is null)
        {
            email.PostConfigure(options => options.Delivery = EmailDelivery.PickupDirectory);
        }
        email.ValidateOnStart();
        services.AddSingleton<IValidateOptions<EmailOptions>>(new EmailOptionsValidator(environment));

        var smtp = services.AddOptions<SmtpOptions>()
            .BindConfiguration(SmtpOptions.SectionName);
        // La exportación OpenAPI construye el host sin user-secrets ni transporte real.
        if (System.Reflection.Assembly.GetEntryAssembly()?.GetName().Name is not "GetDocument.Insider")
        {
            smtp.ValidateOnStart();
        }
        services.AddSingleton<IValidateOptions<SmtpOptions>, SmtpOptionsValidator>();
        services.AddScoped<IEmailTransport>(provider =>
            provider.GetRequiredService<IOptions<EmailOptions>>().Value.Delivery == EmailDelivery.Smtp
                ? ActivatorUtilities.CreateInstance<SmtpEmailTransport>(provider)
                : ActivatorUtilities.CreateInstance<PickupDirectoryEmailTransport>(provider));
        services.AddScoped<IChannelSender, EmailChannelSender>();
        services.AddSingleton(new ChannelServiceFailures(OutboxChannel.Email,
            [EmailChannelSender.NotSentCode, EmailChannelSender.CredentialsRejectedCode]));
        services.AddSingleton<EmailHealth>();
        services.AddHealthChecks().AddCheck<EmailHealthCheck>(EmailHealthCheck.Name);
        services.AddSingleton<IEmailBrandingDefaults, EmailBrandingDefaults>();
        services.AddScoped<IEmailTemplateRenderer, EmailTemplateRenderer>();
        services.AddScoped<ILoginCodeChannel, EmailLoginCodeChannel>();
        services.AddScoped<IInvitationChannel, EmailInvitationChannel>();
        services.AddScoped<IAccountNoticeChannel, EmailAccountNoticeChannel>();
        return services;
    }
}
