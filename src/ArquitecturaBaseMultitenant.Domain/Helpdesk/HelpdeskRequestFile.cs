using ArquitecturaBaseMultitenant.Domain.Common;

namespace ArquitecturaBaseMultitenant.Domain.Helpdesk;

/// <summary>Posición de una captura en el pedido. El archivo y sus metadatos quedan en el núcleo.</summary>
public sealed class HelpdeskRequestFile : ITenantOwned
{
    private HelpdeskRequestFile() { }

    public Guid TenantId { get; private set; }
    public Guid RequestId { get; private set; }
    public Guid FileId { get; private set; }
    public int Position { get; private set; }

    public static HelpdeskRequestFile Create(Guid requestId, Guid storedFileId, int position)
    {
        if (requestId == Guid.Empty) throw new ArgumentException("The request id cannot be empty.", nameof(requestId));
        if (storedFileId == Guid.Empty) throw new ArgumentException("The file id cannot be empty.", nameof(storedFileId));
        ArgumentOutOfRangeException.ThrowIfNegative(position);
        return new HelpdeskRequestFile { RequestId = requestId, FileId = storedFileId, Position = position };
    }
}
