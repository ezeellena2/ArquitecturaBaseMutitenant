# Validación

**Regla:** cada `*Request` que lo necesita tiene un validador. Se valida con el único `IRequestValidator`, **antes** del límite transaccional.

## Cómo se hace
- `Application/Validation/<Área>/<Acción>RequestValidator.cs`: `internal sealed class X : AbstractValidator<XRequest>`.
- Reglas comunes de `ValidationRules`:
  - textos: `Required()`, `PersonName()`, `OrganizationName()`, `ShortName()`, `Description()`, `LongText()` (los largos salen de `TextLimits`; [textos-libres](textos-libres.md));
  - datos de contacto: `ValidEmail()` (admite mensaje propio para vacío cuando el contrato devuelve `EmailInvalid`), `OptionalValidEmail()` y `ContactEmailOrPhone(...)` ([emails](emails.md)); en los servicios, la construcción de `Email` con error por campo pasa por `EmailInput.Parse` / `EmailInput.ParseOptional` (`Application/Common/Validation`); el número fiscal lo valida `TaxId.Create` ([identificacion-fiscal](identificacion-fiscal.md));
  - datos de referencia: `ValidCurrency()`, `ValidCountry()`, `ValidTimeZone()`, `ValidCulture()` y `ValidTaxIdType()` consultan los cinco catálogos de Application; solo aceptan códigos habilitados para un dato nuevo;
  - permisos: `ValidPermissions()` acepta solo claves de `Permissions.All`.
- El teléfono no tiene regla en `ValidationRules`: lo interpreta el servicio con `IPhoneNumberParser.Parse(country, number, usage)`, y el error (`Users.Phone.*`) se ata al campo `phone` con `FieldErrors.On` ([telefonos](telefonos.md)).
- El texto de cada propiedad `string` del contrato HTTP de entrada ya llega limpio (trim, NFC, sin caracteres invisibles) gracias al modificador del resolver JSON; `[RawText]` conserva el valor literal. No se vuelve a limpiar en el servicio.
- Los mensajes salen de `ValidationTexts` (`Validation.resx`), nunca de un literal.
- Un listado usa `PagedRequestValidator<T>` o `CursorRequestValidator<T>`, que ya validan página, tamaño, orden y búsqueda.
- El servicio recibe `IRequestValidator` y llama `if (await validator.ValidateAsync(request, ct) is { } invalid) return invalid;`.
- Los campos del error van en camelCase con puntos (`permissions.0`), que es como los ve el front.

## Prohibido
- Validar dentro del límite o en el controller.
- Inyectar un `IValidator<T>` o un validador por request en el constructor. Única excepción: una fuente de acciones del asistente (`IAssistantActionSource`) recibe `IEnumerable<IValidator<T>>` de su pedido y lo corre con `RequestValidator.ValidateAsync(request, validators, ct)`, porque el puerto resuelve con `IServiceProvider` y el test del árbol de solo lectura ([0068 §5](../decisions/0068-acciones-del-asistente.md)) no lo puede recorrer; así recorre cada validador y el error sale igual que en la ruta. Otra: `ReportQueryPolicy` construye su `ReportQueryValidator`, porque valida la consulta de un reporte contra la definición de su dataset (no un pedido HTTP) y devuelve el código `Reports.Query.*` de cada falla ([0074](../decisions/0074-ia-integral-reportes-y-mcp.md)).
- `.WithMessage("texto")` literal.
- Reglas de negocio que necesitan la base (unicidad, existencia) en el validador: van en el servicio, como `Error`.
- Validar un teléfono en el validador: lo decide el servicio con `IPhoneNumberParser`.

## Copiá de
- `Application/Validation/Roles/CreateRoleRequestValidator.cs` (E4)

## Lo verifica
- `ValidationMessageTests` (E7), `InjectedValidatorTests` (E1, con las excepciones de las fuentes de acciones y de `ReportQueryPolicy`), `ServiceDependencyCountTests` (E1)

## Detalle
[backend.md §6, "Validación"](../architecture/backend.md#6-result-pattern-y-manejo-de-errores)
