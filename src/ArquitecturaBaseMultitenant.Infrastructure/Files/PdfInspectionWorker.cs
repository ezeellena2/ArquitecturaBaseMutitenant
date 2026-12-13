using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Infrastructure.Files;

/// <summary>Modo interno del ejecutable publicado. No levanta el host ni recibe rutas, configuración o credenciales.</summary>
public static class PdfInspectionWorker
{
    public const string Command = "--internal-pdf-inspection";

    public static IServiceCollection AddPdfInspection(this IServiceCollection services, string applicationPath) =>
        services.AddSingleton(new BoundedPdfReader(applicationPath));

    public static async Task<int> RunAsync()
    {
        if (!Environment.Is64BitProcess) return 1;
        GC.Collect();
        var runtimeMemory = GC.GetGCMemoryInfo().TotalAvailableMemoryBytes;
        if (runtimeMemory is <= 0 or > PdfInspectionProtocol.HeapLimitBytes) return 1;

        var clock = TimeProvider.System;
        var started = clock.GetTimestamp();
        var baseline = GC.GetTotalAllocatedBytes(precise: true);
        using var completed = new CancellationTokenSource();
        var watchdog = WatchAsync(clock, started, baseline, completed.Token);
        try
        {
            using var input = Console.OpenStandardInput();
            await using var file = PrivateFileBuffer.Create();
            if (!await PdfInspectionProtocol.CopyInputAsync(input, file, CancellationToken.None)) return 1;
            file.Position = 0;
            var result = FileDocumentInspection.InspectPdf(file);
            if (GC.GetTotalAllocatedBytes(precise: true) - baseline > PdfInspectionProtocol.AllocatedBytesLimit)
                return PdfInspectionProtocol.LimitExceededExitCode;
            if (result.Kind == PdfInspectionKind.Invalid) return 1;
            using var output = Console.OpenStandardOutput();
            await PdfInspectionProtocol.WriteResultAsync(output, result);
            return 0;
        }
        catch (OutOfMemoryException)
        {
            return PdfInspectionProtocol.LimitExceededExitCode;
        }
        catch (Exception exception) when (exception is IOException or FormatException or ArgumentException or InvalidOperationException)
        {
            return 1;
        }
        finally
        {
            await completed.CancelAsync();
            await watchdog;
        }
    }

    private static async Task WatchAsync(TimeProvider clock, long started, long baseline, CancellationToken completed)
    {
        // Solo vive en el lector aislado de un único archivo. El host también corta el proceso al vencer.
        try
        {
            while (!completed.IsCancellationRequested)
            {
                await Task.Delay(TimeSpan.FromMilliseconds(20), clock, completed);
                if (clock.GetElapsedTime(started) >= PdfInspectionProtocol.Deadline ||
                    GC.GetTotalAllocatedBytes(precise: false) - baseline > PdfInspectionProtocol.AllocatedBytesLimit)
                    Environment.Exit(PdfInspectionProtocol.LimitExceededExitCode);
            }
        }
        catch (OperationCanceledException) when (completed.IsCancellationRequested) { }
    }
}
