namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;

public enum WhatsAppMediaOutcome
{
    Success,
    Unavailable,
    Rejected,
}

/// <summary>Contenido y metadatos declarados por Meta. Se verifican al ingresar el archivo.</summary>
public sealed record WhatsAppMediaDownload(string Id, string MediaType, long ByteLength, string Sha256, Stream Content)
{
    public override string ToString() => nameof(WhatsAppMediaDownload);
}

public sealed record WhatsAppMediaDownloadResult<T>(WhatsAppMediaOutcome Outcome, T? Value = default, int? MetaErrorCode = null)
{
    public override string ToString() => $"{nameof(WhatsAppMediaDownloadResult<>)} {{ {Outcome} }}";
}

public sealed record WhatsAppMediaUploadResult(WhatsAppMediaOutcome Outcome, string? MediaId = null, int? MetaErrorCode = null)
{
    public override string ToString() => $"{nameof(WhatsAppMediaUploadResult)} {{ {Outcome} }}";
}
