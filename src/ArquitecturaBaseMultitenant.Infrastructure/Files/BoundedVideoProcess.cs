using System.ComponentModel;
using System.Diagnostics;

namespace ArquitecturaBaseMultitenant.Infrastructure.Files;

/// <summary>Ejecuta una herramienta de video local con argumentos fijos, sin heredar secretos ni devolver sus diagnósticos.</summary>
internal static class BoundedVideoProcess
{
    internal static async Task<bool> RunAsync(string executable, string directory, string[] arguments,
        Stream output, long limit, CancellationToken ct)
    {
        var start = new ProcessStartInfo(executable)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            WorkingDirectory = directory,
            RedirectStandardError = true,
            RedirectStandardOutput = true,
            RedirectStandardInput = true,
        };
        start.Environment.Clear();
        foreach (var variable in new[] { "SystemRoot", "WINDIR" })
            if (Environment.GetEnvironmentVariable(variable) is { Length: > 0 } value) start.Environment[variable] = value;
        start.Environment[OperatingSystem.IsWindows() ? "TEMP" : "TMPDIR"] = directory;
        foreach (var argument in arguments) start.ArgumentList.Add(argument);
        ct.ThrowIfCancellationRequested();
        using var child = Process.Start(start);
        if (child is null) return false;
        var discard = DiscardAsync(child.StandardError.BaseStream, ct);
        try
        {
            child.StandardInput.Close();
            if (!await CopyAsync(child.StandardOutput.BaseStream, output, limit, ct).WaitAsync(ct)) return false;
            await child.WaitForExitAsync(ct);
            return child.ExitCode == 0;
        }
        finally
        {
            using var cleanup = new CancellationTokenSource(TimeSpan.FromSeconds(2));
            try
            {
                if (!child.HasExited) child.Kill(entireProcessTree: true);
                await child.WaitForExitAsync(cleanup.Token);
                await discard.WaitAsync(cleanup.Token);
            }
            catch (Exception error) when (error is InvalidOperationException or Win32Exception or OperationCanceledException) { }
        }
    }

    internal static async Task<bool> CopyAsync(Stream source, Stream destination, long remaining, CancellationToken ct)
    {
        var buffer = new byte[PrivateFileBuffer.BufferSize];
        while (true)
        {
            var read = await source.ReadAsync(buffer, ct);
            if (read == 0) return true;
            if (read > remaining) return false;
            await destination.WriteAsync(buffer.AsMemory(0, read), ct);
            remaining -= read;
        }
    }

    private static async Task DiscardAsync(Stream stream, CancellationToken ct)
    {
        try { await stream.CopyToAsync(Stream.Null, ct); }
        catch (Exception error) when (error is IOException or OperationCanceledException) { }
    }
}
