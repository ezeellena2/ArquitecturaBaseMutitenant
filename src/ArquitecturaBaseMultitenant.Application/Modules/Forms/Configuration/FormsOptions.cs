using ArquitecturaBaseMultitenant.Domain.Forms;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Configuration;

/// <summary>Las opciones técnicas de Formularios (<c>Forms:*</c>). Son de capacidad, no reglas de negocio: no van en pantalla (270).</summary>
public sealed class FormsOptions
{
    public const string SectionName = "Forms";
    public FormCatalogFileOptions CatalogFiles { get; set; } = new();
    public FormMetaCallOptions MetaCalls { get; set; } = new();
    public FormRecordExportOptions RecordExports { get; set; } = new();
    public FormEntryUploadOptions Uploads { get; set; } = new();
    /// <summary>Escucha la cola <c>formpublications</c> en esta copia (KAN-699).</summary>
    public bool PublicationWorkerEnabled { get; set; } = true;
    /// <summary>Escucha la cola <c>forms</c> (acciones y documentos) en esta copia, aparte de las publicaciones (KAN-699).</summary>
    public bool ActionWorkerEnabled { get; set; } = true;
    /// <summary>Abre la escritura de adjuntos solo cuando los despachadores admitidos leen el payload con documentos.</summary>
    public bool EnableDocumentNotices { get; set; }
    /// <summary>Abre la edición del emoji. Se apaga en un despliegue escalonado hasta retirar las copias que no lo leen (ADR 0060).</summary>
    public bool IconEditingEnabled { get; set; }
    /// <summary>Agrega el emoji al nombre del formulario en los mensajes de WhatsApp. Aprobado solo para el canal simulado (KAN-882).</summary>
    public bool IconsInWhatsApp { get; set; }
    public TimeSpan PublicationLeaseDuration { get; set; } = TimeSpan.FromMinutes(2);
    public int DocumentReadsPerPersonPerDay { get; set; } = 10;
    public int DocumentReadsPerOrganizationPerDay { get; set; } = 50;

    /// <summary>Al menos una operación por organización, la instalación con lugar para una organización entera, plazos y cupo de Meta acotados.</summary>
    public static bool IsValid(FormsOptions options) =>
        options?.CatalogFiles is { MaxPerOrganization: >= 1 and <= 1000 } files
        && files.MaxPerInstallation >= files.MaxPerOrganization && files.MaxPerInstallation <= 10_000
        && files.BodyTimeout > TimeSpan.Zero && files.BodyTimeout <= FormWorkLease.MaxDuration
        && files.RequestTimeout >= files.BodyTimeout && files.RequestTimeout <= FormWorkLease.MaxDuration
        && options.MetaCalls is { PerOrganizationPerMinute: >= 1 and <= 10_000 }
        && options.RecordExports is { Budget: var budget } && budget > TimeSpan.Zero && budget <= FormWorkLease.MaxDuration
        && options.Uploads is { ConcurrencyLimit: >= 1 and <= 100, QueueLimit: >= 0 and <= 1000 } uploads
        && uploads.QueuePerOrganization > 0 && uploads.QueuePerOrganization <= Math.Max(1, uploads.QueueLimit)
        && uploads.BodyTimeout > TimeSpan.Zero && uploads.BodyTimeout <= TimeSpan.FromMinutes(5)
        && options.PublicationLeaseDuration > TimeSpan.Zero
        && options.DocumentReadsPerPersonPerDay is >= 1 and <= 10_000
        && options.DocumentReadsPerOrganizationPerDay is >= 1 and <= 10_000;
}

/// <summary>Capacidad de cada copia y plazo de lectura para la carga web.</summary>
public sealed class FormEntryUploadOptions
{
    public int ConcurrencyLimit { get; set; } = 2;
    public int QueueLimit { get; set; } = 8;
    public int QueuePerOrganization { get; set; } = 2;
    public TimeSpan BodyTimeout { get; set; } = TimeSpan.FromMinutes(2);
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
/// Cuánto puede tardar en leer y escribir sus respuestas el Excel de un formulario (<c>Forms:RecordExports:Budget</c>, 30 s por
/// defecto; E15, B8): pasado ese plazo, 503 <c>Forms.RecordExport.TimedOut</c> y suelta la barrera. No pasa la vida de la barrera.
/// </summary>
public sealed class FormRecordExportOptions
{
    public TimeSpan Budget { get; set; } = TimeSpan.FromSeconds(30);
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
