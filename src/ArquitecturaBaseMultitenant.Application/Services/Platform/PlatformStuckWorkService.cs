using System.Globalization;
using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Platform;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Services.Platform;

/// <summary>Consulta bajo demanda los pendientes por función o el detalle de los mensajes y las escuchas locales.</summary>
internal sealed class PlatformStuckWorkService(IWorkSummaryReader summary, IStuckWorkReader reader, TimeProvider clock,
    ILogger<PlatformStuckWorkService> logger) : IPlatformStuckWorkService
{
    public Task<Result<StuckWorkResponse>> ListAsync(CancellationToken ct) =>
        OperationLog.RunAsync<StuckWorkResponse>(logger, clock, "ListStuckWork", async () =>
            await summary.ReadAsync(ct));

    public Task<Result<TechnicalWorkResponse>> TechnicalAsync(CancellationToken ct) =>
        OperationLog.RunAsync<TechnicalWorkResponse>(logger, clock, "ReadTechnicalWork", async () =>
        {
            var window = StuckWorkPolicy.Window(clock.GetUtcNow().UtcDateTime);
            var data = await reader.ReadAsync(window, ct);
            var host = reader.Snapshot();
            var older = data.Messages.Where(row => row.Older).Sum(row => (long)row.Items);
            var messages = data.Messages.Where(row => !row.Older)
                .GroupBy(row => (row.Contract, row.Queue))
                .Select(group =>
                {
                    var function = group.First().Function;
                    var state = group.Select(row => WorkStatePolicy.Dispatch(row.Kind)).MinBy(WorkStatePolicy.Severity);
                    var count = group.Sum(row => (long)row.Items);
                    return new WorkMessageResponse(group.Key.Contract, group.Key.Queue,
                        function.Texts.GetString($"WorkFunction.{function.Key}.Name", CultureInfo.CurrentUICulture)!, state,
                        StuckWorkPolicy.Cap(count), count > window.Limit, group.Min(row => row.SinceUtc));
                })
                .OrderBy(row => WorkStatePolicy.Severity(row.State)).ThenBy(row => row.Contract, StringComparer.Ordinal)
                .ThenBy(row => row.Queue, StringComparer.Ordinal).ToArray();
            return new TechnicalWorkResponse(window.NowUtc, host.Version, host.StartedAtUtc, host.PublisherConnected,
                host.Queues, messages, StuckWorkPolicy.Cap(older), older > window.Limit);
        });
}
