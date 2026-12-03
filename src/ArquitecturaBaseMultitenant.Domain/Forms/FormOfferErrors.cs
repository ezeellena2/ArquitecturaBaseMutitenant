using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Domain.Forms;

/// <summary>Errores al armar la oferta de las preguntas «De un catálogo» para un destinatario (E14, §4); los textos están en FormsTexts.</summary>
public static class FormOfferErrors
{
    public const string TooManyOptionsCode = "Forms.Offer.TooManyOptions";
    public static readonly Error TooManyOptions = Error.Conflict(TooManyOptionsCode, "It exceeds WhatsApp's limit.");

    public const string TooFewOptionsCode = "Forms.Offer.TooFewOptions";
    public static readonly Error TooFewOptions = Error.Conflict(TooFewOptionsCode, "It's below the minimum.");

    public const string NoOptionsCode = "Forms.Offer.NoOptions";
    public static readonly Error NoOptions = Error.Conflict(NoOptionsCode, "There are no options.");

    public const string CatalogUnavailableCode = "Forms.Offer.CatalogUnavailable";
    public static readonly Error CatalogUnavailable = Error.Conflict(CatalogUnavailableCode, "The catalog can no longer be used.");

    public const string PresentationInvalidCode = "Forms.Offer.PresentationInvalid";
    public static readonly Error PresentationInvalid = Error.Conflict(PresentationInvalidCode, "An option is empty or too long.");
}
