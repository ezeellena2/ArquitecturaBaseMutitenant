namespace ArquitecturaBaseMultitenant.Application.Models.Files;

/// <summary>Separa lo declarado al subir de los datos que el núcleo verifica al inspeccionar los bytes.</summary>
public sealed record DeclaredFile(string Name, string? MediaType = null, long? ByteLength = null, string? Sha256 = null)
{
    /// <summary>Conserva un PDF que necesita contraseña para poder indicar que no se leyó en la bandeja privada.</summary>
    public bool PreservePdfForPrivateDocumentReview { get; init; }
    /// <summary>Variante seleccionada por el servicio para un uso que declara varias políticas de imagen.</summary>
    public string? ImageVariant { get; init; }

    public override string ToString() => nameof(DeclaredFile);
}

/// <summary>Datos obtenidos del contenido en cada inspección, antes y después de limpiar la imagen.</summary>
public sealed record FileContentInspection(string MediaType, int? Width = null, int? Height = null)
{
    public double? RelativeLuminance { get; init; }
}

public enum FileIntakeRejection { TooLarge, UnsupportedType, HashMismatch, InvalidLength, Damaged }

/// <summary>Identifica los bytes preparados por el núcleo para confirmarlos o descartarlos en la organización de origen.</summary>
public sealed record VerifiedFile(string Use, string StorageKey, string? ThumbnailKey, string FileName, string MediaType,
    long ByteLength, string Sha256, int? Width, int? Height, Guid? OrganizationId)
{
    /// <summary>Luz relativa entre cero y uno de los píxeles visibles, solo en los usos que la solicitan.</summary>
    public double? RelativeLuminance { get; init; }

    public override string ToString() => nameof(VerifiedFile);
}

/// <summary>Los rechazos esperables no conocen los mensajes ni los errores de un módulo.</summary>
public sealed record FileIntakeResult
{
    private FileIntakeResult(VerifiedFile? file, FileIntakeRejection? rejection, long? limit = null) =>
        (File, Rejection, Limit) = (file, rejection, limit);

    public VerifiedFile? File { get; }
    public FileIntakeRejection? Rejection { get; }
    public long? Limit { get; }

    public static FileIntakeResult Accepted(VerifiedFile file) => new(file, null);
    public static FileIntakeResult Rejected(FileIntakeRejection reason) => new(null, reason);
    public static FileIntakeResult TooLarge(long limit) => new(null, FileIntakeRejection.TooLarge, limit);
}
