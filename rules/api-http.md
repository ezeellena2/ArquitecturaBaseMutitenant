---
title: "Rutas, contratos y respuestas"
sidebarTitle: "Rutas y contratos"
icon: "route"
---

<Info>
**Regla:** el controller recibe el contrato HTTP, arma el modelo de Application, llama al servicio y traduce el resultado. En la API de negocio los errores son ProblemDetails con `code` y `traceId`.
</Info>

**Cómo recorre un pedido el controller:**

```mermaid
%%{init: {'theme':'base','themeVariables':{'primaryColor':'#ECFDF5','primaryBorderColor':'#059669','primaryTextColor':'#064E3B','lineColor':'#059669','edgeLabelBackground':'#ECFDF5','fontSize':'15px'},'flowchart':{'nodeSpacing':24,'rankSpacing':34,'padding':9,'wrappingWidth':150}}}%%
flowchart TD
  A["Llega el pedido"] -->|"No tiene sesión o permiso"| X["Se rechaza: 401, 403 o 404"]
  A -->|"Puede pasar"| B["Se leen los datos que mandó"]
  B -->|"No se pueden leer"| Y["Responde 400"]
  B -->|"Se leen"| C["El controller llama al servicio"]
  C -->|"Sale bien"| D["Responde 200, 201, 202 o 204"]
  C -->|"El servicio devuelve error"| E["Responde el error, con su código y número de traza"]
```

## Cómo se hace
1. `public sealed class XController(IXService service) : ControllerBase`, con `[ApiController]`, `[Route("api/<recurso>")]` y `[Tags]`.
2. **Entrada.** Para datos complejos del cuerpo o la consulta usá records sellados con campos que admiten `null` en `Api/Contracts/<Área>` o `Api/Modules/<Módulo>/Contracts`, como `[FromBody] UpdateRoleHttpRequest` y `[FromQuery] RoleListHttpQuery`. Se admiten valores simples como `[FromQuery] int? page`. Mapeá los campos explícitamente en el controller o con `ToModel()`. Justificá los campos fijos en `IntentionallyFixed` de `ContractMappingTests`.
3. Un contrato con datos personales, códigos o tokens sobrescribe `ToString()`. Cuenta como sensible la propiedad cuyo nombre **contiene** `Email`, `Phone`, `Number`, `Tax`, `Token`, `Password`, `Secret`, `Code`, `Link` o `Document`, en los `*HttpRequest` y los `*HttpInput`, del núcleo y de los módulos.
4. Los enums viajan por su nombre (un número da 400), y los instantes, como `DateTime` UTC con sufijo `Utc`; `DateTimeOffset` no va en un contrato.
5. **Salida:**
   - `POST` que crea: `ToCreatedResult(this, nameof(Get), id => new { id })`, 201 con `Location`;
   - `PUT` con `version`: 200 con `VersionResponse` ([Dos personas a la vez](/rules/concurrencia)); los demás `PUT` y `DELETE`, 204; `GET`, 200; un trabajo aceptado, `ToAcceptedResult`;
   - se devuelve un modelo de Application (`*Response`) o, si lleva value objects o es de protocolo, un `*HttpResponse` de `Api/Contracts`; nunca una entidad ni un tipo de Infrastructure.
6. **Atributos:** el acceso y el permiso ([Aislar organizaciones](/rules/multitenancy), [Permisos](/rules/permisos)), `[Idempotent]` en un `POST` que crea o envía ([No duplicar](/rules/idempotencia)), `[FeatureGate]` en un módulo ([Módulos por organización](/rules/modulos-habilitados)), `[ProducesResponseType<T>(status)]` y `[ProducesProblem(status)]` para cada error extra.
7. **Rutas.** Nombrá el recurso en inglés, en plural y en kebab-case, sin versión. Conservá las rutas publicadas, como `api/roles`. Para recursos de organización usá `api/organization/<recurso>` y para Plataforma `api/platform/...`. El acceso lo declara `[Access]`.
8. **Después de cambiar un contrato:** el build regenera `docs/contracts/openapi.json`; se avisa al front (`npm run contracts`). Si solo cambia el nombre de una clase ya publicada, `[HttpContractSchemaName]` conserva su nombre en OpenAPI. Cada error documentado muestra su texto en español y en inglés, nunca su código.

