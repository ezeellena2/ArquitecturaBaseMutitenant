using System.Diagnostics;
using System.Text;
using ArquitecturaBaseMultitenant.Application.Models.Files;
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
    public void Installation_status_tells_an_empty_setting_from_a_folder_without_the_tools()
    {
        Assert.Equal(VideoToolStatus.NotConfigured, new LocalVideoSanitizer(" ").Status);
        Assert.Equal(VideoToolStatus.Missing, new LocalVideoSanitizer("herramientas").Status);
        Assert.Equal(VideoToolStatus.Missing, new LocalVideoSanitizer(Path.GetTempPath()).Status);
        Assert.Equal(VideoToolStatus.Ready, new LocalVideoSanitizer(Tools()).Status);
    }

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

    [Theory]
    [InlineData("mov", "video/quicktime", false)]
    [InlineData("mov", "video/quicktime", true)]
    [InlineData("mov", "video/mp4", false)]
    [InlineData("webm", "video/webm", false)]
    [InlineData("webm", "video/webm", true)]
    public async Task Quicktime_and_webm_end_as_the_same_clean_mp4(string container, string mediaType, bool audio)
    {
        var directory = Tools();
        var original = await PatternAsync(directory, audio, container);
        Assert.Contains(Marker, Encoding.UTF8.GetString(original));
        await using var input = new MemoryStream(original);
        await using var output = new MemoryStream();
        var duration = await new LocalVideoSanitizer(directory).SanitizeAsync(input, output, mediaType, Limit, Ct);
        Assert.NotNull(duration);
        Assert.InRange(duration.Value.TotalSeconds, 0.9, 1.2);
        var result = output.ToArray();
        output.Position = 0;
        Assert.Equal("video/mp4", FileAudioVideoInspection.Inspect(output, result.AsSpan(0, 32))?.MediaType);
        var text = Encoding.ASCII.GetString(result);
        Assert.Contains("avcC", text);
        Assert.Equal(audio, text.Contains("mp4a", StringComparison.Ordinal));
        Assert.DoesNotContain(Marker, text);
        Assert.DoesNotContain("00.1234", text);
        Assert.DoesNotContain("location", await ReadTagsAsync(directory, result), StringComparison.OrdinalIgnoreCase);
        await DecodeAsync(directory, result);
    }

    [Fact]
    public async Task A_webm_without_image_or_with_another_type_is_rejected()
    {
        var directory = Tools();
        var sanitizer = new LocalVideoSanitizer(directory);
        await using var output = new MemoryStream();
        await using var sound = new MemoryStream(await SoundAsync(directory));
        Assert.Null(await sanitizer.SanitizeAsync(sound, output, "video/webm", Limit, Ct));
        await using var webm = new MemoryStream(await PatternAsync(directory, audio: false, "webm"));
        Assert.Null(await sanitizer.SanitizeAsync(webm, output, "video/mp4", Limit, Ct));
        Assert.Null(await sanitizer.SanitizeAsync(webm, output, "video/x-matroska", Limit, Ct));
        Assert.Equal(0, output.Length);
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

    internal static async Task<byte[]> PatternAsync(string directory, bool audio, string container = "mp4")
    {
        var command = Command(directory);
        foreach (var arg in new[] { "-f", "lavfi", "-i", "color=c=blue:s=64x64:r=10:d=1" }) command.ArgumentList.Add(arg);
        if (audio)
            foreach (var arg in new[] { "-f", "lavfi", "-i", "anullsrc=r=48000:cl=mono:d=1" }) command.ArgumentList.Add(arg);
        string[] codecs = container == "webm" ? ["-c:v", "libvpx", "-c:a", "libopus"] : ["-c:v", "libx264", "-bf", "0", "-c:a", "aac"];
        foreach (var arg in codecs.Concat(["-threads", "1",
            "-metadata", "location=" + Location, "-metadata", "title=" + Marker, "-metadata:s:v:0", "handler_name=" + Marker,
            .. container == "webm" ? Array.Empty<string>()
                : ["-movflags", audio ? "frag_keyframe+empty_moov+use_metadata_tags" : "frag_keyframe+empty_moov"],
            "-f", container, "pipe:1"])) command.ArgumentList.Add(arg);
        return await OutputAsync(command);
    }

    private static Task<byte[]> SoundAsync(string directory)
    {
        var command = Command(directory);
        foreach (var arg in new[] { "-f", "lavfi", "-i", "anullsrc=r=48000:cl=mono:d=1", "-c:a", "libopus", "-f", "webm", "pipe:1" })
            command.ArgumentList.Add(arg);
        return OutputAsync(command);
    }

    private static async Task<byte[]> OutputAsync(ProcessStartInfo command)
    {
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
