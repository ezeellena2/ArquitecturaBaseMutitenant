using ArquitecturaBaseMultitenant.Domain.Common;

namespace ArquitecturaBaseMultitenant.Domain.Helpdesk;

/// <summary>Parte provisional en el diario del almacén. La clave solo sirve para ensamblar esta reserva.</summary>
public sealed class HelpdeskVideoBlock : ITenantOwned
{
    private HelpdeskVideoBlock() { }

    public Guid TenantId { get; private set; }
    public Guid GrantId { get; private set; }
    public int Index { get; private set; }
    public int Length { get; private set; }
    public string BlockKey { get; private set; } = string.Empty;

    public static HelpdeskVideoBlock Create(HelpdeskVideoGrant grant, int index, int length, string blockKey)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        var block = new HelpdeskVideoBlock { GrantId = grant.Id, Index = index };
        block.Replace(grant, length, blockKey);
        return block;
    }

    public void Replace(HelpdeskVideoGrant grant, int length, string blockKey)
    {
        if (grant.Id != GrantId || grant.TenantId != TenantId && TenantId != Guid.Empty)
            throw new ArgumentException("A block belongs to a single grant.", nameof(grant));
        if (grant.Consumed || grant.CompletedFileId.HasValue)
            throw new InvalidOperationException("This manifest is sealed.");
        ArgumentException.ThrowIfNullOrWhiteSpace(blockKey);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(blockKey.Length, TextLimits.StorageKey);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(length);
        ArgumentOutOfRangeException.ThrowIfGreaterThan((long)length, grant.ByteLength);
        Length = length;
        BlockKey = blockKey;
    }

    public override string ToString() => nameof(HelpdeskVideoBlock);
}
