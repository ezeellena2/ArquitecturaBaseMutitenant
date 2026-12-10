using System.Net.Http.Headers;
using ArquitecturaBaseMultitenant.Application.Models.Files;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

/// <summary>Tipos y topes de WhatsApp para adjuntos del chat. Los límites de Meta son MB decimales.</summary>
public static class WhatsAppChatMediaPolicy
{
    public const string Use = "whatsapp:chat";
    private const long PhotoLimit = 5_000_000;
    private const long AudioVideoLimit = 16_000_000;
    internal const long MaxBytes = WhatsAppChatFileBase.MaxBytes;

    private static readonly (WhatsAppMediaKind Kind, long Limit, string[] Types)[] Groups =
    [
        (WhatsAppMediaKind.Image, PhotoLimit, [FileMediaTypes.Jpeg, FileMediaTypes.Png]),
        (WhatsAppMediaKind.Audio, AudioVideoLimit,
            [FileMediaTypes.AudioAac, FileMediaTypes.AudioAmr, FileMediaTypes.AudioMpeg, FileMediaTypes.AudioMp4, FileMediaTypes.AudioOgg]),
        (WhatsAppMediaKind.Video, AudioVideoLimit, [FileMediaTypes.VideoMp4, FileMediaTypes.Video3Gpp]),
        (WhatsAppMediaKind.Document, MaxBytes,
            [FileMediaTypes.Pdf, FileMediaTypes.Word, FileMediaTypes.Excel, FileMediaTypes.PowerPoint,
             FileMediaTypes.WordOpenXml, FileMediaTypes.ExcelOpenXml, FileMediaTypes.PowerPointOpenXml, FileMediaTypes.PlainText]),
    ];

    private static readonly Dictionary<string, (WhatsAppMediaKind Kind, long Limit)> Types = Groups
        .SelectMany(group => group.Types.Select(type => (type, group.Kind, group.Limit)))
        .ToDictionary(item => item.type, item => (item.Kind, item.Limit), StringComparer.OrdinalIgnoreCase);

    internal static FileUseDefinition Definition { get; } = new(Use,
        Types.ToDictionary(item => item.Key, item => (long?)item.Value.Limit, StringComparer.OrdinalIgnoreCase),
        CreateImageThumbnail: true);

    public static (WhatsAppMediaKind Kind, long Limit)? Find(string? mediaType) =>
        MediaTypeHeaderValue.TryParse(mediaType, out var type)
        && Types.TryGetValue(type.MediaType!, out var entry) ? entry : null;

    internal static string? Normalize(string? mediaType) =>
        MediaTypeHeaderValue.TryParse(mediaType, out var type) ? type.MediaType : null;
}
