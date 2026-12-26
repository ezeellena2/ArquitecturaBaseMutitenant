namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;

/// <summary>
/// Las restricciones únicas del módulo, compartidas por la migración y sus casos de uso. Las dos de las opciones son diferidas
/// (<c>DEFERRABLE INITIALLY DEFERRED</c>, C4): un guardado puede intercambiar códigos o posiciones, y se comprueban al confirmar.
/// El servicio las valida antes, bajo el bloqueo del catálogo; la restricción queda de respaldo.
/// </summary>
public static class UniqueKeys
{
    public const string FormTemplateCategoryPosition = "AK_FormTemplateCategories_Position";
    public const string FormTemplateVersionNumber = "IX_FormTemplateVersions_TemplateId_Number";

    /// <summary>El código de una opción, único por catálogo sin distinguir mayúsculas (<c>CodeNormalized</c>).</summary>
    public const string FormCatalogItemCode = "AK_FormCatalogItems_TenantId_CatalogId_CodeNormalized";
    /// <summary>La posición de una opción, única por catálogo; la maneja el servidor.</summary>
    public const string FormCatalogItemPosition = "AK_FormCatalogItems_TenantId_CatalogId_Position";
    /// <summary>El prefijo de numeración de un formulario, único por organización y nunca reciclado (E14, §3 y §4).</summary>
    public const string FormPrefix = "IX_FormDefinitions_TenantId_Prefix";
    /// <summary>El número correlativo de una versión sellada, único por formulario (E14, §3).</summary>
    public const string FormVersionNumber = "IX_FormVersions_TenantId_DefinitionId_Number";
    /// <summary>Cada versión sellada tiene a lo sumo una publicación asociada (E14, §3).</summary>
    public const string FormPublicationVersion = "IX_FormPublications_TenantId_VersionId";
    /// <summary>Una sola publicación abierta (no terminada en Published o Failed) por formulario (E14, §3).</summary>
    public const string FormPublicationOpen = "IX_FormPublications_TenantId_DefinitionId_Open";
    /// <summary>El número correlativo de una respuesta, único por formulario (E14, §3).</summary>
    public const string FormRecordNumber = "IX_FormRecords_CurrentNumber";
    /// <summary>La clave de idempotencia del origen de una respuesta (<c>whatsapp:&lt;sessionId&gt;</c>), única por organización (E14, §3).</summary>
    public const string FormRecordSourceKey = "IX_FormRecords_TenantId_SourceKey";
    /// <summary>El nombre de un dato de las personas, único por organización también entre los dados de baja (<c>NameNormalized</c>, E16).</summary>
    public const string FormPersonDataName = "IX_FormPersonDataDefinitions_TenantId_NameNormalized";
    /// <summary>La clave de un dato de las personas, única por organización también entre los dados de baja (E16).</summary>
    public const string FormPersonDataKey = "IX_FormPersonDataDefinitions_TenantId_Key";
    /// <summary>
    /// Una sola fila de valores por miembro (E16): dos primeros guardados de la misma persona a la vez son una edición simultánea.
    /// </summary>
    public const string FormPersonDataMember = "IX_FormPersonDataValues_TenantId_MemberId";
    /// <summary>Nombre único de carpeta por nivel/padre dentro de la organización (<c>NULLS NOT DISTINCT</c>, E26).</summary>
    public const string FormFolderName = "UX_FormFolders_TenantId_Parent_Name";
    /// <summary>Clave única de carpeta del sistema por organización (E26).</summary>
    public const string FormFolderSystemKey = "UX_FormFolders_TenantId_SystemKey";
}
