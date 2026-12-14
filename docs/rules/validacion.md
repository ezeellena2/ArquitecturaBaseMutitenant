# Validación

**Regla:** cada `*Request` que lo necesita tiene un validador, y el servicio lo corre con el único `IRequestValidator`, **antes** de abrir el límite transaccional.

## Cómo se hace
1. Crear `Application/Validation/<Área>/<Acción>RequestValidator.cs`: `internal sealed class X : AbstractValidator<XRequest>`.
2. Usar las reglas comunes de `ValidationRules` (`Application/Common/Validation`), cada una con su mensaje de `ValidationTexts`.
3. En el servicio, primera línea del método público: `if (await validator.ValidateAsync(request, ct) is { } invalid) return invalid;`.
4. Lo que necesita la base (unicidad, existencia) va adentro del límite, como `Error` ([result-y-errores](result-y-errores.md)).

```csharp
internal sealed class CreateRoleRequestValidator : AbstractValidator<CreateRoleRequest>
{
    public CreateRoleRequestValidator()
    {
        RuleFor(request => request.Name).ShortName();
        RuleFor(request => request.Description).Description();
        RuleFor(request => request.Scope).NotNull().WithMessage(_ => ValidationTexts.Required)
            .Must(scope => scope is not null && Enum.IsDefined(scope.Value))
            .WithMessage(_ => ValidationTexts.Required);
        RuleFor(request => request.Permissions).ValidPermissions();
    }
}
```
### Qué regla usar
- **Textos:** `Required()`, `PersonName()`, `OrganizationName()`, `ShortName()`, `Description()` y `LongText()`; los largos salen de `TextLimits` ([textos-libres](textos-libres.md)).
- **Correo:** `ValidEmail()` (admite un mensaje propio para el vacío), `OptionalValidEmail()` y `ContactEmailOrPhone(...)`. En el servicio, el `Email` con error por campo se arma con `EmailInput.Parse` o `EmailInput.ParseOptional` ([emails](emails.md)).
- **Datos de referencia:** `ValidCurrency()`, `ValidCountry()`, `ValidTimeZone()`, `ValidCulture()` y `ValidTaxIdType()` consultan los catálogos y aceptan solo códigos habilitados ([datos-de-referencia](datos-de-referencia.md)).
- **Permisos:** `ValidPermissions()` acepta solo claves de `Permissions.All`.
- **Teléfono y número fiscal:** no tienen regla de validador. El teléfono lo interpreta el servicio con `IPhoneNumberParser` ([telefonos](telefonos.md)); el número fiscal, `TaxId.Create` ([identificacion-fiscal](identificacion-fiscal.md)).
- **Listados:** `PagedRequestValidator<T>` o `CursorRequestValidator<T>`, que ya validan página, tamaño, orden y búsqueda.
- **Texto de entrada:** ya llega limpio del conversor JSON; no se vuelve a limpiar ([textos-libres](textos-libres.md)).
- **Nombres de campo:** en camelCase con puntos (`permissions.0`), como los ve el front.

## Prohibido
| Qué | Por qué | Lo frena |
|---|---|---|
| Validar en el controller o dentro del límite | se valida una vez, afuera, sin tocar la base | la revisión (ningún test) |
| Inyectar un `IValidator<T>` o construir un validador en un servicio | hay una sola entrada de validación | `InjectedValidatorTests` |
| Una regla sin mensaje propio, o `.WithMessage("texto")` literal | la persona vería el texto genérico en inglés | `ValidationMessageTests` (el literal, la revisión) |
| Unicidad o existencia en el validador | necesitan la base: van en el servicio, como `Error` | la revisión (ningún test) |
| Validar un teléfono en el validador | lo decide el servicio con `IPhoneNumberParser` | la revisión (ningún test) |

| Excepción | Dónde | Motivo |
|---|---|---|
| Recibe `IEnumerable<IValidator<T>>` y lo corre con `RequestValidator.ValidateAsync(request, validators, ct)` | cada `IAssistantActionSource` | el puerto resuelve con `IServiceProvider`; así el error sale igual que en la ruta ([ADR 0068](../decisions/0068-acciones-del-asistente.md)) |
| Construye su `ReportQueryValidator` | `ReportQueryPolicy` | valida una consulta contra su dataset, no un pedido HTTP ([ADR 0074](../decisions/0074-ia-integral-reportes-y-mcp.md)) |
## Copiá de
- `Application/Validation/Roles/CreateRoleRequestValidator.cs`
## Lo verifica
- `ValidationMessageTests` (E7): cada regla de cada validador tiene su mensaje de `ValidationTexts`, también en `Include` y `ChildRules`.
- `InjectedValidatorTests` (E1): ningún servicio inyecta ni construye un validador, salvo las dos excepciones.
- `RequestValidatorTests` (E1): el puerto corre todos los validadores y devuelve los campos con su nombre JSON.
- `PagedRequestValidatorTests` y `CursorRequestValidatorTests` (E1): los listados validan página, tamaño, orden y búsqueda.
## Detalle
[backend.md §6](../architecture/backend-capas.md#6-result-pattern-y-manejo-de-errores)
