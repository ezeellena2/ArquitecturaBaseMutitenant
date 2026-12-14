# Correos electrónicos

**Regla:** toda dirección de correo pasa por el value object `Email`, que la **normaliza** y la **valida** una sola vez. Se guarda normalizada, y la comparación y la unicidad usan ese valor.

## Cómo se hace
1. El contrato de entrada (`*HttpRequest` y el `*Request` de Application) recibe `string?`.
2. El validador usa `ValidEmail()`, `OptionalValidEmail()` o `ContactEmailOrPhone(...)` ([validacion](validacion.md)).
3. El servicio arma el `Email` con `EmailInput.Parse` o `EmailInput.ParseOptional`, que atan el error `Users.Email.Invalid` al campo.
4. De ahí en más, entidades, `*Row`, `*Response` y modelos internos usan `Email`, nunca `string`. EF lo mapea solo con `EmailConvention`, como `varchar(254)`.

```csharp
public static Result<Email> Parse(string? value, string field)
{
    var email = Email.Create(value);
    return email.IsSuccess ? email.Value : FieldErrors.Validation(field, ValidationTexts.EmailInvalid);
}
```
### Qué hace `Email.Create`
- Recorta los bordes, normaliza a NFC y pasa **todo a minúsculas**.
- Convierte un dominio con acentos a ASCII (`ñandú.com.ar` → `xn--and-6ma2c.com.ar`) en `Value`, para comparar y enviar; `DisplayValue` guarda la forma legible para mostrar.
- Valida una sola `@`; la parte local, dot-atom de 1 a 64 bytes UTF-8, sin separadores, controles ni caracteres de formato; el dominio, con punto y sin espacios; el total canónico, hasta `Email.MaxLength` (254) bytes UTF-8.
### Dónde vive el correo de una cuenta
- **La única fuente** son los métodos de ingreso, `identity.LoginMethods`; el índice único `(Type, Value)` de los verificados da la unicidad en todo el sistema ([ADR 0033](../decisions/0033-metodos-de-ingreso.md), [multitenancy.md §12](../architecture/multitenancy.md#12-caché-locks-unicidad)).
- `LoginMethod.Value` es texto genérico por tipo; con `Type = Email` se llena solo con el valor de `Email.Create`.
- `ApplicationUser.Email` y `NormalizedEmail` (heredadas de Identity) son copias del correo principal, sin índice único, que mantiene el servicio de métodos de ingreso. Nunca se leen para buscar.
- Cómo responde el ingreso con un correo sin cuenta: [Identidad](../features/identidad.md) ([ADR 0043](../decisions/0043-las-pantallas-dicen-si-hay-cuenta.md)). Lo que sale por correo cuenta en los topes diarios ([cuotas](cuotas.md), [ADR 0063](../decisions/0063-topes-de-correo-de-la-plataforma.md)).
### Front
- `z.string().trim().toLowerCase().email()` solo guía con los mismos casos; decide el back.

## Prohibido
| Qué | Por qué | Lo frena |
|---|---|---|
| Un `string` suelto para un correo en una entidad, un modelo o una respuesta | se saltea la normalización | `EmailPropertyTests` |
| Una expresión regular propia | ya valida `Email.Create` | la revisión (ningún test) |
| Trucos de un proveedor, como sacar los puntos o lo que va después del `+` en Gmail | mezclarían personas distintas | la revisión (ningún test) |
| Comparar sin normalizar | dos escrituras del mismo correo no coinciden | la revisión (ningún test) |
| Mostrar un correo completo en un log | es un dato personal: va `PersonalDataMask.Email` (`lu•••@gmail.com`) | `SensitiveToStringLoggingTests` (solo los contratos), la revisión |

| Excepción | Dónde | Motivo |
|---|---|---|
| `string` con `Type = Email` | `LoginMethod.Value` | columna genérica de todos los métodos; se escribe solo desde `Email` |
| Copias de Identity | `ApplicationUser.Email`, `NormalizedEmail` | las hereda `IdentityUser`; las declara `EmailPropertyTests` |
| `Email.Value` en `TextValue` | respuesta de Formularios de tipo correo | columna genérica; se escribe solo con `FormRecordValue.ForEmail` |
## Copiá de
- `Domain/ValueObjects/Email.cs` · `Application/Common/Validation/EmailInput.cs`
## Lo verifica
- `EmailPropertyTests` (E1): ningún tipo de Domain, Infrastructure ni modelo de Application expone un correo como `string`, salvo pedidos y consultas de entrada.
- `EmailTests` (E1): la normalización, los largos y el formato dan el mismo valor canónico para entradas equivalentes.
- `SensitiveToStringLoggingTests` (E1): los contratos con datos sensibles no los muestran en `ToString`.
## Detalle
[backend.md §20](../architecture/backend-datos.md#20-reglas-de-datos-que-se-aplican-solas)
