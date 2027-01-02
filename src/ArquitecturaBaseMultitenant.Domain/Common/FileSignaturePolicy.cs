namespace ArquitecturaBaseMultitenant.Domain.Common;

/// <summary>Recognizes trusted file headers; each feature chooses its allowed media types.</summary>
public static class FileSignaturePolicy
{
    public static bool Matches(string? mediaType, ReadOnlySpan<byte> header) => mediaType switch
    {
        FileMediaTypes.Png => header.StartsWith(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }),
        FileMediaTypes.Jpeg => header.StartsWith(new byte[] { 0xff, 0xd8, 0xff }),
        FileMediaTypes.Webp => header.Length >= 12 && header[..4].SequenceEqual("RIFF"u8) && header[8..12].SequenceEqual("WEBP"u8),
        FileMediaTypes.Pdf => header.StartsWith("%PDF-"u8),
        _ => false,
    };
}

/// <summary>Tipos de contenido compartidos por las políticas de archivos.</summary>
public static class FileMediaTypes
{
    public const string Png = "image/png";
    public const string Jpeg = "image/jpeg";
    public const string Webp = "image/webp";
    public const string Pdf = "application/pdf";
    public const string Word = "application/msword";
    public const string Excel = "application/vnd.ms-excel";
    public const string PowerPoint = "application/vnd.ms-powerpoint";
    public const string WordOpenXml = "application/vnd.openxmlformats-officedocument.wordprocessingml.document";
    public const string ExcelOpenXml = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";
    public const string PowerPointOpenXml = "application/vnd.openxmlformats-officedocument.presentationml.presentation";
    public const string PlainText = "text/plain";
    public const string Json = "application/json";
    public const string Csv = "text/csv";
    public const string AudioAac = "audio/aac";
    public const string AudioAmr = "audio/amr";
    public const string AudioMpeg = "audio/mpeg";
    public const string AudioMp4 = "audio/mp4";
    public const string AudioWebm = "audio/webm";
    public const string AudioOgg = "audio/ogg";
    public const string VideoMp4 = "video/mp4";
    public const string Video3Gpp = "video/3gpp";
    public const string VideoQuickTime = "video/quicktime";
    public const string VideoWebm = "video/webm";
    /// <summary>Lo que se puede recibir para convertir. Siempre se guarda como MP4.</summary>
    public static IReadOnlyList<string> ConvertibleVideos { get; } = Array.AsReadOnly(new[] { VideoMp4, VideoQuickTime, VideoWebm });
    public static IReadOnlyList<string> Images { get; } = Array.AsReadOnly(new[] { Png, Jpeg, Webp });
}
