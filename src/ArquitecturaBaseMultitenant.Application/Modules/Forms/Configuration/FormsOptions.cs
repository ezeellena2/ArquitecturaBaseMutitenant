using ArquitecturaBaseMultitenant.Domain.Forms;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Configuration;

/// <summary>Las opciones técnicas de Formularios (<c>Forms:*</c>). Son de capacidad, no reglas de negocio: no van en pantalla (270).</summary>
public sealed class FormsOptions
{
    public const string SectionName = "Forms";
    public FormCatalogFileOptions CatalogFiles { get; set; } = new();
    public FormMetaCallOptions MetaCalls { get; set; } = new();
    public bool PublicationWorkerEnabled { get; set; } = true;
    public TimeSpan PublicationWorkerInterval { get; set; } = TimeSpan.FromMilliseconds(200);
    public TimeSpan PublicationLeaseDuration { get; set; } = TimeSpan.FromMinutes(2);

    /// <summary>Al menos una operación por organización, la instalación con lugar para una organización entera, plazos y cupo de Meta acotados.</summary>
    public static bool IsValid(FormsOptions options) =>
        options?.CatalogFiles is { MaxPerOrganization: >= 1 and <= 1000 } files
        && files.MaxPerInstallation >= files.MaxPerOrganization && files.MaxPerInstallation <= 10_000
        && files.BodyTimeout > TimeSpan.Zero && files.BodyTimeout <= FormWorkLease.MaxDuration
        && files.RequestTimeout >= files.BodyTimeout && files.RequestTimeout <= FormWorkLease.MaxDuration
        && options.MetaCalls is { PerOrganizationPerMinute: >= 1 and <= 10_000 }
        && options.PublicationWorkerInterval > TimeSpan.Zero
        && options.PublicationLeaseDuration > TimeSpan.Zero;
}

/// <summary>
/// Tope de costo de consultas interactivas a Meta por organización y minuto (<c>Forms:MetaCalls:PerOrganizationPerMinute</c>, 20 por
/// defecto, E14 §12), contado entre copias en <c>platform.FormMetaCallCounters</c>.
/// </summary>
public sealed class FormMetaCallOptions
{
    public int PerOrganizationPerMinute { get; set; } = 20;
}

/// <summary>
/// Cuántas operaciones de archivo de los catálogos (la vista previa, aplicar y exportar) corren a la vez entre todas las copias
/// (C11) y cuánto pueden durar (KAN-147): por organización, así una no frena a las demás, y en toda la instalación. Valores de piloto.
/// </summary>
public sealed class FormCatalogFileOptions
{
    public int MaxPerOrganization { get; set; } = 2;
    public int MaxPerInstallation { get; set; } = 4;
    /// <summary>Plazo máximo para recibir el cuerpo multipart de una planilla.</summary>
    public TimeSpan BodyTimeout { get; set; } = TimeSpan.FromMinutes(2);
    /// <summary>Plazo total máximo de una subida o exportación de catálogo.</summary>
    public TimeSpan RequestTimeout { get; set; } = TimeSpan.FromMinutes(3);
}
