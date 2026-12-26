# Correos electrónicos

**Regla:** El validador y el servicio comparten la misma regla de normalización y validación en `Email.Create`. Para guardar, comparar y controlar la unicidad usá `Email.Value`.

**Qué se hace con un correo hasta guardarlo:**

```mermaid
flowchart TD
  A["La persona escribe un correo"] -->|"Vacío y es opcional"| N["Queda sin dato"]
  A -->|"Escribe algo"| B["Se recortan los bordes y se pasa a minúsculas"]
  B --> C["Se comprueba que tenga forma de correo"]
  C -->|"No la tiene"| D["Error en el campo"]
  C -->|"La tiene"| E["Se guarda la forma que sirve para comparar"]
```

## Cómo se hace
1. El contrato de entrada (`*HttpRequest` y el `*Request` de Application) recibe `string?`.
2. El validador usa `ValidEmail()`, `OptionalValidEmail()` o `ContactEmailOrPhone(...)` ([validacion](validacion.md)).
3. El servicio usa `EmailInput.Parse` o `ParseOptional`. Si el correo es inválido, devuelven `Validation.Failed` con el mensaje en el campo. `ParseOptional` admite el valor en blanco como `null`.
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
- `parseEmail` en `src/shared/format/email.ts` distingue la forma legible de la canónica. La decisión final la toma el backend.

## Prohibido
| Qué | Por qué | Lo frena |
|---|---|---|
| Un `string` suelto para un correo en una entidad, un modelo o una respuesta | se saltea la normalización | [arnés del cambio](../guides/reglas-del-cambio.md) y `EmailPropertyTests` para propiedades públicas terminadas en `Email` |
| Validar o normalizar por cuenta propia | ya lo resuelve `Email.Create` | el arnés avisa ante usos de `Regex.IsMatch`, `.EmailAddress()` o conversión manual a minúsculas en Application |
| Trucos de un proveedor, como sacar los puntos o lo que va después del `+` en Gmail | mezclarían personas distintas | `EmailTests` conserva puntos y sufijos también en Gmail |
| Comparar sin normalizar | dos escrituras del mismo correo no coinciden | `EmailTests` comprueba igualdad y `SignupTests` rechaza otra alta con distintas mayúsculas |
| Mostrar un correo completo en un log | es un dato personal: va `PersonalDataMask.Email` (`lu•••@gmail.com`) | `SensitiveToStringLoggingTests` (solo los contratos), la revisión |

| Excepción | Dónde | Motivo |
|---|---|---|
| `string` con `Type = Email` | `LoginMethod.Value` | columna genérica de todos los métodos; se escribe solo desde `Email` |
| Copias de Identity | `ApplicationUser.Email`, `NormalizedEmail` | las hereda `IdentityUser`; las declara `EmailPropertyTests` |
| `Email.Value` en `TextValue` | respuesta de Formularios de tipo correo | columna genérica; se escribe solo con `FormRecordValue.ForEmail` |
## Copiá de
- `Domain/ValueObjects/Email.cs` · `Application/Common/Validation/EmailInput.cs`
## Lo verifica
- `EmailPropertyTests` (E1) revisa propiedades públicas de instancia, incluso heredadas, en Domain, Infrastructure.Identity y Application.Models. En este último admite `*Request` y `*Query`.
- `EmailTests` (E1): la normalización, los largos y el formato dan el mismo valor canónico para entradas equivalentes.
- `SensitiveToStringLoggingTests` (E1): los contratos con datos sensibles no los muestran en `ToString`.
## Detalle
[backend.md §20](../architecture/backend-datos.md#20-reglas-de-datos-que-se-aplican-solas)
