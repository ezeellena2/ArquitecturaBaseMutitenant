# Correos electrónicos

**Regla:** toda dirección de correo pasa por el value object `Email`, que la **normaliza** y la **valida** una sola vez. Se guarda normalizada, y la comparación y la unicidad usan ese valor.

## Cómo se hace
- `Email.Create(texto)` devuelve `Result<Email>`:
  1. saca los espacios de los bordes y normaliza a Unicode NFC;
  2. pasa **todo a minúsculas**;
  3. convierte el dominio con acentos a su forma ASCII (IDN: `ñandú.com.ar` → `xn--and-6ma2c.com.ar`) para compararlo y enviarlo, y guarda la forma legible para mostrar;
  4. valida: una sola `@`, parte local dot-atom de 1 a 64 **bytes UTF-8** (sin separadores, controles ni caracteres de formato), dominio con punto y sin espacios, total canónico de hasta 254 **bytes UTF-8**.
- **Error:** `Users.Email.Invalid`, atado al campo.
- **En la base:** `varchar(254)`, ya normalizado. La unicidad en todo el sistema la da el índice único `(Type, Value)` de los métodos verificados de `identity.LoginMethods` (uno pendiente es único solo en su cuenta, D4b), la única fuente de los correos de una cuenta (ADR 0033, [multitenancy.md §12](../architecture/multitenancy.md#12-caché-locks-unicidad)). Las invitaciones pendientes tienen su propio índice único por tenant.
- **Métodos de ingreso:** `LoginMethod.Value` es un texto genérico por tipo. Cuando `Type = Email`, se llena solo con el valor de `Email.Create`, nunca con el texto que llegó en la petición.
- **Pedido de código:** `LoginCodeRequester` busca la cuenta verificada bajo el lock del destino. Si no existe, devuelve `Auth.LoginCode.AccountNotFound` en el campo `email`, sin emitir, renderizar ni encolar (ADR 0043). En una cuenta existente conserva la emisión y las guardas de estado; la condición de operador no se informa antes de probar su identidad.
- **Lo que sale por correo** (un código o una invitación) cuenta en los topes diarios de la plataforma, porque el cupo es de la cuenta que manda ([ADR 0063](../decisions/0063-topes-de-correo-de-la-plataforma.md); [cuotas](cuotas.md)).
- **Copia de Identity:** `ApplicationUser.Email` y `ApplicationUser.NormalizedEmail` (en `Infrastructure/Identity`, heredadas de `IdentityUser`) son solo copias del correo principal, sin índice único. Las mantiene el servicio de métodos de ingreso, y nunca se leen para buscar ni para verificar si un correo ya existe.
- **Contratos:** el `*HttpRequest` y el `*Request` de entrada de Application reciben `string?`. El validador de Application valida con `ValidationRules.ValidEmail()` / `OptionalValidEmail()` / `ContactEmailOrPhone(...)` y el servicio construye `Email` con `EmailInput.Parse` / `EmailInput.ParseOptional` (`Application/Common/Validation`). Las entidades, `*Row`, `*Response` y modelos internos de Application usan `Email`, no `string`.
- **EF:** un conversor de valor por convención para todo `Email`.
- **Front:** `z.string().trim().toLowerCase().email()` como guía, con los mismos casos. Decide el back.

## Prohibido
- `string` suelto para un correo en una entidad o un modelo. Además de `LoginMethod.Value` y las copias de Identity, una respuesta de Formularios de tipo `Email` conserva `Email.Value` en la columna genérica `TextValue`. Solo se escribe a partir de `Email`, en `FormRecordValue.ForEmail`. La planilla, el PDF y la tarjeta usan el valor legible de `DisplayFormatter`.
- Expresiones regulares propias.
- Trucos de un proveedor, como sacar los puntos o lo que va después del `+` en Gmail: mezclarían personas distintas.
- Comparar sin normalizar.
- Mostrar el correo en un log (se enmascara con `PersonalDataMask.Email`: `lu•••@gmail.com`).

## Copiá de
- `Domain/ValueObjects/Email.cs` (E1), con la normalización.

## Lo verifica
- `EmailPropertyTests` (E1)

## Detalle
[backend.md §20](../architecture/backend.md#20-reglas-de-datos-que-se-aplican-solas)
