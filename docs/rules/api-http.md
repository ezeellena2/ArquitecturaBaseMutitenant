# API HTTP: controllers, contratos, status y OpenAPI

**Regla:** los controllers son finos: contrato → modelo de Application → servicio → `ToActionResult`. Toda entrada es un contrato de `Api/Contracts/<Área>`, y toda respuesta de error es ProblemDetails.

## Cómo se hace
- `public sealed class XController(IXService service) : ControllerBase`, con `[ApiController]`, `[Route("api/<recurso>")]` y `[Tags]`.
- **Entrada:**
  - `[FromBody] XHttpRequest` o `[FromQuery] XQuery` (records sealed con props nullable), mapeados a mano con un `ToModel()` que copia cada propiedad del modelo; una que el HTTP no expone va en `IntentionallyFixed` de `ContractMappingTests`, con su motivo;
  - excepción de protocolo: `POST /api/auth/external/google` recibe `[FromForm] ExternalLoginQuery` porque el navegador debe navegar al desafío Google; valida antiforgery antes de iniciarlo. `GET .../google/antiforgery` emite el token para Registro;
  - si lleva datos personales, códigos o tokens (una propiedad que termina en Email, Phone, Code, Token, ApiKey o DisplayName, o que se llama Number), sobrescribe `ToString()`, también en los módulos, y los modelos de Application con datos privados lo ocultan igual. `SensitiveToStringLoggingTests` lo controla en los `*HttpRequest` y en las partes que llevan adentro (`*HttpInput`), del núcleo y de los módulos.
  - los enums viajan por su nombre en JSON; un valor numérico se rechaza con 400. Los instantes usan `DateTime` UTC con sufijo `Utc`; `DateTimeOffset` no va en propiedades ni parámetros de contratos HTTP.
- **Salida:**
  - `POST` que crea: `ToCreatedResult(this, nameof(Get), id => new { id })` → 201 con `Location`;
  - `PUT` con `version` (un guardado) → 200 con la versión nueva, `VersionResponse` ([concurrencia](concurrencia.md)); los demás `PUT` y `DELETE` → 204;
  - `GET` → 200;
  - un trabajo aceptado → `ToAcceptedResult`;
  - lo que devuelve es un modelo de Application (`*Response`) o, si la respuesta lleva value objects o es de protocolo, un `*HttpResponse` de `Api/Contracts` (ADR 0002, enmienda del 2026-10-03), nunca una entidad ni un tipo de Infrastructure.
