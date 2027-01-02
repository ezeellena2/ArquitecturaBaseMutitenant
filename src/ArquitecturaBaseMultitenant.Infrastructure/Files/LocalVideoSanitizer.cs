using System.ComponentModel;
using System.Globalization;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Files;
using ArquitecturaBaseMultitenant.Application.Models.Files;
using ArquitecturaBaseMultitenant.Domain.Common;

namespace ArquitecturaBaseMultitenant.Infrastructure.Files;

/// <summary>
/// El MP4 o MOV del teléfono y el WebM del navegador se abren con acceso aleatorio, cada uno con su lector fijo. Solo se libera una
/// nueva codificación MP4 verificada de imagen y audio.
/// </summary>
internal sealed class LocalVideoSanitizer(string toolDirectory, TimeSpan? deadline = null) : IVideoSanitizer
{
    private static string Extension => OperatingSystem.IsWindows() ? ".exe" : string.Empty;
    private string Encoder => Path.Combine(toolDirectory, "ffmpeg" + Extension);
    private string Probe => Path.Combine(toolDirectory, "ffprobe" + Extension);
    public VideoToolStatus Status => string.IsNullOrWhiteSpace(toolDirectory) ? VideoToolStatus.NotConfigured
        : Path.IsPathFullyQualified(toolDirectory) && File.Exists(Encoder) && File.Exists(Probe)
            ? VideoToolStatus.Ready : VideoToolStatus.Missing;

    private static readonly SemaphoreSlim Slot = new(1);
    private const string Source = "source.video";
    private static readonly string[] IsoReader = ["-f", "mov", "-enable_drefs", "0", "-use_absolute_path", "0"];
    private static readonly string[] WebmReader = ["-f", "matroska"];
    private static string[] Encode(string mediaType) =>
    [
        "-nostdin", "-hide_banner", "-loglevel", "error", "-xerror", "-max_alloc", "67108864",
        "-protocol_whitelist", "file", .. mediaType == FileMediaTypes.VideoWebm ? WebmReader : IsoReader,
        "-threads", "1", "-max_pixels", "16777216", "-i", Source,
        "-map", "0:V:0", "-map", "0:a:0?", "-map_metadata", "-1", "-map_metadata:s", "-1", "-map_chapters", "-1",
        "-filter_threads", "1", "-vf", "sidedata=mode=delete,pad=ceil(iw/2)*2:ceil(ih/2)*2",
        "-c:v", "libx264", "-pix_fmt", "yuv420p", "-preset", "veryfast", "-bf", "0", "-threads", "2",
        "-c:a", "aac", "-ac", "2", "-fflags", "+bitexact", "-movflags", "frag_keyframe+empty_moov+default_base_moof",
        "-frag_duration", "1000000", "-f", "mp4", "pipe:1",
    ];
    private static readonly string[] Inspect =
    [
        "-v", "error", "-protocol_whitelist", "file", .. IsoReader,
        "-show_entries", "format=duration:format_tags:stream=codec_type,codec_name:stream_tags:chapter=id",
        "-of", "json", "clean.mp4",
    ];

