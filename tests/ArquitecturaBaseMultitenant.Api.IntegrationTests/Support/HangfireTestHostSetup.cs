using Hangfire;
using Hangfire.AspNetCore;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;

internal static class HangfireTestHostSetup
{
    internal static IWebHostBuilder IsolateHangfire(this IWebHostBuilder builder) =>
        builder.ConfigureTestServices(static services =>
        {
            if (!services.Any(service => service.ServiceType == typeof(IGlobalConfiguration))) return;

            // El callback estándar instala un ILoggerFactory y un JobActivator globales.
            // El activador del host descartable se conserva en su propio contenedor.
            services.Replace(ServiceDescriptor.Singleton<IGlobalConfiguration>(GlobalConfiguration.Configuration));
            services.Replace(ServiceDescriptor.Singleton<JobActivator>(provider =>
                new AspNetCoreJobActivator(provider.GetRequiredService<IServiceScopeFactory>())));
        });
}