- Un `POST` que crea o envía lleva `[Idempotent]` ([idempotencia](idempotencia.md)). Una acción de un módulo lleva `[FeatureGate]` ([modulos-habilitados](modulos-habilitados.md)). Un `PUT` o `DELETE` de una entidad `IVersioned` recibe `version` ([concurrencia](concurrencia.md)).
- Cada acción declara su acceso ([multitenancy](multitenancy.md), [permisos](permisos.md)): `[Access(Business)]` + `[HasPermission]` o `[HasCompanyPermission]`; `[Access(Platform)]` + `[HasPlatformPermission]`; `[Access(Consumer)]` sin permiso (la persona tiene implícitos los `personal.*`); `[PublicSite][AllowAnonymous]` solo si responde en el subdominio de una organización publicada (`PublicSiteController` (E7)); o solo `[AllowAnonymous]` si es anónima del dominio principal y su controller figura en `AccessDeclarationTests`. Además lleva `[ProducesResponseType<T>(status)]` y los errores extra con `[ProducesProblem(status)]`.
- Rutas en inglés, plural y kebab-case (`api/companies/{companyId}/members`). Sin versionado (ADR 0005).
- `[PublicSite]` también admite `[Access(Consumer)]` para iniciar una interacción desde un subdominio publicado. El espacio personal sale del claim y lo sella el interceptor; la organización contraparte sale de `IPublicSiteContext`, nunca del cuerpo. No admite Business ni Platform. Las transiciones compartidas declaran ambos accesos para llegar a `PartyPolicy`, que exige la parte correspondiente y devuelve 403 `Tenancy.Party.NotAllowed`; lo ajeno sigue siendo 404.
- **Sin prefijo de acceso:** las rutas de la organización son `api/home`, `api/roles`, `api/permissions`, `api/users`, `api/users/invitations` y `api/companies/{companyId}` (con sus `members` y `roles`); lo que es de la organización entera va bajo `api/organization` (`settings`, `settings/domains`, `public-page` y `audit`), que nombra el recurso y no el acceso. El acceso lo declara `[Access]`, no la ruta. Las únicas excepciones son `/api/platform/...`, `/api/me/...`, `/api/auth/...` y `/api/invitations/...` (anónimo). "tenant" nunca aparece en una ruta.
- **Prefijo nuevo** (fuera de `/api`): se suma en `BackendPrefixes`, en `SpaHostingTests` y en el proxy de `vite.config.ts` ([guía](../guides/prefijo-de-backend.md), E1). `/swagger` y `/openapi` están en la lista y en el proxy solo en Development.
- **Protocolo OpenIddict:** `ConnectController` expone `/connect/*` con `[AllowAnonymous]` para delegar la autenticación y los errores del protocolo a OpenIddict; lleva `[OwnProtocol]` y `[ApiExplorerSettings(IgnoreApi = true)]`. Sus verbos y rutas permanecen en `ExplicitRouteInventoryTests` y el controller en la lista cerrada de `AccessDeclarationTests`; no se mezclan con el contrato JSON de negocio de OpenAPI.
- **Destinos del front:** las rutas de navegación se declaran sólo en `Application/Models/Auth/ReturnUrls.cs`; los parámetros se componen en el flujo que los usa. Los avisos usan `IPublicOrigin.Absolute(path)`, que conserva el origen configurado y el fallback relativo; las invitaciones siguen exigiendo origen. El catálogo no amplía los retornos autorizados de cada ingreso (`FrontendReturnUrlTests`).
- Los controllers de protocolo siguen inyectando un servicio de Application. La excepción técnica cerrada del constructor permite además `OpenIdPrincipalFactory` e `IOptions<WebClientOptions>` solo en `ConnectController`, `PendingDeletionCookie` solo en `ExternalLoginController` y `AccountDeletionCancelController`, e `IAuthenticationSchemeProvider` solo en `ExternalLoginController` y `AccountGoogleController`; `ControllerServiceRepositoryTests` rechaza cualquier otra dependencia directa (incluido `IAntiforgery`). El inicio Google se valida con `ExternalLoginStartRequest` y su validador a través de `IExternalLoginService`. La validación antiforgery en rutas con sesión por cookie o formularios se declara con `[ValidateAntiforgeryProblem]` (con `NoStore = true` cuando la respuesta no debe cachearse), que devuelve el `ProblemDetails` estándar de validación sobre `requestVerificationToken`; el único controller que recibe `[FromServices] IAntiforgery` es `GET /api/auth/external/google/antiforgery` para emitir el token. Las rutas `[Idempotent]` que necesitan el `Guid` de `Idempotency-Key` lo leen con `this.GetIdempotencyKey()` (que falla con `InvalidOperationException` si la acción no lleva `[Idempotent]`).
- **Después de cambiar un contrato:** regenerar `docs/contracts/openapi.json` (lo hace el build) y avisar al front (`npm run contracts`).
  Si solo cambia el nombre CLR de una respuesta ya publicada, `[HttpContractSchemaName]` conserva su nombre OpenAPI y el de su `PagedResult<T>`. `IntegrationsHttpContractTests` verifica los nombres publicados de Integraciones.
- **Ejemplos de una corrida real** (desde la E12, decisión del 2026-10-24):
  - toda respuesta que consume el front tiene ejemplos exportados de una corrida real, con sus estados y sus errores de negocio, junto con `openapi.json`;
  - el front los valida con zod estricto;
  - los graba un test de integración del módulo con `ContractExampleRecorder` (`FormsContractExamplesTests`, E12) en `docs/contracts/examples/<módulo>.json`, con la forma `{ examples: [{ name, method, path, status, body }] }` y la ruta como la escribe `openapi.json`; los ids, las fechas, las versiones y el `traceId` quedan fijos, así dos corridas graban lo mismo, y si el archivo cambió, la corrida lo graba y falla hasta que se commitea;
  - la guarda (`FormsContractExamplesCoverageTests`) pide un ejemplo por cada respuesta JSON de éxito y por cada error de negocio de `x-error-codes` del módulo; los del núcleo que dan todas las rutas igual (401, 403, el 404 del módulo apagado, la idempotencia y el 500) no lo piden, y lo que ninguna corrida puede dar todavía va en su lista con el motivo.

  En ArquitecturaBase, el back mandaba `pending` y el front esperaba `Pending`, y el chat de Inicio estuvo roto una semana.
