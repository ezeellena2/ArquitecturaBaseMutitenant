namespace ArquitecturaBaseMultitenant.Domain.Forms;

/// <summary>
/// Un filtro por destinatario de una pregunta «De un catálogo» a mano (E16), guardado en el borrador y sellado con la versión: el
/// campo de las opciones con papel «Filtro» (<see cref="FieldId"/>) es igual a un valor fijo (<see cref="Value"/>, el valor
/// canónico del campo; en uno «De un catálogo», la identidad de la opción) o al dato de quien lo recibe
/// (<see cref="PersonDataId"/>). Los filtros de una pregunta se unen con «y», uno por campo. Que el campo tenga el papel, que el
/// valor sea de su fuente y que el dato tenga la misma fuente que el campo lo comprueba el servicio con el catálogo y los datos.
/// </summary>
public sealed record FormRecipientFilter(Guid FieldId, FormRecipientFilterMode Mode, Guid? PersonDataId, string? Value,
    Guid? SourceFieldId = null)
{
    /// <summary>«Rubro es Frío»: el campo es igual a un valor elegido.</summary>
    public static FormRecipientFilter Fixed(Guid fieldId, string value)
    {
        RequireField(fieldId);
        ArgumentException.ThrowIfNullOrWhiteSpace(value);
        if (value.Length > FormsTextLimits.FieldTextLength) throw new ArgumentException("The value is too long.", nameof(value));
        return new FormRecipientFilter(fieldId, FormRecipientFilterMode.Fixed, null, value);
    }

    /// <summary>«Zona es la zona de quien lo recibe»: el campo es igual al valor del dato de la persona que lo recibe.</summary>
    public static FormRecipientFilter Recipient(Guid fieldId, Guid personDataId)
    {
        RequireField(fieldId);
        if (personDataId == Guid.Empty) throw new ArgumentException("The data item is required.", nameof(personDataId));
        return new FormRecipientFilter(fieldId, FormRecipientFilterMode.Recipient, personDataId, null);
    }

    public static FormRecipientFilter Answer(Guid fieldId, Guid sourceFieldId)
    {
        RequireField(fieldId);
        if (sourceFieldId == Guid.Empty) throw new ArgumentException("The source question is required.", nameof(sourceFieldId));
        return new FormRecipientFilter(fieldId, FormRecipientFilterMode.Answer, null, null, sourceFieldId);
    }

    private static void RequireField(Guid fieldId)
    {
        if (fieldId == Guid.Empty) throw new ArgumentException("The field is required.", nameof(fieldId));
    }
}
