using ArquitecturaBaseMultitenant.Application.Resources;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Common.Validation;

/// <summary>Errores de negocio que se muestran bajo un campo del formulario.</summary>
internal static class FieldErrors
{
    public static ValidationError On(Error error, string field)
    {
        ArgumentNullException.ThrowIfNull(error);
        return On(error, field, ErrorTexts.Find(error.Code) ?? error.Code);
    }

    /// <summary>
    /// El mismo error de negocio, con su código, y bajo el campo un texto ya armado con el dato que solo conoce el servicio (por
    /// ejemplo, el máximo que fija la plataforma al guardar).
    /// </summary>
    public static ValidationError On(Error error, string field, string message)
    {
        ArgumentNullException.ThrowIfNull(error);
        ArgumentException.ThrowIfNullOrWhiteSpace(field);
        ArgumentException.ThrowIfNullOrWhiteSpace(message);

        return new ValidationError(
            error.Code,
            error.Description,
            new Dictionary<string, string[]>(StringComparer.Ordinal)
            {
                [RequestValidator.ToFieldName(field)] = [message],
            });
    }

    public static ValidationError Validation(string field, string message) => Validation((field, message));

    public static ValidationError Validation(params (string Field, string Message)[] fields)
    {
        ArgumentNullException.ThrowIfNull(fields);
        if (fields.Length == 0)
        {
            throw new ArgumentException("At least one field error is required.", nameof(fields));
        }

        var errors = new Dictionary<string, List<string>>(fields.Length, StringComparer.Ordinal);
        foreach (var (field, message) in fields)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(field);
            ArgumentException.ThrowIfNullOrWhiteSpace(message);
            var name = RequestValidator.ToFieldName(field);
            if (!errors.TryGetValue(name, out var messages))
            {
                messages = [];
                errors[name] = messages;
            }

            if (!messages.Contains(message, StringComparer.Ordinal))
            {
                messages.Add(message);
            }
        }

        return new ValidationError(errors.ToDictionary(pair => pair.Key, pair => pair.Value.ToArray(), StringComparer.Ordinal));
    }
}
