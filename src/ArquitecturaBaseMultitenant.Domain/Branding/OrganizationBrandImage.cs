using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Domain.Branding;

/// <summary>El logo o el ícono de la organización: la imagen puesta y la anterior, con una versión propia, aparte de los colores.</summary>
public sealed class OrganizationBrandImage : Entity, ITenantOwned, IVersioned
{
    private OrganizationBrandImage() { }

    public Guid TenantId { get; private set; }
    public BrandImageKind Kind { get; private set; }
    public Guid? CurrentFileId { get; private set; }
    public int? CurrentWidth { get; private set; }
    public int? CurrentHeight { get; private set; }
    public BrandImageTone CurrentTone { get; private set; }
    public Guid? PreviousFileId { get; private set; }
    public int? PreviousWidth { get; private set; }
    public int? PreviousHeight { get; private set; }
    public BrandImageTone PreviousTone { get; private set; }
    public uint Version { get; private set; }

    public BrandImage? Current => ImageOf(CurrentFileId, CurrentWidth, CurrentHeight, CurrentTone);
    public BrandImage? Previous => ImageOf(PreviousFileId, PreviousWidth, PreviousHeight, PreviousTone);

    public static OrganizationBrandImage Create(BrandImageKind kind) => new() { Kind = kind };

    /// <summary>Pone otra imagen. La que se saca queda como anterior. Devuelve el archivo que ya no usa nadie.</summary>
    public Guid? Replace(BrandImage image)
    {
        ArgumentNullException.ThrowIfNull(image);
        var released = Current is null ? null : PreviousFileId;
        Set(image, Current ?? Previous);
        return released;
    }

    /// <summary>Saca la imagen puesta, que se puede recuperar. Devuelve el archivo que ya no usa nadie.</summary>
    public Guid? Remove()
    {
        if (Current is not { } current) return null;
        var released = PreviousFileId;
        Set(null, current);
        return released;
    }

    /// <summary>Cambia de lugar la puesta y la anterior.</summary>
    public Result Restore()
    {
        if (Previous is not { } previous) return BrandErrors.PreviousImageMissing;
        Set(previous, Current);
        return Result.Success();
    }

    /// <summary>Olvida la anterior para siempre. Devuelve su archivo para borrarlo.</summary>
    public Result<Guid> ForgetPrevious()
    {
        if (PreviousFileId is not { } released) return BrandErrors.PreviousImageMissing;
        Set(Current, null);
        return released;
    }

    private void Set(BrandImage? current, BrandImage? previous)
    {
        (CurrentFileId, CurrentWidth, CurrentHeight, CurrentTone) =
            (current?.FileId, current?.Width, current?.Height, current?.Tone ?? BrandImageTone.Neutral);
        (PreviousFileId, PreviousWidth, PreviousHeight, PreviousTone) =
            (previous?.FileId, previous?.Width, previous?.Height, previous?.Tone ?? BrandImageTone.Neutral);
    }

    private static BrandImage? ImageOf(Guid? fileId, int? width, int? height, BrandImageTone tone) =>
        fileId is { } id && width is { } w && height is { } h ? new BrandImage(id, w, h, tone) : null;
}
