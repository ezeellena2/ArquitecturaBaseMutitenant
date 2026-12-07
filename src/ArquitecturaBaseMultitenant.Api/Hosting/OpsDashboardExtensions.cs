using ArquitecturaBaseMultitenant.Api.Authentication;
using ArquitecturaBaseMultitenant.Application.Models.Auth;
using Hangfire;

namespace ArquitecturaBaseMultitenant.Api.Hosting;

/// <summary>
/// Monta el tablero operativo de Hangfire en <c>/ops/hangfire</c> en modo de solo lectura (ADR 0076 §7), sobre una
/// rama propia después de la autenticación para que sus pedidos no pasen por cuotas, aceptación legal ni módulos.
/// </summary>
internal static class OpsDashboardExtensions
{
    public static WebApplication UseOpsDashboard(this WebApplication app)
    {
        ArgumentNullException.ThrowIfNull(app);

        var storage = app.Services.GetService<JobStorage>();
        if (storage is null)
        {
            return app;
        }

        var options = new DashboardOptions
        {
            Authorization = [],
            AsyncAuthorization = [new OpsDashboardAuthorizationFilter()],
            IsReadOnlyFunc = static _ => true,
            AppPath = ReturnUrls.PlatformPath,
            DisplayStorageConnectionString = false,
            IgnoreAntiforgeryToken = false,
        };

        app.Map("/ops", ops =>
        {
            ops.Use(static async (context, next) =>
            {
                if (!context.Request.Path.StartsWithSegments("/hangfire", StringComparison.OrdinalIgnoreCase))
                {
                    context.Response.StatusCode = StatusCodes.Status404NotFound;
                    return;
                }

                await next(context);
            });
            ops.UseMiddleware<OpsDashboardGate>();
            ops.UseHangfireDashboard("/hangfire", options, storage);
            ops.Run(static context =>
            {
                context.Response.StatusCode = StatusCodes.Status404NotFound;
                return Task.CompletedTask;
            });
        });

        return app;
    }
}
