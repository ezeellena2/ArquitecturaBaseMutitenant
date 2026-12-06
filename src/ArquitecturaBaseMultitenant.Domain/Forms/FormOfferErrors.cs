using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Domain.Forms;

/// <summary>
/// Errores al armar la oferta de las preguntas «De un catálogo» para un destinatario (E14, §4, y sus filtros, E16); los textos están
/// en FormsTexts.
/// </summary>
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

    public const string RecipientDataMissingCode = "Forms.Offer.RecipientDataMissing";
    /// <summary>A quien lo recibe le falta el dato de un filtro según quien lo recibe (E16): <c>dataName</c> es el nombre del dato.</summary>
    public static Error RecipientDataMissing(string dataName) =>
        Error.Conflict(RecipientDataMissingCode, "The recipient is missing a data item.",
            new Dictionary<string, object?> { [DataNameKey] = dataName });

    public const string FilterUnavailableCode = "Forms.Offer.FilterUnavailable";
    /// <summary>Un filtro de la versión dejó de funcionar: el campo, el valor o el dato ya no sirven (E16).</summary>
    public static readonly Error FilterUnavailable =
        Error.Conflict(FilterUnavailableCode, "The filter stopped working. Tell whoever manages the forms.");

    public const string NotForCustomersCode = "Forms.Offer.NotForCustomers";
    /// <summary>Una pregunta filtra según quien lo recibe y el destinatario es un cliente, que no tiene datos de las personas (E16).</summary>
    public static readonly Error NotForCustomers =
        Error.Conflict(NotForCustomersCode, "It can't be sent to a customer: a question depends on a person's data.");

    /// <summary>El dato del problema de <see cref="RecipientDataMissing"/>: el nombre del dato que falta.</summary>
    public const string DataNameKey = "dataName";
}
