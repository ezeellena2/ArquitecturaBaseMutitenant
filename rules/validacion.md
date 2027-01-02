---
title: "Validación"
sidebarTitle: "Validar un pedido"
icon: "circle-check"
---

<Info>
**Regla:** cada `*Request` que lo necesita tiene un validador, y el servicio lo corre con el único `IRequestValidator`, **antes** de abrir el límite transaccional.
</Info>

**Cómo llega un error de lo escrito hasta su campo:**

```mermaid
%%{init: {'theme':'base','themeVariables':{'primaryColor':'#ECFDF5','primaryBorderColor':'#059669','primaryTextColor':'#064E3B','lineColor':'#059669','edgeLabelBackground':'#ECFDF5','fontSize':'15px'},'flowchart':{'nodeSpacing':24,'rankSpacing':34,'padding':9,'wrappingWidth':150}}}%%
flowchart TD
  A["Llega al servidor lo que escribió la persona"] --> B["Se revisan los datos antes de abrir la transacción"]
  B -->|"Hay errores"| C["400: la pantalla marca cada campo con su mensaje"]
  B -->|"Está bien"| D["Ya en la transacción, se compara con la base"]
  D -->|"Se repite o no existe"| E["Error de negocio, en su campo si le corresponde"]
  D -->|"Todo bien"| F["Se guarda"]
```

## Cómo se hace
1. Crear `Application/Validation/<Área>/<Acción>RequestValidator.cs`: `internal sealed class X : AbstractValidator<XRequest>`.
2. Usar las reglas comunes de `ValidationRules` (`Application/Common/Validation`), cada una con su mensaje de `ValidationTexts`.
3. En el servicio, validá el pedido que se va a usar antes de la transacción y de cualquier efecto de negocio. Pueden precederlo la guarda de nulos, `OperationLog.RunAsync` y la preparación del modelo, como en `RoleService.ListForCompanyAsync`. Si falla, `if (await validator.ValidateAsync(request, ct) is { } invalid) return invalid;`.
4. Lo que necesita la base (unicidad, existencia) va adentro del límite, como `Error` ([Errores](/rules/result-y-errores)).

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
- **Textos:** `Required()`, `PersonName()`, `OrganizationName()`, `ShortName()`, `Description()` y `LongText()`; los largos salen de `TextLimits` ([Nombres y textos](/rules/textos-libres)).
- **Correo:** `ValidEmail()` (admite un mensaje propio para el vacío), `OptionalValidEmail()` y `ContactEmailOrPhone(...)`. En el servicio, el `Email` con error por campo se arma con `EmailInput.Parse` o `EmailInput.ParseOptional` ([Correos](/rules/emails)).
- **Datos de referencia:** `ValidCurrency()`, `ValidCountry()`, `ValidTimeZone()`, `ValidCulture()` y `ValidTaxIdType()` consultan los catálogos y aceptan solo códigos habilitados ([Monedas, países y zonas](/rules/datos-de-referencia)).
- **Permisos:** `ValidPermissions()` acepta solo claves de `Permissions.All`.
- **Teléfono y número fiscal:** no tienen regla de validador. El teléfono lo interpreta el servicio con `IPhoneNumberParser` ([Teléfonos](/rules/telefonos)); el número fiscal, `TaxId.Create` ([CUIT, CUIL y DNI](/rules/identificacion-fiscal)).
- **Listados:** `PagedRequestValidator<T>` o `CursorRequestValidator<T>`, que ya validan página, tamaño, orden y búsqueda.
- **Texto de entrada:** ya llega limpio del conversor JSON; no se vuelve a limpiar ([Nombres y textos](/rules/textos-libres)).
- **Nombres de campo:** en camelCase con puntos (`permissions.0`), como los ve el front.

## Prohibido
| Qué | Por qué | Lo frena |
|---|---|---|
| Validar el pedido en un contrato HTTP, en el controller o dentro de la transacción | Application valida los datos de entrada. El enlace HTTP y las reglas que requieren la base cumplen funciones distintas | [arnés de reglas](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/scripts/arneses/README.md#reglas-del-cambio) y `ControllerInputContractTests` para la capa HTTP. El orden dentro del servicio se revisa en el caso de uso |
| Inyectar un `IValidator<T>` o construir un validador en un servicio | hay una sola entrada de validación | `InjectedValidatorTests` |
| Una regla sin mensaje propio o con `.WithMessage("texto")` literal | el mensaje quedaría sin traducir | `ValidationMessageTests` comprueba que haya mensaje. El arnés detecta literales y avisa ante interpolaciones |
| Consultar la base para comprobar unicidad o existencia en el validador | el servicio aplica la regla dentro de la transacción y devuelve un `Error` | el arnés avisa por dependencias de persistencia en validadores de entrada. Revisá las llamadas indirectas |
| Interpretar o validar el formato telefónico en el validador | puede exigir el dato. El servicio interpreta el número con `IPhoneNumberParser` | el arnés avisa por el parser y por reglas de formato reconocibles sobre el teléfono. `PhonePropertyTests` verifica los tipos del dominio |

| Excepción | Dónde | Motivo |
|---|---|---|
| Recibe `IEnumerable<IValidator<T>>` y lo corre con `RequestValidator.ValidateAsync(request, validators, ct)` | cada `IAssistantActionSource` | el puerto resuelve con `IServiceProvider`; así el error sale igual que en la ruta ([ADR 0068](/decisions/0068-acciones-del-asistente)) |
| Construye su `ReportQueryValidator` | `ReportQueryPolicy` | valida una consulta contra su dataset, no un pedido HTTP ([ADR 0074](/decisions/0074-ia-integral-reportes-y-mcp)) |
## Copiá de
- `Application/Validation/Roles/CreateRoleRequestValidator.cs`
## Lo verifica
- `ValidationMessageTests`: cada regla de cada validador tiene su mensaje de `ValidationTexts`, también en `Include` y `ChildRules`.
- `InjectedValidatorTests`: ningún servicio inyecta ni construye un validador, salvo las dos excepciones.
- `RequestValidatorTests`: el puerto corre todos los validadores y devuelve los campos con su nombre JSON.
- `PagedRequestValidatorTests` y `CursorRequestValidatorTests`: los listados validan página, tamaño, orden y búsqueda.
## Detalle
[backend.md §6](/architecture/backend-capas#6-result-pattern-y-manejo-de-errores)