    public async Task<TimeSpan?> SanitizeAsync(Stream source, Stream clean, string mediaType, long maxBytes, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (!FileMediaTypes.ConvertibleVideos.Contains(mediaType) || !source.CanRead || !source.CanSeek || source.Length is <= 0
            || source.Length > maxBytes || !clean.CanWrite || !clean.CanSeek || clean.Length != 0 || clean.Position != 0
            || Status != VideoToolStatus.Ready) return null;
        var encoder = Encoder;
        var probe = Probe;

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(deadline ?? TimeSpan.FromMinutes(3));
        try
        {
            await Slot.WaitAsync(timeout.Token);
            try { return await ConvertAsync(source, clean, mediaType, maxBytes, encoder, probe, timeout.Token); }
            finally { Slot.Release(); }
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { return null; }
        catch (Exception error) when (error is IOException or Win32Exception or UnauthorizedAccessException or JsonException)
        {
            return null;
        }
    }

    private static async Task<TimeSpan?> ConvertAsync(Stream source, Stream clean, string mediaType, long limit, string encoder,
        string probe, CancellationToken ct)
    {
        var header = new byte[32];
        source.Position = 0;
        var count = await source.ReadAtLeastAsync(header, header.Length, false, ct);
        source.Position = 0;
        if (count < header.Length || !FileAudioVideoInspection.HoldsConvertibleVideo(source, header, mediaType)) return null;
        source.Position = 0;
        var folder = Directory.CreateTempSubdirectory("video-");
        var inputPath = Path.Combine(folder.FullName, Source);
        var outputPath = Path.Combine(folder.FullName, "clean.mp4");
        try
        {
            await using (var input = Create(inputPath))
            {
                if (!await BoundedVideoProcess.CopyAsync(source, input, limit, ct) || source.Length != input.Length) return null;
            }
            await using (var output = Create(outputPath))
            {
                if (!await BoundedVideoProcess.RunAsync(encoder, folder.FullName, Encode(mediaType), output, limit, ct)
                    || output.Length == 0) return null;
            }
            using var report = new MemoryStream();
            if (!await BoundedVideoProcess.RunAsync(probe, folder.FullName, Inspect, report, 16 * 1024, ct)) return null;
            report.Position = 0;
            using var metadata = await JsonDocument.ParseAsync(report, cancellationToken: ct);
            if (VerifiedDuration(metadata.RootElement) is not { } duration) return null;
            await using var verified = File.OpenRead(outputPath);
            return await BoundedVideoProcess.CopyAsync(verified, clean, limit, ct) ? duration : null;
        }
        finally
        {
            File.Delete(inputPath);
            File.Delete(outputPath);
            folder.Delete();
        }
    }

    private static FileStream Create(string path)
    {
        var options = new FileStreamOptions
        {
            Mode = FileMode.CreateNew,
            Access = FileAccess.Write,
            Share = FileShare.None,
            Options = FileOptions.Asynchronous,
        };
        if (!OperatingSystem.IsWindows()) options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
        return new FileStream(path, options);
    }

    private static TimeSpan? VerifiedDuration(JsonElement root)
    {
        if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("format", out var format)
            || !AllowedTags(format) || !format.TryGetProperty("duration", out var duration)
            || duration.ValueKind != JsonValueKind.String
            || !decimal.TryParse(duration.GetString(), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var seconds)
            || seconds <= 0 || seconds > int.MaxValue
            || !root.TryGetProperty("streams", out var streams) || streams.ValueKind != JsonValueKind.Array
            || streams.GetArrayLength() is < 1 or > 2
            || root.TryGetProperty("chapters", out var chapters) && (chapters.ValueKind != JsonValueKind.Array || chapters.GetArrayLength() > 0))
            return null;

        var index = 0;
        foreach (var stream in streams.EnumerateArray())
        {
            if (!AllowedTags(stream) || !stream.TryGetProperty("codec_type", out var type)
                || !stream.TryGetProperty("codec_name", out var codec)
                || !type.ValueEquals(index == 0 ? "video" : "audio") || !codec.ValueEquals(index == 0 ? "h264" : "aac"))
                return null;
            index++;
        }
        return TimeSpan.FromTicks((long)decimal.Ceiling(seconds * TimeSpan.TicksPerSecond));
    }

    private static bool AllowedTags(JsonElement item)
    {
        if (item.ValueKind != JsonValueKind.Object) return false;
        if (!item.TryGetProperty("tags", out var tags)) return true;
        return tags.ValueKind == JsonValueKind.Object && tags.EnumerateObject().All(tag =>
            tag.Name is "major_brand" or "minor_version" or "compatible_brands" or "language" or "handler_name" or "vendor_id" or "encoder");
    }
}
