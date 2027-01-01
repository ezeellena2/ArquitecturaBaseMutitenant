using System.Diagnostics;
using System.Text;
using ArquitecturaBaseMultitenant.Infrastructure.Files;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Files;

/// <summary>S3. Solo archivos de prueba creados en memoria con un patrón de color y una ubicación ficticia.</summary>
public sealed partial class LocalVideoSanitizerTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private const int Limit = 1024 * 1024;
    private const string Location = "+00.1234-000.4321/";
    private const string Marker = "FICTICIO-B24";

    [Fact]
    public async Task Missing_tools_do_not_fall_back_to_the_original()
    {
        var sanitizer = new LocalVideoSanitizer(Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N")));
        await using var input = new MemoryStream("not a video"u8.ToArray());
        await using var output = new MemoryStream();
        Assert.Null(await sanitizer.SanitizeAsync(input, output, "video/mp4", Limit, Ct));
        Assert.Equal(0, output.Length);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Only_reencoded_video_without_the_original_tags_can_reach_intake(bool audio)
    {
        var directory = Tools();
        var original = await PatternAsync(directory, audio);
        var sourceTags = await ReadTagsAsync(directory, original);
        Assert.Contains("\"location\"", sourceTags, StringComparison.OrdinalIgnoreCase);
        Assert.Contains(Location, sourceTags);
        Assert.Contains(Marker, sourceTags);
        Assert.Contains(Marker, Encoding.ASCII.GetString(original));
        var sanitizer = new LocalVideoSanitizer(directory);
        await using var input = new MemoryStream(original);
        await using var output = new MemoryStream();
        var duration = await sanitizer.SanitizeAsync(input, output, "video/mp4", Limit, Ct);
        Assert.NotNull(duration);
        Assert.InRange(duration.Value.TotalSeconds, 0.9, 1.2);
        var result = output.ToArray();
        Assert.InRange(result.Length, 1, Limit);
        var tags = await ReadTagsAsync(directory, result);
        Assert.DoesNotContain("location", tags, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(Marker, tags);
        var bytes = Encoding.ASCII.GetString(result);
        Assert.DoesNotContain("00.1234", bytes);
        Assert.DoesNotContain("000.4321", bytes);
        Assert.DoesNotContain(Marker, bytes);
        Assert.Equal(audio, bytes.Contains("mp4a", StringComparison.Ordinal));
        output.Position = 0;
        Assert.Equal("video/mp4", FileAudioVideoInspection.Inspect(output, result.AsSpan(0, 32))?.MediaType);
        await DecodeAsync(directory, result);
    }

    [Fact]
    public async Task Oversized_mislabeled_truncated_or_cancelled_content_never_transfers_bytes()
    {
        var directory = Tools();
        var sanitizer = new LocalVideoSanitizer(directory);
        var original = await PatternAsync(directory, audio: false);
        await using var input = new MemoryStream(original);
        await using var output = new MemoryStream();
        Assert.Null(await sanitizer.SanitizeAsync(input, output, "video/webm", Limit, Ct));
        Assert.Null(await sanitizer.SanitizeAsync(input, output, "video/mp4", original.Length - 1, Ct));
        using var cancel = new CancellationTokenSource();
        await cancel.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            sanitizer.SanitizeAsync(input, output, "video/mp4", Limit, cancel.Token));
        await using var truncated = new MemoryStream(original[..64]);
        Assert.Null(await sanitizer.SanitizeAsync(truncated, output, "video/mp4", Limit, Ct));
        Assert.Equal(0, output.Length);
    }

    internal static string Tools()
    {
        var suffix = OperatingSystem.IsWindows() ? ".exe" : string.Empty;
        var directory = (Environment.GetEnvironmentVariable("PATH") ?? string.Empty).Split(Path.PathSeparator)
            .FirstOrDefault(path => Path.IsPathFullyQualified(path) && File.Exists(Path.Combine(path, "ffmpeg" + suffix))
                && File.Exists(Path.Combine(path, "ffprobe" + suffix)));
        Assert.SkipUnless(directory is not null, "La prueba de video sintético requiere FFmpeg y FFprobe locales.");
        return directory!;
    }

    private static ProcessStartInfo Command(string directory)
    {
        var command = new ProcessStartInfo(Path.Combine(directory, OperatingSystem.IsWindows() ? "ffmpeg.exe" : "ffmpeg"))
        {
            RedirectStandardOutput = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        foreach (var argument in new[] { "-hide_banner", "-nostdin", "-loglevel", "error", "-xerror", "-threads", "1" })
            command.ArgumentList.Add(argument);
        return command;
    }

    internal static async Task<byte[]> PatternAsync(string directory, bool audio)
    {
        var command = Command(directory);
        foreach (var arg in new[] { "-f", "lavfi", "-i", "color=c=blue:s=64x64:r=10:d=1" }) command.ArgumentList.Add(arg);
        if (audio)
            foreach (var arg in new[] { "-f", "lavfi", "-i", "anullsrc=r=48000:cl=mono:d=1" }) command.ArgumentList.Add(arg);
        foreach (var arg in new[] { "-c:v", "libx264", "-bf", "0", "-threads", "1", "-c:a", "aac",
            "-metadata", "location=" + Location, "-metadata", "title=" + Marker, "-metadata:s:v:0", "handler_name=" + Marker,
            "-movflags", audio ? "frag_keyframe+empty_moov+use_metadata_tags" : "frag_keyframe+empty_moov",
            "-f", "mp4", "pipe:1" }) command.ArgumentList.Add(arg);
        using var child = Process.Start(command)!;
        using var result = new MemoryStream();
        await child.StandardOutput.BaseStream.CopyToAsync(result, Ct);
        await child.WaitForExitAsync(Ct);
        Assert.Equal(0, child.ExitCode);
        return result.ToArray();
    }

    private static async Task<string> ReadTagsAsync(string directory, byte[] video)
    {
        var probe = new ProcessStartInfo(Path.Combine(directory, OperatingSystem.IsWindows() ? "ffprobe.exe" : "ffprobe"))
        {
            RedirectStandardOutput = true,
            RedirectStandardInput = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        foreach (var arg in new[] { "-v", "error", "-protocol_whitelist", "pipe", "-f", "mov",
            "-show_entries", "format_tags:stream_tags", "-of", "json", "-i", "pipe:0" }) probe.ArgumentList.Add(arg);
        using var child = Process.Start(probe)!;
        await child.StandardInput.BaseStream.WriteAsync(video, Ct);
        child.StandardInput.Close();
        var tags = await child.StandardOutput.ReadToEndAsync(Ct);
        await child.WaitForExitAsync(Ct);
        Assert.Equal(0, child.ExitCode);
        return tags;
    }

    private static async Task DecodeAsync(string directory, byte[] video)
    {
        var command = Command(directory);
        command.RedirectStandardInput = true;
        foreach (var arg in new[] { "-protocol_whitelist", "pipe", "-f", "mov", "-i", "pipe:0", "-map", "0:v:0", "-f", "null", "-" })
            command.ArgumentList.Add(arg);
        using var child = Process.Start(command)!;
        await child.StandardInput.BaseStream.WriteAsync(video, Ct);
        child.StandardInput.Close();
        await child.WaitForExitAsync(Ct);
        Assert.Equal(0, child.ExitCode);
    }
}
