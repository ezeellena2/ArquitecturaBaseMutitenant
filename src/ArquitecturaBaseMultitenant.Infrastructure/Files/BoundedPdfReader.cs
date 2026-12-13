using System.ComponentModel;
using System.Diagnostics;
using ArquitecturaBaseMultitenant.Application.Common.Formatting;

namespace ArquitecturaBaseMultitenant.Infrastructure.Files;

internal sealed class BoundedPdfReader(string applicationPath, TimeSpan? deadline = null)
{
    private static readonly SemaphoreSlim ChildSlot = new(1);
    private static readonly string[] RuntimeVariables = ["PATH", "SystemRoot", "WINDIR", "DOTNET_ROOT", "DOTNET_ROOT_X64", "DOTNET_ROOT_ARM64"];

    internal async Task<PdfInspectionResult> InspectAsync(Stream input, CancellationToken ct)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(deadline ?? PdfInspectionProtocol.Deadline);
        try
        {
            await ChildSlot.WaitAsync(limit.Token);
            try { return await RunAsync(input, limit.Token); }
            catch (OperationCanceledException) when (!ct.IsCancellationRequested)
            {
                return new(PdfInspectionKind.LimitExceeded);
            }
            finally { ChildSlot.Release(); }
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            return default;
        }
        catch (Exception error) when (error is IOException or Win32Exception or InvalidOperationException)
        {
            ct.ThrowIfCancellationRequested();
            return default;
        }
    }

    private async Task<PdfInspectionResult> RunAsync(Stream input, CancellationToken ct)
    {
        if (!File.Exists(applicationPath)) return default;
        using var child = Process.Start(StartInfo());
        if (child is null) return default;
        var errors = DiscardErrorsAsync(child.StandardError.BaseStream, ct);
        try
        {
            var pipe = child.StandardInput.BaseStream;
            if (!await PdfInspectionProtocol.CopyInputAsync(input, pipe, ct).WaitAsync(ct)) return default;
            pipe.Dispose();

            var result = await PdfInspectionProtocol.ReadResultAsync(child.StandardOutput.BaseStream, ct).WaitAsync(ct);
            await child.WaitForExitAsync(ct);
            return child.ExitCode switch
            {
                0 => result,
                PdfInspectionProtocol.LimitExceededExitCode => new(PdfInspectionKind.LimitExceeded),
                _ => default,
            };
        }
        finally
        {
            // En cancelación se corta el proceso antes de cerrar los pipes que podrían seguir en espera.
            using var cleanup = new CancellationTokenSource(TimeSpan.FromSeconds(2));
            await StopAsync(child, cleanup.Token);
            try { await errors.WaitAsync(cleanup.Token); }
            catch (OperationCanceledException) when (cleanup.IsCancellationRequested) { }
        }
    }

    private ProcessStartInfo StartInfo()
    {
        var directory = Path.GetDirectoryName(applicationPath)!;
        var fileName = Path.GetFileNameWithoutExtension(applicationPath) + (OperatingSystem.IsWindows() ? ".exe" : string.Empty);
        var appHost = Path.Combine(directory, fileName);
        var hasAppHost = File.Exists(appHost);
        var start = new ProcessStartInfo(hasAppHost ? appHost : "dotnet")
        {
            WorkingDirectory = directory,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        if (!hasAppHost) start.ArgumentList.Add(applicationPath);
        start.ArgumentList.Add(PdfInspectionWorker.Command);
        start.Environment.Clear();
        foreach (var name in RuntimeVariables)
            if (Environment.GetEnvironmentVariable(name) is { Length: > 0 } value) start.Environment[name] = value;
        start.Environment[OperatingSystem.IsWindows() ? "TEMP" : "TMPDIR"] = Path.GetTempPath();
        start.Environment["DOTNET_GCHeapHardLimit"] = VersionWireFormatter.FormatHex(PdfInspectionProtocol.HeapLimitBytes);
        start.Environment["DOTNET_gcServer"] = "0";
        start.Environment["DOTNET_EnableDiagnostics"] = "0";
        return start;
    }

    private static async Task StopAsync(Process child, CancellationToken ct)
    {
        try
        {
            if (child.HasExited) return;
            child.Kill(entireProcessTree: true);
            await child.WaitForExitAsync(ct);
        }
        catch (Exception error) when (error is InvalidOperationException or Win32Exception or OperationCanceledException)
        {
            // El límite del propio hijo también impide que siga leyendo tras perder el proceso padre.
        }
    }

    private static async Task DiscardErrorsAsync(Stream errors, CancellationToken ct)
    {
        try { await errors.CopyToAsync(Stream.Null, ct); }
        catch (Exception error) when (error is IOException or OperationCanceledException) { }
    }
}
