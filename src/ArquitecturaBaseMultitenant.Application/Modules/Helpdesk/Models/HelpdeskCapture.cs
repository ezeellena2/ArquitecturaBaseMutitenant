using ArquitecturaBaseMultitenant.Domain.Common;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;

/// <summary>Una parte del formulario. El contenido se abre recién después de comprobar permiso, cupo y topes.</summary>
public sealed record HelpdeskCapture(string PartName, string FileName, string? MediaType, long Length, Func<Stream> OpenRead)
{
    internal string? ExpectedSha256 { get; init; }

    public const string Use = "helpdesk:capture";
    public const int BytesPerMiB = 1024 * 1024;

    internal static IReadOnlyList<string> Types { get; } = [FileMediaTypes.Png, FileMediaTypes.Jpeg];

    public override string ToString() => nameof(HelpdeskCapture);
}
