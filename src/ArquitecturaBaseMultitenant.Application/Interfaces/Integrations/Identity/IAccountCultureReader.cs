namespace ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Identity;

/// <summary>
/// El idioma preferido de la cuenta activa de quien recibe un formulario (E14, T6 y T10): por su id de cuenta (un miembro) o por un
/// teléfono verificado (un contacto con cuenta pública). Cuentas inactivas, eliminadas o de operadores de Plataforma no exponen cultura.
/// </summary>
public interface IAccountCultureReader
{
    Task<string?> FindByUserIdAsync(Guid userId, CancellationToken cancellationToken);

    Task<string?> FindByVerifiedPhoneAsync(string phoneNumber, CancellationToken cancellationToken);
}
