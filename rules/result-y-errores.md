---
title: "Result y errores"
sidebarTitle: "Errores"
icon: "triangle-alert"
---

<Info>
**Regla:** una regla de negocio devuelve `Result` o `Result<T>` con un `Error` y nunca lanza. Las excepciones son solo para bugs y fallas de infraestructura.
</Info>

**Cómo llega un error hasta la pantalla:**

```mermaid
%%{init: {'theme':'base','themeVariables':{'primaryColor':'#ECFDF5','primaryBorderColor':'#059669','primaryTextColor':'#064E3B','lineColor':'#059669','edgeLabelBackground':'#ECFDF5','fontSize':'15px'},'flowchart':{'nodeSpacing':24,'rankSpacing':34,'padding':9,'wrappingWidth':150}}}%%
flowchart TD
  A["Un pedido no puede salir bien"] -->|"Por una regla de negocio"| B["El servicio devuelve el error, sin lanzar"]
  B --> C["Respuesta con su estado (404, 409…) y su código"]
  C --> D["La pantalla muestra el texto ya traducido"]
  A -->|"Por una falla inesperada"| E["Se anota en el log"]
  E --> F["500 sin detalles, o 503 si la base no responde"]
  F --> G["La pantalla muestra un aviso general"]
```

## Cómo se hace
1. Declarar el error en `Domain/<Área>/<Entidad>Errors.cs`: una constante `…Code` y un `static readonly Error`, o una fábrica si lleva metadata.
2. Código **`Area.Entidad.Motivo`** (tres partes o más) y estable, como `Roles.Role.HasUsers`. Es la clave en `Errors.resx` **y** en `Errors.en.resx`.
3. Escribí `Description` en inglés y sin datos sensibles. `ProblemDetailsMapper` puede devolver ese respaldo cuando falta la traducción del código.
4. Devolverlo en forma implícita: `return RoleErrors.NotFound;`.
5. Para un error de negocio, el controller delega en `ToActionResult(this)`, `ToCreatedResult(...)` o `ToAcceptedResult(this)`. El mapper arma el ProblemDetails con `code` y `traceId`. Un éxito 201 o un 304 de caché no es un error. Las respuestas propias de autenticación, como `Forbid` de OpenIddict en `ConnectController`, siguen [su protocolo](/rules/api-http#protocolo-antiforgery-y-encabezados).

```csharp
public const string HasUsersCode = "Roles.Role.HasUsers";
public static Error HasUsers(int userCount) => Error.Conflict(HasUsersCode,
    "The role still has users assigned.", new Dictionary<string, object?> { [UserCountKey] = userCount });
```
### Cuando sí se lanza
Si el estado solo lo puede producir un bug (una fila sembrada que falta, un pedido sin sesión detrás del permiso), el servicio escribe `?? throw Invariant.Broken("…")` (`Application/Common/Exceptions/Invariant.cs`). Lo que dependa de lo que mandó o puede hacer una persona no es un invariante. Además se reconocen `ConcurrencyConflictException`, el brazo `_ =>` o `default:` de un `switch` y el `throw;` que relanza.
### Tipo de error y status
- Validation 400 · Unauthorized 401 · Forbidden 403 · NotFound 404 · Conflict 409 · PayloadTooLarge 413 · UnprocessableEntity 422 · TooManyRequests 429 · NotImplemented 501 · ServiceUnavailable 503; cualquier otro, 500 (`ProblemDetailsMapper.ToStatusCode`).
- **Un recurso de otra organización devuelve 404**, nunca 403 ([Aislar organizaciones](/rules/multitenancy)).
- `TooManyRequests` lleva en la metadata `retryAfter` los segundos que faltan: el front los usa para la cuenta regresiva del botón.
- `NotImplemented` con `General.Contract.NotImplemented` marca solo el esqueleto de un contrato todavía sin programar; nunca una regla de negocio.
### Errores atados a un campo
- `FieldErrors.On(error, "name")` ata el error de negocio a un campo del formulario.
- Si el texto nombra un dato que solo conoce el servicio al guardar (el máximo que fija la plataforma), `FieldErrors.On(error, "campo", texto)`, con el texto armado en la cultura de la petición. Nunca queda un `{From}` o `{To}` sin reemplazar.
### Claves que no siguen el formato
- `ReservedKeys` de `ErrorCodeTests`, lista cerrada: los `Title.<ErrorType>`, `Validation.Failed`, las de `ApiErrorCodes` (`General.*`, `Request.*` y `Http.*`) y `Legal.AcceptanceRequired`. Son del contrato HTTP y de los títulos de ProblemDetails.
- `ModuleContractKeys` de `ErrorCodeTests`: `Integrations.ModuleDisabled`, de dos partes, porque es el contrato documentado que ya usan los clientes externos de un módulo.
- Un código nuevo nunca entra en ninguna de las dos listas.

## Prohibido
| Qué | Por qué | Lo frena |
|---|---|---|
| `throw` por una regla de negocio | las excepciones quedan para invariantes y fallas técnicas | el arnés avisa sobre `throw new` en servicios y `BusinessExceptionTests` controla las excepciones admitidas |
| Traducir un error de negocio a mano con `BadRequest`, `Conflict`, `StatusCode` u otra respuesta de error | el status y el ProblemDetails salen del mapper | el [arnés de reglas](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/scripts/arneses/README.md#reglas-del-cambio) detecta respuestas directas reconocibles |
| Presentar `Description` directamente o interpolar datos sensibles en el respaldo | el texto localizado sale de los recursos. Un respaldo fijo en inglés es válido | `ErrorCodeTests` comprueba claves y `ErrorTextsTests` la traducción. El arnés avisa por interpolaciones en fábricas del dominio y asignaciones directas a `detail` o `message` en controllers |
| Un código declarado sin su texto en es y en | la persona vería la clave | `ErrorCodeTests`, `ResourceParityTests` |
| Un código nuevo de dos partes, o sumarlo a una lista de excepciones | rompe el formato estable que lee el front | `ErrorCodeTests` |
| Una clave de `Errors.resx` sin código declarado | queda huérfana al quitar un módulo | la revisión (`ErrorCodeTests` mira solo código → texto) |
| Exponer el mensaje de una excepción | `GlobalExceptionHandler` responde 500 `General.Unexpected` con `traceId` | `ErrorHandlingTests` |
## Copiá de
- `Domain/Authorization/RoleErrors.cs` · `Api/ErrorHandling/ControllerResultExtensions.cs`
## Lo verifica
- `ErrorCodeTests`: formato de tres partes, códigos únicos, cada código declarado con su clave y las dos listas de excepciones.
- `BusinessExceptionTests`: ningún servicio de Application lanza fuera de lo reconocido; lo anterior está contado por archivo en `BusinessExceptionBaseline.txt` y solo baja.
- `ResourceParityTests`: las mismas claves y los mismos argumentos en es y en.
- `ErrorHandlingTests`: el status y el ProblemDetails de cada tipo, los errores por campo y la falla inesperada.
- `ValidationProblemTests`: títulos y detalles traducidos, y la metadata que no pisa `code`, `errors` ni `traceId`.
## Detalle
[backend.md §6](/architecture/backend-capas#6-result-pattern-y-manejo-de-errores)
