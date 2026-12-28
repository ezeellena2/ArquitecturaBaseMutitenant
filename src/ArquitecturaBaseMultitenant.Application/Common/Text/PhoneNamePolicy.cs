using ArquitecturaBaseMultitenant.Domain.ValueObjects;

namespace ArquitecturaBaseMultitenant.Application.Common.Text;

/// <summary>
/// A quien se invitó solo por teléfono, las pantallas lo nombran con su número porque no tiene nombre. Con esto las lecturas
/// deciden que ese número no le llegue a la IA, ni en los datos ni en los textos con que se anota a la persona.
/// </summary>
public static class PhoneNamePolicy
{
    public static bool IsPhone(string? name) => PhoneNumber.Create(name).IsSuccess;

    /// <summary>El nombre que puede ver la IA: vacío si en realidad es un teléfono.</summary>
    public static string Visible(string? name) => name is null || IsPhone(name) ? string.Empty : name;

    /// <summary>Lo mismo en una lista, que ya trae el correo: null si el nombre es ese correo, como se muestra a quien todavía no tiene otro.</summary>
    public static string? VisibleBesideEmail(string? name, string? email) =>
        string.Equals(name, email, StringComparison.Ordinal) ? null : Visible(name);
}
