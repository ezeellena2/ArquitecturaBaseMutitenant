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
}
