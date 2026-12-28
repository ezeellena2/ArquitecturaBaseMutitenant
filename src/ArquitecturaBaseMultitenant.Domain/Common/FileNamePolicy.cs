using System.Globalization;
using System.Text;

namespace ArquitecturaBaseMultitenant.Domain.Common;

/// <summary>Ajusta el nombre y la extensión de la descarga al tipo de archivo verificado.</summary>
public static class FileNamePolicy
{
    public static string ForDownload(string? fileName, string verifiedMediaType, string fallbackName)
    {
        var original = (fileName ?? string.Empty).AsSpan();
        var leaf = original[(original.LastIndexOfAny('/', '\\') + 1)..];
        var safe = new StringBuilder();
        foreach (var rune in leaf.EnumerateRunes())
        {
            if (Rune.GetUnicodeCategory(rune) is UnicodeCategory.Format or UnicodeCategory.Control) continue;
            if (rune.IsAscii && "<>:\"/\\|?*".Contains((char)rune.Value, StringComparison.Ordinal)) continue;
            if (safe.Length + rune.Utf16SequenceLength > TextLimits.FileDownloadName) break;
            safe.Append(rune.ToString());
        }
        var name = safe.ToString().Trim(' ', '.');
        var extensionStart = name.LastIndexOf('.');
        var stem = extensionStart < 0 ? name : name[..extensionStart].TrimEnd(' ', '.');
        return (stem.Length == 0 ? fallbackName : stem) + "." + Extension(verifiedMediaType);
    }

    private static string Extension(string mediaType) => mediaType switch
    {
        FileMediaTypes.Jpeg => "jpg",
        FileMediaTypes.Png => "png",
        FileMediaTypes.Webp => "webp",
        FileMediaTypes.Pdf => "pdf",
        FileMediaTypes.Word => "doc",
        FileMediaTypes.Excel => "xls",
        FileMediaTypes.PowerPoint => "ppt",
        FileMediaTypes.WordOpenXml => "docx",
        FileMediaTypes.ExcelOpenXml => "xlsx",
        FileMediaTypes.PowerPointOpenXml => "pptx",
        FileMediaTypes.PlainText => "txt",
        FileMediaTypes.Json => "json",
        FileMediaTypes.AudioAac => "aac",
        FileMediaTypes.AudioAmr => "amr",
        FileMediaTypes.AudioMpeg => "mp3",
        FileMediaTypes.AudioMp4 => "m4a",
        FileMediaTypes.AudioWebm => "webm",
        FileMediaTypes.AudioOgg => "ogg",
        FileMediaTypes.VideoMp4 => "mp4",
        FileMediaTypes.Video3Gpp => "3gp",
        _ => throw new ArgumentOutOfRangeException(nameof(mediaType), "A verified media type is required."),
    };
}
