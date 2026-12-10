using ArquitecturaBaseMultitenant.Domain.Forms;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;

/// <summary>
/// Los topes de producto y técnicos de un formulario, su borrador y sus publicaciones (E14, §4 y §5), publicados en el contrato y
/// controlados por <c>GrowingCollectionContractTests</c>.
/// </summary>
public static class FormLimits
{
    /// <summary>Tamaño máximo del cuerpo JSON al crear o guardar un borrador (256 KiB).</summary>
    public const long MaxSaveRequestBytes = 256 * 1024;
    /// <summary>Preguntas de un formulario (§4).</summary>
    public const int MaxQuestions = 40;
    /// <summary>Títulos de sección de un formulario (§14).</summary>
    public const int MaxSectionTitles = 50;
    /// <summary>Opciones propias en una pregunta «Elegir una» (§4).</summary>
    public const int MaxQuestionOptions = 50;
    /// <summary>Opciones en una pregunta «Elegir varias», propias o de un catálogo (§4).</summary>
    public const int MaxMultiChoiceOptions = 20;
    /// <summary>Opciones ofrecidas en una pregunta «Elegir una» de un catálogo (§4).</summary>
    public const int MaxCatalogChoiceOptions = 200;
    /// <summary>Problemas que devuelve una comprobación o una publicación (§5).</summary>
    public const int MaxPublicationIssues = 200;
    /// <summary>Cambios respecto de la versión activa al comprobar la publicación (hasta 40 quitadas + 40 agregadas o cambiadas).</summary>
    public const int MaxPublicationChanges = 80;
    /// <summary>Condiciones combinadas al filtrar respuestas de un formulario (E15, §Contrato).</summary>
    public const int MaxRecordFilterConditions = FormRecordCondition.MaxConditions;
    /// <summary>Valores admitidos por lista en los filtros de respuestas (<c>companies</c>, <c>respondents</c>, <c>versions</c> y <c>values</c>, E15).</summary>
    public const int MaxRecordFilterValues = FormRecordCondition.MaxValues;
    /// <summary>Dimensiones pedidas en una lectura de facetas de respuestas (E15).</summary>
    public const int MaxFacetDimensions = 100;
    /// <summary>Opciones devueltas por dimensión en la vista inicial de facetas de respuestas (E15).</summary>
    public const int MaxFacetPreviewOptions = 20;
    /// <summary>
    /// Claves de columnas visibles enviadas al exportar respuestas a Excel (E15): las columnas de una hoja de Excel (XFD). La planilla
    /// no tiene tope de columnas (cada pregunta de catálogo suma una por campo sellado, y las retiradas quedan), así que el tope es el
    /// del archivo y no uno de la pantalla.
    /// </summary>
    public const int MaxVisibleColumnKeys = 16_384;
    /// <summary>Respuestas máximas que se pueden exportar en un archivo Excel (E15).</summary>
    public const int MaxExportRecords = 10_000;
    /// <summary>Filas de datos máximas que se pueden exportar en un archivo Excel, tras expandir los ítems (E19).</summary>
    public const int MaxExportRows = 100_000;
    /// <summary>Períodos máximos del eje temporal del tablero de respuestas (E15).</summary>
    public const int MaxDashboardBuckets = 366;
    /// <summary>Filas máximas por tarjeta de opciones o personas en el tablero de respuestas (E15).</summary>
    public const int MaxDashboardBreakdownRows = 6;
    /// <summary>Claves máximas combinadas entre <c>hiddenCards</c> y <c>countBy</c> en los ajustes del tablero (E15).</summary>
    public const int MaxDashboardSettingKeys = FormDashboardSettings.MaxKeys;
}