### Protocolo, antiforgery y encabezados
- **Protocolo OpenIddict:** `ConnectController` expone `/connect/*` con `[AllowAnonymous]`, `[OwnProtocol]` y `[ApiExplorerSettings(IgnoreApi = true)]`; sus rutas están en `ExplicitRouteInventoryTests`.
- **Dependencias de un controller de protocolo:** además de su servicio, solo las de la lista cerrada de `ControllerServiceRepositoryTests` (como `OpenIdPrincipalFactory` en `ConnectController` o `PendingDeletionCookie` en `ExternalLoginController`).
- **Antiforgery:** se declara con `[ValidateAntiforgeryProblem]` (con `NoStore = true` si la respuesta no se cachea). Solo `GET /api/auth/external/google/antiforgery` recibe `IAntiforgery`, para emitir el token; `POST /api/auth/external/google` recibe `[FromForm]` porque el navegador navega al desafío de Google.
- **Clave de idempotencia:** una ruta `[Idempotent]` que necesita el `Guid` lo lee con `this.GetIdempotencyKey()`.
- **Tamaño del cuerpo:** toda ruta tiene el tope por defecto de 1 MiB (`RequestBodyLimits.Default`, KAN-685). La que recibe un archivo o un texto más largo declara el suyo con `[RequestSizeLimit]`; una de archivo, además, `[RequestFormLimits]`. Nunca `[DisableRequestSizeLimit]`.
- **Organización no disponible (E10-H):** `TenantAvailabilityFilter` corre después del acceso, los módulos y los permisos, y antes del lugar de subida, la idempotencia, el cuerpo y la acción. Una ruta de empresa nueva no agrega nada: el filtro la alcanza y el contrato suma sus [tres errores](/features/contrato-http#la-organización-no-está-disponible).
- **Encabezados:** toda respuesta lleva `X-Content-Type-Options`, `Referrer-Policy`, `Permissions-Policy` y la CSP, y fuera de Development, HSTS. `script-src` nunca tiene `'unsafe-inline'` ni `'unsafe-eval'`; una capacidad del navegador (cámara, micrófono) se abre en `SecurityHeadersExtensions`.
- **Cookies:** Secure, HttpOnly, SameSite Lax como mínimo y sin `Domain`.

### Cuándo cambia algo
- **Prefijo nuevo fuera de `/api`:** va en `BackendPrefixes` (`SpaExtensions`), en `SpaHostingTests` y en el proxy de `vite.config.ts` ([guía](/guides/prefijo-de-backend)).
- **Destinos del front:** las rutas de navegación se declaran solo en `Application/Models/Auth/ReturnUrls.cs` y las pantallas del Asistente en `*ScreenSource.cs`, y los avisos arman enlaces con `IPublicOrigin.Absolute(path)`.
- **Ejemplos de una corrida real:** toda respuesta que consume el front tiene ejemplos grabados por un test de integración del módulo en `docs/contracts/examples/<módulo>.json`, y el front los valida con zod estricto. La guarda pide uno por cada respuesta de éxito y por cada error de negocio del módulo.
- **ProblemDetails:** `code` y `traceId` son obligatorios; `errors` y `retryAfter`, opcionales. Un 429 de una cuota usa `Security.RateLimit.Exceeded` y `Retry-After` ([Límites de uso](/rules/cuotas)).

## Prohibido
| Qué | Por qué | Lo frena |
|---|---|---|
| Recibir un modelo complejo de Application por cuerpo o consulta | el contrato cambiaría con el modelo | el [arnés del cambio](/guides/reglas-del-cambio) avisa ante `*Request` sin el sufijo `HttpRequest` en `[FromBody]` o `[FromQuery]`. `ControllerInputContractTests` verifica el tipo real, incluso para cuerpos inferidos |
| Lógica, EF o `try/catch` de negocio en un controller | el controller solo traduce | `ControllerServiceRepositoryTests` (EF y repositorios); el resto, la revisión |
| `Email.Create`, `ValidationError`, `Error.*` o `IAntiforgery` a mano en un controller o un contrato | la validación vive en Application | `ControllerInputContractTests` |
| Armar un error de negocio a mano o envolver un `Result` en `Ok()` | se puede perder el ProblemDetails | el arnés de errores detecta respuestas manuales como `BadRequest()`. El uso de `Ok()` requiere revisión |
| Minimal APIs de negocio, o la misma combinación de verbo y ruta dos veces | rompe el inventario de rutas | el arnés frena `MapGet`, `MapPost`, `MapPut`, `MapDelete`, `MapPatch` y `MapMethods`. `MinimalApiRoutesTests`, `ExplicitRouteInventoryTests` |
| Quitar el límite del cuerpo o exponer `DateTimeOffset` | se pierde el tope o el formato UTC común | el arnés frena `[DisableRequestSizeLimit]` y reconoce `DateTimeOffset` en propiedades públicas, records y parámetros con `[FromBody]` o `[FromQuery]` |
| Elegir el tenant activo en la ruta o prefijarla con `api/business` o `api/consumer` | el acceso lo declara `[Access]`. En `api/platform/tenants` la organización es el recurso que administra Plataforma | el arnés detecta segmentos y parámetros literales en atributos de ruta. `AccessDeclarationTests` comprueba la declaración del acceso |

## Copiá de
- `Api/Controllers/Organization/RolesController.cs` y `Api/Contracts/Organization/*Role*`

## Lo verifica
- `ControllerInputContractTests` y `ControllerOutputContractTests`: solo contratos y respuestas admitidas, sin validar a mano. `OpenApiErrorTextsTests`: ningún error publicado muestra su código en lugar del texto.
- `ControllerServiceRepositoryTests`: un controller depende de un servicio y de nada más fuera de su lista cerrada.
- `SensitiveToStringLoggingTests`: ningún contrato con datos sensibles los muestra al loguearse.
- `RequestBodyLimitTests`: el tope por defecto puesto en Kestrel, el 413 al pasarlo y un tope propio en toda ruta que recibe archivos.
- `SecurityHeadersTests` y `BrowserSecurityTests`: los encabezados en toda respuesta y las cookies seguras.
- `TenantAvailabilityContractTests`: con la organización en mantenimiento, cada ruta de empresa responde el mismo 503 y es de las que lo declaran.
- `FormsContractExamplesCoverageTests`: un ejemplo real por cada respuesta y cada error de negocio del módulo.

## Detalle
[backend.md §5](/architecture/backend-capas#controller) · [backend.md §19](/architecture/backend-hosting#19-front-y-hosting) · [errores técnicos del contrato](/features/contrato-http)
