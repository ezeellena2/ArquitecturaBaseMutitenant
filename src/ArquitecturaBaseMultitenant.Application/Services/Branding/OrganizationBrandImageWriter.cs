using ArquitecturaBaseMultitenant.Application.Common.Exceptions;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Branding;
using ArquitecturaBaseMultitenant.Application.Models.Files;
using ArquitecturaBaseMultitenant.Application.Services.Files;
using ArquitecturaBaseMultitenant.Domain.Auditing;
using ArquitecturaBaseMultitenant.Domain.Branding;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Services.Branding;

/// <summary>
/// Cambia una imagen de la marca dentro de la transacción del servicio. El logo queda también en la página pública, que lo
/// muestra en el directorio y lo lee la versión anterior de la aplicación.
/// </summary>
internal sealed class OrganizationBrandImageWriter(IOrganizationBrandRepository repository, IPublicPageRepository pages,
    StoredFileWriter files, IAuditLog auditLog)
{
    internal async Task<Result<OrganizationBrandImage>> ChangeAsync(BrandImageChange change, CancellationToken cancellationToken)
    {
        await repository.LockLogoAsync(cancellationToken);
        var image = await repository.GetImageAsync(change.Kind, cancellationToken);
        if ((image?.Version ?? 0) != change.Version) throw new ConcurrencyConflictException();
        var isNew = image is null;
        image ??= OrganizationBrandImage.Create(change.Kind);
        // El primer cambio guarda el logo viejo: así queda como anterior y no se pierde.
        if (isNew && change.Legacy is { } legacy) image.Replace(Register(legacy));
        // Sin nada puesto no hay qué quitar, salvo un logo viejo que ya no se puede leer: ese se saca igual.
        if (change is { Action: BrandImageAction.Removed, HadLegacy: false } && image.Current is null) return image;
        if (isNew) repository.Add(image);

        var released = Apply(image, change);
        if (released.IsFailure) return released.Error;
        if (released.Value is { } fileId) await files.ReleaseAsync([fileId], cancellationToken);
        if (change is { Kind: BrandImageKind.Logo, Action: not BrandImageAction.PreviousDeleted }
            && await pages.FindAsync(cancellationToken) is { } page)
        {
            var copied = page.SetLogo(change.Content?.Bytes, change.Content?.MediaType, image.CurrentFileId);
            if (copied.IsFailure) return copied.Error;
            pages.MarkUpdated(page);
        }

        auditLog.Record(AuditAction.Updated, nameof(OrganizationBrandImage), image.Id,
            new Dictionary<string, object?> { [change.Kind.ToString() + change.Action] = true });
        return image;
    }

    private Result<Guid?> Apply(OrganizationBrandImage image, BrandImageChange change)
    {
        switch (change.Action)
        {
            case BrandImageAction.Uploaded:
                return Result.Success(image.Replace(Register(change.File!)));
            case BrandImageAction.Removed:
                return Result.Success(image.Remove());
            case BrandImageAction.Restored:
                var restored = image.Restore();
                return restored.IsFailure ? restored.Error : Result.Success<Guid?>(null);
            default:
                var forgotten = image.ForgetPrevious();
                return forgotten.IsFailure ? forgotten.Error : Result.Success<Guid?>(forgotten.Value);
        }
    }

    private BrandImage Register(VerifiedFile file) => new(files.Add(file).Id, file.Width!.Value, file.Height!.Value,
        BrandImage.ToneOf(file.RelativeLuminance!.Value));
}

internal enum BrandImageAction { Uploaded, Removed, Restored, PreviousDeleted }

/// <summary>Lo que ya se validó y se guardó afuera de la transacción. <paramref name="Content"/> es la imagen que queda puesta.</summary>
internal sealed record BrandImageChange(BrandImageKind Kind, BrandImageAction Action, uint Version, VerifiedFile? File = null,
    VerifiedFile? Legacy = null, BrandImageContent? Content = null)
{
    public bool HadLegacy { get; init; }

    public override string ToString() => nameof(BrandImageChange);
}
