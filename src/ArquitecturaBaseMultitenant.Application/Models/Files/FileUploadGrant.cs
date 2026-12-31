namespace ArquitecturaBaseMultitenant.Application.Models.Files;

/// <summary>El servidor obtiene la cuenta, organización y período vigentes. El uso separa los destinos de módulos distintos.</summary>
public sealed record FileUploadOwner(Guid TenantId, Guid UserId, Guid PeriodId, string Use)
{
    public override string ToString() => nameof(FileUploadOwner);
}

/// <summary>Reserva del servidor para un archivo. Una renovación incompleta requiere otro identificador y otras partes.</summary>
public sealed record FileUploadGrant(Guid GrantId, FileUploadOwner Owner, long ByteLength, string MediaType, DateTime ExpiresAtUtc)
{
    internal const int BlockSize = 4 * 1024 * 1024;
    public Guid? CompletedFileId { get; init; }

    public int? BlockLength(int index)
    {
        if (index < 0) return null;
        var offset = (long)index * BlockSize;
        return offset < ByteLength ? (int)Math.Min(BlockSize, ByteLength - offset) : null;
    }

    public override string ToString() => nameof(FileUploadGrant);
}

/// <summary>Parte privada temporal, nunca una descarga ni un archivo listo para vincular al pedido.</summary>
public sealed record FileUploadBlock(Guid GrantId, int Index, int Length, string StorageKey)
{
    public bool BelongsTo(FileUploadGrant grant) => GrantId == grant.GrantId && Length == grant.BlockLength(Index);
    public override string ToString() => nameof(FileUploadBlock);
}