- El esquema de `application/problem+json` declara `code` y `traceId` obligatorios, y `errors` (campo → mensajes) y `retryAfter` (segundos) opcionales; es la misma forma que devuelve el mapper HTTP.
- Un rechazo de una cuota responde 429 con ProblemDetails (`Security.RateLimit.Exceeded`, `traceId`, `retryAfter`) y el header `Retry-After` con los mismos segundos enteros ([cuotas](cuotas.md)). `Http.TooManyRequests` queda sólo para un 429 que arme el framework.
- **Encabezados y cookies (E9):** toda respuesta lleva `X-Content-Type-Options`, `Referrer-Policy`, `Permissions-Policy` y la CSP, también en 4xx y 5xx, y fuera de Development, HSTS de un año con `includeSubDomains`. Una pantalla que necesite la cámara, el micrófono o la ubicación abre esa capacidad en `SecurityHeadersExtensions`, con su test. `script-src` nunca tiene `'unsafe-inline'` ni `'unsafe-eval'`, ni siquiera con módulos. Toda cookie sale Secure, HttpOnly, SameSite Lax como mínimo y sin `Domain` ([backend.md §19](../architecture/backend.md#19-front-y-hosting)).
- **Datos de referencia:** `GET /api/reference-data` y sus rutas por catálogo son `[AllowAnonymous]`, devuelven todas las filas traducidas a `Accept-Language` con `isEnabled` y llevan `ETag` para caché del navegador ([datos-de-referencia](datos-de-referencia.md)). Los selectores filtran las habilitadas; las filas deshabilitadas siguen disponibles para mostrar valores guardados. Sustituyen `GET /api/time-zones`.

## Prohibido
- Recibir modelos de Application como body.
- Lógica, EF o `try/catch` de negocio en un controller.
- Validar `Email.Create`, instanciar `ValidationError` o construir `Error.*` a mano en controllers o `Api/Contracts` (la validación vive en Application y los errores salen de `<Entidad>Errors`).
- Inyectar o validar `IAntiforgery` manualmente en controllers (usar `[ValidateAntiforgeryProblem]`; única excepción: `GET /api/auth/external/google/antiforgery` para emitir el token).
- `Ok()` o `BadRequest()` a mano con un `Result`.
- Minimal APIs de negocio.
- Mapear la misma combinación verbo + ruta dos veces.
- `[PublicSite]` en una ruta del dominio principal (el directorio, por ejemplo, es `[AllowAnonymous]`).
- "tenant" o un prefijo de acceso (`api/business/...`) en la ruta.

## Copiá de
- `Api/Controllers/Organization/RolesController.cs` y `Api/Contracts/Organization/*Role*` (E4)

## Lo verifica
- `ContractMappingTests` (cada propiedad del modelo sale de la entrada del `ToModel`) · `FormsContractExamplesCoverageTests` y `FormsContractExamplesTests` (E12, los ejemplos de una corrida real) · `ControllerInputContractTests` (E1; además prohíbe `Email.Create`, `ValidationError`, `Error.*` y validación manual de `IAntiforgery` en `Api/Contracts` y controllers), `ControllerServiceRepositoryTests` (E0), `MinimalApiRoutesTests` (E0), `ControllerOutputContractTests` (E7), `AccessDeclarationTests` (E3), `SecurityHeadersTests` (E9), `BrowserSecurityTests` (E9), `SensitiveToStringLoggingTests` (E1; los módulos y los `*HttpInput` desde la E12)

## Detalle
[backend.md §5 y §17](../architecture/backend.md#controller) · ADR 0002 · [errores técnicos del contrato](../features/contrato-http.md)
