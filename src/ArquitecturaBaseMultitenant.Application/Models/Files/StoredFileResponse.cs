namespace ArquitecturaBaseMultitenant.Application.Models.Files;

public sealed record StoredFileResponse(Stream Content, string MediaType, string FileName, StoredFileDelivery Delivery)
{
    public override string ToString() => nameof(StoredFileResponse);
}

/// <summary>Un archivo generado por un caso de uso que se entrega como adjunto.</summary>
public interface IGeneratedFileResponse
{
    Stream Content { get; }

    string MediaType { get; }

    string FileName { get; }
}
