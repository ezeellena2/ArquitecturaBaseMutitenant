namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;

/// <summary>El estado de un formulario en el listado «Formularios» (E14, §5): publicado si tiene una versión activa, borrador si no.</summary>
public enum FormStatus
{
    Published,
    Draft,
}

/// <summary>El filtro de estado del listado «Formularios» (E14, §5).</summary>
public enum FormStatusFilter
{
    All,
    Published,
    Drafts,
}

/// <summary>Qué cambió en una pregunta del borrador respecto de la versión activa (E14, §5).</summary>
public enum FormPublicationChangeKind
{
    Added,
    Changed,
    Removed,
}

/// <summary>Lo que decide una persona sobre una publicación en <c>NeedsReview</c> («Salió» o «No salió», E14, decisión 175).</summary>
public enum FormPublicationResolutionOutcome
{
    Published,
    NotPublished,
}
