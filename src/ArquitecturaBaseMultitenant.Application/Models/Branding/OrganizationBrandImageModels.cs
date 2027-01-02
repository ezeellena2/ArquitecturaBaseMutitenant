using ArquitecturaBaseMultitenant.Domain.Branding;

namespace ArquitecturaBaseMultitenant.Application.Models.Branding;

/// <summary>Una imagen para pintar. Sin medidas es un logo cargado antes en Página pública, que nadie volvió a dibujar.</summary>
public sealed record BrandImageResponse(Guid Key, int? Width, int? Height, BrandImageTone Tone)
{
    public static BrandImageResponse? Of(BrandImage? image) =>
        image is null ? null : new(image.FileId, image.Width, image.Height, image.Tone);
}

/// <summary>El logo o el ícono con su versión y la imagen anterior, para el editor.</summary>
public sealed record OrganizationBrandImageResponse(uint Version, BrandImageResponse? Current, BrandImageResponse? Previous)
{
    public static readonly OrganizationBrandImageResponse Empty = new(0, null, null);
}

/// <summary>La fila guardada de una imagen.</summary>
public sealed record OrganizationBrandImageRow(Guid Id, BrandImageKind Kind, uint Version, BrandImageResponse? Current, BrandImageResponse? Previous);

/// <summary>Los bytes de una imagen de la marca, que pesa hasta 512 KB.</summary>
public sealed record BrandImageContent(byte[] Bytes, string MediaType)
{
    public override string ToString() => nameof(BrandImageContent);
}

/// <summary>El logo que la organización cargó en Página pública antes de que existiera en Marca.</summary>
public sealed record LegacyLogoRow(Guid Key, BrandImageContent Content);

/// <summary>Lo que confirma la persona al quitar una imagen propuesta por el Asistente.</summary>
public sealed record RemoveBrandImageActionRequest(Guid Key, uint Version);

/// <summary>Una imagen recibida, con la versión que estaba viendo quien la sube.</summary>
public sealed record UploadOrganizationBrandImageRequest(BrandImageKind Kind, Stream? Content, uint? Version)
{
    public override string ToString() => nameof(UploadOrganizationBrandImageRequest);
}
