# Arquitectura del backend

Panorama de la plantilla B2B + B2C. Una persona tiene una cuenta y elige Persona o Empresa; Plataforma tiene operadores exclusivos. La plantilla aporta accesos y aislamiento, y cada producto agrega sus módulos. Las reglas canónicas están en [AGENTS.md](../../AGENTS.md) y [fichas](../rules/README.md); el mapa, en [arbol.md](arbol.md). La conducta vigente está en [fichas funcionales](../features/roles.md).

## 1. Stack

| Tema | Elección |
|---|---|
| Runtime | .NET 10 (`global.json` SDK 10.0.400, `rollForward: latestPatch`, runner Microsoft.Testing.Platform) |
| Web | ASP.NET Core MVC (controllers). Sin Minimal APIs de negocio |
| Datos | PostgreSQL 18 + EF Core 10 (Npgsql). Una base, esquemas `platform`, `identity`, `tenant`, `public_site` y `engagement` |
| Identidad | ASP.NET Core Identity (solo usuarios, sin roles de Identity) + OpenIddict 7 (servidor y validación en la misma Api) |
| Validación | FluentValidation 12 |
| Caché | Redis como única caché compartida entre instancias, detrás de `HybridCache` sin copia local y con generaciones durables ([ADR 0052](../decisions/0052-cache-compartida-redis.md)) |
| Orquestación local | Aspire 13.6 (AppHost + ServiceDefaults) |
| Observabilidad | `Microsoft.Extensions.Logging` + OpenTelemetry (sin Serilog) |
| Tests | xUnit v3, Testcontainers (`postgres:18.x`), NetArchTest + Mono.Cecil, `FakeTimeProvider`, dobles a mano (sin Moq ni FluentAssertions) |
| Build | `TreatWarningsAsErrors`, `AnalysisLevel=10.0-recommended`, `EnforceCodeStyleInBuild`, BannedApiAnalyzers, Central Package Management; el CI verifica el formato con `dotnet format --verify-no-changes` (§22) |

Las versiones son las mismas de `Directory.Packages.props`. `NodaTime` no se usa: alcanza con `TimeZoneInfo` e IDs IANA.

## 2. Solución y proyectos

```
ArquitecturaBaseMultitenant.slnx
├─ src/
│  ├─ ArquitecturaBaseMultitenant.Domain            (sin paquetes, solo BCL)
│  ├─ ArquitecturaBaseMultitenant.Application       → Domain
│  ├─ ArquitecturaBaseMultitenant.Infrastructure    → Application
│  ├─ ArquitecturaBaseMultitenant.Api               → Application, Infrastructure (solo Program.cs), ServiceDefaults
│  ├─ ArquitecturaBaseMultitenant.ServiceDefaults   (IsAspireSharedProject)
│  └─ ArquitecturaBaseMultitenant.AppHost           → Api (recurso Aspire)
├─ tests/
│  ├─ ArquitecturaBaseMultitenant.Domain.UnitTests
│  ├─ ArquitecturaBaseMultitenant.Application.UnitTests
│  ├─ ArquitecturaBaseMultitenant.Api.IntegrationTests   (Api + persistencia + RLS, con Testcontainers)
│  └─ ArquitecturaBaseMultitenant.ArchitectureTests
└─ tools/
   └─ ArquitecturaBaseMultitenant.RealE2ESetup          (prepara la base aislada del E2E real)
```

**`tools/` solo tiene el soporte del E2E real**, nunca algo para operar ([ADR 0017](../decisions/README.md)):
- El primer operador de plataforma sale del seed (`Seed:PlatformOwner`), como el `InitialAdmin` de la base.
- El rol de base de datos en runtime lo crea el bootstrap de desarrollo, o el DBA en producción.
- Las migraciones fuera de Development se aplican con un migration bundle.

Si más adelante hace falta una CLI, la decisión va con su ADR.

## 3. Capas y dependencias

Lo verifica `ArchitectureTests`.

| Proyecto | Puede referenciar | Contiene |
|---|---|---|
| Domain | nada | entidades, value objects, `<Entidad>Errors`, `Result`, catálogos de permisos, enums; `CurrencyCode` valida sintaxis y `Money.Round(minorUnits)` recibe un dato |
| Application | Domain, FluentValidation, algunos `Microsoft.Extensions.*` (lista blanca en `ApplicationPackagesTests`) | interfaces y servicios de casos de uso, modelos `*Request/*Response/*Row`, validadores, puertos de persistencia e integración, resources |
| Infrastructure | Application, Domain | EF Core, `ApplicationDbContext`, interceptores, repositorios, readers, Identity, OpenIddict, correo, outbox, colas y trabajos programados, caché, RLS, y la parte técnica de cada módulo |
| Api | Application, Infrastructure (solo desde `Program.cs`), ServiceDefaults | controllers, contratos HTTP, autorización, adaptadores de la petición, manejo de errores, hosting del SPA |

**El recorrido de un request de negocio es fijo:**

```
Api/Controllers
  → Application/Interfaces/Services        (I<X>Service)
    → Application/Services/<Área>          (<X>Service + helpers)
      → Application/Interfaces/Persistence (I<X>Repository, I<X>Reader, IUnitOfWork)
      → Application/Interfaces/Integrations/<Tema>
        → Infrastructure
```

Prohibido:
- `ICommand`, `IQuery`, handlers, MediatR, `Application/Features`, repositorio genérico, Scrutor, AutoMapper, Minimal APIs de negocio;
- que `IQueryable` o `Expression<>` salgan de Infrastructure;
- que Application use `HttpContext`, EF o `ApplicationDbContext`.

Los límites y sufijos de helpers están en [capas y flujo](../rules/capas-y-flujo.md). Cada capa registra sus implementaciones; Api compone.

## 4. Carpetas y archivos que marcan el patrón

El mapa único está en [arbol.md](arbol.md). Roles es el [área de referencia](../features/roles.md).

### 4.1 Domain

[Capas y flujo](../rules/capas-y-flujo.md) y [persistencia](../rules/persistencia-ef.md).

### 4.2 Application

[Capas y flujo](../rules/capas-y-flujo.md), [guardado](../rules/guardado.md) y [validación](../rules/validacion.md).

### 4.3 Infrastructure

[Persistencia](../rules/persistencia-ef.md), [módulos](../rules/modulos.md) y [configuración](../operations/configuracion.md).

### 4.4 Api

[API HTTP](../rules/api-http.md) y [permisos](../rules/permisos.md).

### 4.5 AppHost y ServiceDefaults

AppHost orquesta el entorno; ServiceDefaults reúne observabilidad y health.

### 4.6 Tests

[Tests](../rules/tests.md) y [arnés](arnes.md).

## 5. Patrón MVC: controller → servicio → repositorio

### Controller

[API HTTP](../rules/api-http.md): contrato → modelo → servicio → respuesta.

### Servicio

[Capas y flujo](../rules/capas-y-flujo.md) y [guardado](../rules/guardado.md).

### Repositorio, reader y UnitOfWork

[Persistencia](../rules/persistencia-ef.md), [guardado](../rules/guardado.md) y [concurrencia](../rules/concurrencia.md).

## 6. Result pattern y manejo de errores

[Result y errores](../rules/result-y-errores.md) define códigos, tipos y ProblemDetails; [validación](../rules/validacion.md) define errores por campo. Los mappers traducen el resultado al contrato HTTP común.

## 7. Inyección de dependencias

| Capa | Punto de entrada | Qué registra |
|---|---|---|
| Application | `AddApplication()` | Un `<Área>Registration.cs` por área en `Services/<Área>/`, con sus options (`BindConfiguration + ValidateDataAnnotations + ValidateOnStart`) y cada servicio y helper con `AddScoped`, uno por uno y una sola vez; validadores (`AddValidatorsFromAssembly(includeInternalTypes: true)`), `IRequestValidator` y `ReferenceDataService` (los puertos viven aquí, los implementa Infrastructure) |
| Infrastructure | `AddInfrastructure(cfg, env)` | `TryAddSingleton(TimeProvider.System)`; `TenantContext` (scoped, un registro para `ITenantContext` y otro para `ITenantScope`); los interceptores, en orden: TenantConnection → TenantStamp → SoftDelete → Auditable → AuditTrail → CacheTagCollector → CacheGenerationInterceptor (avanza las generaciones en la transacción) → `AfterCommitInterceptor` (corre lo que un helper dejó para después del commit, como los avisos en vivo); `AddDbContext`, `IUnitOfWork`, repositorios, readers y los subregistros `AddIdentityServices`, `AddOpenIddictServer`, `AddMessaging`, `AddQueues`, `AddScheduling`, `AddCaching` (Redis desde `ConnectionStrings:cache`). Los cinco puertos de referencia los implementa `ReferenceDataReader`, que lee la base con caché; `JsonReferenceDataCatalog` solo alimenta a `ReferenceDataSeeder` y, en el exportador OpenAPI, que arma el host sin base, atiende los puertos. Los módulos se registran aparte, con su `AddWhatsAppModule()`, `AddAssistantModule()`, `AddFormsModule()` en cada capa y `AddIntegrations().AddIntegrationsModule().AddIntegrationsApiModule()` (Integraciones y su servidor MCP), llamados desde `Program.cs` |
| Api | `AddPresentation()` | ProblemDetails, `GlobalExceptionHandler`, autorización (policy provider y handlers), localización, rate limiting, OpenAPI, `AddControllers` con un solo `ConfigureJson` |

- Sin Scrutor y sin registrar por reflexión.
- Lifetimes:
  - **scoped**: servicios, repositorios, readers, `TenantContext` y `CurrentUser`;
  - **singleton**: `TimeProvider`, clientes HTTP tipados, `CacheKeys` y parsers sin estado.
- Un trabajo de fondo corre en su propio scope y fija la organización con `ITenantScope`: lo hacen `QueuedMessageRunner` para los mensajes y `TenantJobRunner` para los trabajos por reloj (§21).

## 8. Contexto de la petición

| Interfaz (Application) | Implementación | Fuente |
|---|---|---|
| `ICurrentUser` | `Api/RequestContext/CurrentUser` | claims `sub` y `access` (`consumer`, `business` o `platform`) |
| `IPublicSiteContext` | `Api/Tenancy/PublicSiteContext` | `BusinessTenantId?` y `Slug?` de la organización publicada y activa del subdominio; **solo** para leer lo público |
| `ITenantContext` | `Infrastructure/Persistence/TenantContext` | tenant del acceso activo (`TenantId` y `TenantKind`: el espacio personal en B2C, la organización en B2B). Lo carga `TenantResolutionMiddleware` desde los claims, o `ITenantScope.Enter(tenantId)` en plataforma, workers y altas |
| `IRequestInfo` | `Api/RequestContext/RequestInfo` | IP (después de ForwardedHeaders) y user agent |

- `ITenantContext.TenantId` **nunca** sale de un header, del body ni de la query.
- `PublicSiteResolutionMiddleware` consulta `IPublicSiteReader` una vez por pedido y solo para rutas `[PublicSite]`. El host debe ser exactamente `<slug>.<host del issuer>`, sin distinguir mayúsculas y con el mismo puerto; `TenantSlug.Create` valida la etiqueta y el reader descarta los nombres reservados. Sin sitio, `[PublicSite]` devuelve 404 `PublicSite.PublicPage.NotFound` con `traceId`. El contexto público nunca modifica `ITenantContext` y no usa caché por decisión ([sitio público](../features/sitio-publico.md)).
- Las rutas de plataforma reciben el `tenantId` en la URL como **objetivo**; el servicio de plataforma, después de autorizar, entra con `ITenantScope.Enter(tenantId)`.

## 9. Persistencia

Un ApplicationDbContext compone el núcleo y los contribuidores instalados. Los esquemas y barreras están en [multitenancy](multitenancy.md#9-barreras); entidades, índices y convenciones en [persistencia EF](../rules/persistencia-ef.md). La guía de [migración](../guides/migracion.md) contiene el comando y la revisión del SQL. DesignTime construye el mismo modelo sin arrancar la Api ni conectar una base. Development aplica migraciones con la conexión administrativa; producción usa un migration bundle antes del tráfico.

**Dos versiones conviven en cada despliegue** ([ADR 0060](../decisions/0060-dos-versiones-conviven.md)): la migración corre antes que la imagen nueva y la vieja atiende hasta que la nueva pasa readiness, y al volver a la imagen anterior la vieja lee lo que escribió la nueva. Por eso se agrega antes de borrar, un valor nuevo de un enum guardado como texto se lee un despliegue antes de escribirse y las colas devuelven, con espera, lo que una copia no entiende. Las reglas del esquema están en [migración](../guides/migracion.md#convivencia-de-versiones).

### Paginado, orden y búsqueda

[Paginado y búsqueda](../rules/paginado-y-busqueda.md) define páginas, cursores, orden estable e índices. Los readers proyectan; los repositorios conservan entidades tracked para escribir.

## 10. Auditoría

[Auditoría](../rules/auditoria.md) distingue marcas de fila, AuditEntries privados y SecurityEvents globales. Los cambios y su rastro se confirman juntos; los lectores traducen sin reconstruir datos personales.

## 11. Fechas, UTC y zonas horarias

[Fechas y zonas](../rules/fechas-y-zonas.md) define TimeProvider, UTC, fechas civiles y conversión temporal.

## 12. Idioma, traducciones y resources

[Textos y traducciones](../rules/textos-y-traducciones.md) define cultura, resources es/en y voseo. [Datos de referencia](../rules/datos-de-referencia.md) aporta opciones, relaciones y patrones. Accept-Language gobierna cada petición; los workers reciben cultura explícita.

## 13. Autenticación: Identity + OpenIddict

- OpenIddict 7 corre como **servidor en la misma Api**:
  - Authorization Code + PKCE (obligatorio) + refresh tokens. Sin client credentials.
  - Endpoints `connect/authorize|token|logout|userinfo|revoke|introspect` (`AuthServerDefaults`).
  - Scopes `openid profile email offline_access api`.
- **Un solo cliente público, `web`**, para el SPA. El área la decide el claim `access`: `consumer` → espacio personal y páginas públicas; `business` → la organización; `platform` → el backoffice. `SubdomainApplicationManager<TApplication>`, registrado como genérico abierto de OpenIddict, conserva las URI fijas y delega a `SubdomainRedirectUriValidator` únicamente los retornos dinámicos de `web`: `/auth/callback`, `/silent-renew.html` y `/` para la salida. Exige una etiqueta válida sobre el host, esquema y puerto del issuer, sin userinfo, query ni fragmento, con publicación activa y no bloqueada; también amplía la búsqueda de cliente para salir sin `client_id`. No guarda comodines ni desactiva validaciones del protocolo.
- **El issuer es fijo** (el dominio principal). Desde un subdominio, `authorize` y `logout` son navegaciones al dominio principal, donde vive la cookie de `/connect`; el canje del código, la renovación y `userinfo` van a `/connect/*` del propio origen del subdominio (multitenancy.md §5).
- **Recuperación silenciosa en un subdominio:** `ConnectController` usa `GetActiveUserAsync` para `consumer` con `prompt=none`; una cuenta sin espacio personal recibe `login_required` sin crearlo. El ingreso interactivo conserva el alta, y Business mantiene `SelectAccessAsync` para recordar la organización al cambiar de perfil en silencio. La CSP amplía sólo `frame-ancestors` de `/connect/authorize` y `frame-src` del HTML de un subdominio con el esquema y puerto del issuer; las demás directivas y respuestas no cambian.
- Duraciones configurables en `Authentication:Lifetimes` (`SessionLifetimeOptions`); por defecto, código 5 min, access token 15 min, refresh 30 días con rotación y cookie del navegador 30 días. `EnableTokenEntryValidation` permite la revocación inmediata.
- **Claims** (`OpenIdPrincipalFactory`): `sub`, `name`, `email`, `access` (`consumer` | `business` | `platform`) y el tenant del acceso activo: `tenant_id` y `tenant_kind` (`personal` | `business`). `access`, `tenant_id` y `tenant_kind` viajan tanto en el access token como en el id token firmado: el SPA lee este último para elegir la ruta del acceso activo. **Ni los permisos ni los roles viajan en el token**: se consultan en vivo, con caché.
- Cookies de Identity solo para `/account` y `/connect` (HttpOnly, Secure, SameSite Lax). La Api usa bearer. Una política única (`CookiePolicyExtensions`) deja toda cookie de la Api Secure, HttpOnly, SameSite Lax como mínimo y sin `Domain`: ninguna se amplía a los subdominios. La de correlación de Google es Lax, porque Google vuelve con un GET de navegación a `/signin-google`.
- La cookie de cada ingreso lleva un identificador aleatorio de sesión de navegador. Cada autorización OpenIddict conserva ese identificador; al salir se revocan todas las autorizaciones y refresh tokens de esa sesión, incluidos los accesos anteriores, sin cerrar las sesiones de otros dispositivos. La renovación conserva el identificador de autorización.
- La autorización conserva también `access` y, si corresponde, `tenant_id`, para que `TokenRevoker` pueda revocar un acceso o una organización. `RevokeTenantAsync` consulta las autorizaciones de la organización con búsqueda indexada (`IX_OpenIddictAuthorizations_TenantId`), sin recorrer las de otras organizaciones.
- Si la renovación del token falla, el SPA inicia una autorización con `prompt=login`: `ConnectController` presenta el formulario aunque la cookie de Identity siga viva y quita ese prompt del `returnUrl` interno. Tras verificar el código, el authorize reanudado usa la cookie nueva sin volver al formulario.
- En cada request autenticado, `TenantResolutionMiddleware` verifica (con caché de 60 s, invalidado al cambiar de estado) que la identidad, la membresía y el tenant del acceso activo estén activos. Suspender una organización revoca los tokens emitidos para ella; suspender una identidad, todos los suyos, en los dos accesos.

Los recorridos de ingreso, Google, métodos, invitaciones, enlaces y recuperación están en [Identidad](../features/identidad.md); el modelo de [una cuenta con dos accesos](multitenancy.md#3-una-cuenta-dos-accesos) explica la elección del perfil. Los [operadores](../features/plataforma.md) usan cuentas exclusivas de Plataforma. La cookie pública permite iniciar OIDC; no sustituye bearer para las rutas privadas. Un cambio de acceso emite tokens nuevos, y el cliente limpia sus consultas antes de montar el contexto nuevo.

## 14. Autorización

[Permisos](../rules/permisos.md) define los cuatro catálogos, la autorización por acceso y empresa y sus policies. [Roles](../features/roles.md) explica los alcances de organización y empresa. [Plataforma](../features/plataforma.md) define los permisos individuales de operadores. Los tokens identifican el acceso y los permisos se consultan en vivo. `ResourceNotFoundResultHandler` devuelve 404 cuando la autorización indica que la empresa queda fuera de la organización activa. Cada requisito lee una sola vez cada proyección de permisos.

**La campana** ([Identidad](../features/identidad.md#la-campana)): `GET /api/notifications` y marcar leído, en los tres accesos. Los avisos no se guardan: cada área, y cada módulo en su registro, aporta una fuente `INotificationSource` (sufijo `NotificationSource`) que lee con el alcance de quien mira; `NotificationService` las junta de a una, deja afuera la que falla y guarda solo qué abrió cada cuenta (`identity.NotificationReads`, global; se borra con la cuenta y a los 90 días).

## 15. WhatsApp: un módulo quitable

[Módulos](../rules/modulos.md) define el límite quitable; [WhatsApp](../features/whatsapp.md) describe disponibilidad, webhook, bot, mensajes y cuotas. [Configuración](../operations/configuracion.md) y [plantillas](../operations/whatsapp-plantillas.md) explican la operación. El [Asistente](../features/asistente.md) usa la misma composición neutral.

## 16. Pipeline HTTP (`Program.cs`)

El orden es el de `Program.cs`:

| # | Paso | Para qué |
|---|---|---|
| 1 | `UseForwardedHeaders` | la IP y el esquema reales detrás del proxy |
| 2 | `UseSecurityHeaders` y la política de cookies (`CookiePolicyExtensions`) | encabezados y cookies de toda respuesta (§19) |
| 3 | `UseRequestLocalization` | la cultura del pedido, de las de `ICultureCatalog` |
| 4 | `UseExceptionHandler` · `UseStatusCodePages` | ProblemDetails; todo lo que puede cortar con un error va después |
| 5 | `InstalledModuleRouteMiddleware` | 404 a las rutas de un módulo que no está instalado |
| 6 | `IntegrationCredentialMiddleware` | solo en el POST del transporte MCP: autentica la credencial de integración y fija su alcance y su cuota antes de leer el cuerpo |
| 7 | `UseAuthentication` | |
| 8 | `PlatformLiveNoticeSessionMiddleware` | solo en la ruta de avisos en vivo de Plataforma, que se autentica con su cookie |
| 9 | `UseOpsDashboard` | el tablero `/ops/hangfire`, en una rama propia: no pasa por cuotas, aceptación legal ni módulos |
| 10 | `RateLimitMiddleware` (`PreTenancy`) | primera pasada de cuotas: IP (o IP pública en el sitio público), identidad firmada y los perfiles de ruta por IP o identidad, antes de consultar la organización o el sitio público |
| 11 | `TenantResolutionMiddleware` | la organización del claim, con la membresía activa verificada |
| 12 | `RateLimitMiddleware` (`Tenant`) | segunda pasada: la cuota de la organización, solo con la membresía ya validada |
| 13 | `RequestLogScopeMiddleware` · `TenantTelemetryMiddleware` | ids de persona y organización en los logs y la telemetría |
| 14 | `PublicSiteResolutionMiddleware` | el sitio del subdominio, solo en rutas `[PublicSite]` |
| 15 | `LegalAcceptanceMiddleware` | frena a quien debe aceptar una versión nueva de los términos |
| 16 | `FeatureGateMiddleware` | 404 a un módulo apagado, después de validar el acceso y antes de autorizar ([modulos-habilitados](../rules/modulos-habilitados.md)) |
| 17 | `UseAuthorization` · `UseRequestTimeouts` | |
| 18 | OpenAPI y Swagger UI en Development; `UseHsts` en el resto · `UseHttpsRedirection` | |
| 19 | `UseStaticFiles` (si hay wwwroot) | |
| 20 | `MapDefaultEndpoints` · `MapControllers` · `MapIntegrationsMcp` · `UseSpaFallback` | `/health` y `/alive`, los controllers, el servidor MCP en `/mcp` y el `index.html` del SPA para lo demás |

Las cuotas van en dos pasadas para que un pedido sin organización válida no llegue a consultarla, y para que la cuota de una organización cuente solo a sus miembros activos.

Con el argumento `PdfInspectionWorker.Command`, el mismo ejecutable inspecciona un PDF en un proceso aparte y termina, sin armar la Api.

Antes del pipeline, `Program.cs` prepara la base: en Development, el bootstrap (roles, base ICU y migraciones); fuera de él, la validación del rol de runtime; y el seed, salvo en Testing.

`PublicSiteResolutionMiddleware` resuelve el host solo si el endpoint declara `[PublicSite]`. `PublicSiteReader` une la página pública con la organización, sin ignorar filtros ni cambiar el contexto privado: exige página publicada, sin bloqueo de moderación, organización Business activa y slug no reservado. Las rutas privadas no consultan ese reader.

## 17. Logging, OpenAPI, health, rate limiting, caché

- **Logging:** `[LoggerMessage]` obligatorio (`CA1848` como warning, que rompe el build). Nunca se registran códigos, tokens, enlaces, emails completos ni teléfonos. Cada log de negocio lleva un scope con `TenantId`.
- **OpenAPI:** `/openapi/v1.json` y Swagger UI solo en Development. El build exporta `docs/contracts/openapi.json` con `Microsoft.Extensions.ApiDescription.Server`, como en ArquitecturaBase; el front lo usa para generar sus tipos. El CI falla si el archivo commiteado no coincide con el generado.
- **Health:** `/health` agrega los chequeos de disponibilidad y `/alive` comprueba la vida del proceso. `dead-letters` degrada `/health` si hay fallas recientes en la cola de muertos. El muestreo corre cada 60 s con la conexión de Messaging y el chequeo HTTP lee la última muestra en memoria. `Queues:DeadLetterHealthWindowMinutes` fija la ventana (15 min por defecto). El rol de runtime se valida una sola vez al arrancar.
- **Varias copias:** la Api corre en dos o más copias para todas las organizaciones. `/health` guarda su resultado dos segundos, así un sondeo frecuente no agota la base, y la actualización que comparten los sondeos corta a los 5 s con Unhealthy; su chequeo de la base usa un pool aparte de una sola conexión, y el pool de cada copia queda por debajo del límite del servidor. Los proxies de confianza se declaran en `ForwardedHeaders` con `KnownProxies` o `KnownNetworks`, o con `TrustAll` para un ingress que no expone la Api, sin combinarlo con las listas (`ForwardedHeadersExtensions`, con `ForwardLimit = 1`); con uno mal configurado, todas las organizaciones comparten la cuota de una sola dirección. La guarda que impide arrancar sin declararlos fuera de Development y Testing está pendiente (E10, [runbook](../operations/runbook.md)). El apagado da 30 s (`HostOptions:ShutdownTimeout`, con margen para `OutboxOptions`: 15 s + 10 s < 30 s), y el envío de un correo tiene su plazo dentro de ese margen. Cada trabajo de fondo que borra o avisa corre una vez entre copias ([concurrencia](../rules/concurrencia.md)).
- **Rate limiting (cuotas):** [ficha](../rules/cuotas.md).
  - `RateLimitMiddleware` corre en dos pasadas (§16): antes de resolver la organización cuenta `ip` (`publicIp` en el sitio público) e `identity`, y después, `tenant`. Cada ruta suma su perfil en la pasada que corresponde a su partición. Quedan afuera los assets, los probes y `/connect`.
  - Los perfiles son los de `RateLimitProfile`, y sus valores los guarda la configuración de Plataforma. Redis admite cada pedido con un script, en ventanas fijas UTC; sin Redis cuenta PostgreSQL, con continuidad en los dos sentidos.
  - Un 429 sale como ProblemDetails `Security.RateLimit.Exceeded` con `retryAfter` en segundos y `Retry-After`; el webhook conserva su código. `shared/api/httpClient` del front lo convierte en `ApiError.retryAfterSeconds` para la cuenta regresiva del botón.
- **Caché:** Redis es la única caché ([ficha](../rules/cache.md), [ADR 0052](../decisions/0052-cache-compartida-redis.md)). Toda lectura pasa por `SharedCache` desde una caché del inventario cerrado; la clave lógica sale de `CacheKeys` con su alcance (`t:{tenantId}:` privado, `s:{businessTenantId}:` página pública, `u:{userId}:` identidad y accesos, `p:` plataforma) y la física lleva la aplicación, el ambiente, la versión del esquema y las generaciones de sus etiquetas. El commit que cambia los datos avanza esas generaciones (`CacheGenerationInterceptor`) y después las invalida; nadie invalida a mano. Sin Redis, la lectura va a PostgreSQL y `/health` responde 200 en Degraded, así la copia sigue en el tráfico; si Redis acepta la conexión y no contesta, su chequeo se corta a los 2 s, antes del tope de 5 s de `/health` ([ADR 0058](../decisions/0058-sin-redis-la-copia-sigue-en-el-trafico.md)); `/alive` no lo incluye.

## 18. Representación y formato de datos (unificado)

### Contrato en la API (JSON)

[Números y moneda](../rules/numeros-y-moneda.md), [fechas](../rules/fechas-y-zonas.md), [teléfonos](../rules/telefonos.md), [identificación fiscal](../rules/identificacion-fiscal.md) y [API HTTP](../rules/api-http.md) definen la representación.

### Formato del lado del backend

DisplayFormatter recibe cultura y zona explícitas. El [catálogo común de formatos](../../../ArquitecturaBaseMutitenantFront/docs/rules/formatos.md) describe la presentación; los dos repos consumen [los mismos casos](../contracts/format-cases.json). La precisión técnica IA se limita a [ADR 0051](../decisions/0051-precision-tecnica-de-costos-ia.md).

## 19. Front y hosting

- El SPA vive en `../ArquitecturaBaseMutitenantFront`. El SPA y la Api se sirven desde el **mismo origen en cada host**, el dominio principal y cada `<slug>.plataforma.com`: en producción desde wwwroot, con DNS y certificado comodín; en desarrollo, con el proxy de Vite por host (`*.localtest.me`). **No hay CORS**, tampoco en los subdominios.
- Los prefijos del back son una lista a mano, `SpaExtensions.BackendPrefixes`, y se atienden igual en todos los hosts; lo demás cae en el SPA. Incluye `/swagger` y `/openapi` para que fuera de Development devuelvan 404 en vez del SPA. Un prefijo nuevo se suma ahí, al `SpaHostingTests` y al `server.proxy` de `vite.config.ts` ([prefijo de backend](../guides/prefijo-de-backend.md)).
- En desarrollo, el issuer es `https://localtest.me:5174/`: AppHost pasa el mismo valor a Api, Vite y RealE2ESetup. Los callbacks fijos son del dominio principal; los dinámicos conservan origen y puerto del subdominio publicado. Google registra `https://localtest.me:5174/signin-google`. No se siembran sitios de ejemplo en Development.
- **Encabezados:** toda respuesta, también los 4xx y 5xx, lleva `X-Content-Type-Options`, `Referrer-Policy`, una `Permissions-Policy` que apaga cámara, micrófono, ubicación, pagos, USB y sensores, y la CSP. Fuera de Development, HSTS dura un año e incluye los subdominios, donde viven las páginas públicas de las organizaciones. La CSP se arma por directivas, sin scripts en línea ni eval y con `object-src 'none'`; los estilos en línea de los componentes son la única excepción y viven solo en `style-src`. Un módulo suma orígenes https a `script-src`, `frame-src` o `connect-src` con `IContentSecurityPolicySource`, y el núcleo los valida al arrancar: WhatsApp aporta el SDK y los marcos de Meta.
- La arquitectura del front está en `../ArquitecturaBaseMutitenantFront/docs/architecture/frontend.md`.

## 20. Reglas de datos que se aplican solas

Las convenciones de JSON, EF y MVC aplican las [fichas](../rules/README.md). El inventario transversal está en [estándares](estandares.md). Una feature usa sus piezas existentes y copia Roles; no duplica validación, normalización, formatos ni guardado ([duplicacion](../rules/duplicacion.md)).

Los archivos privados de Organización y Plataforma se registran en `StoredFiles` y `PlatformStoredFiles`. El módulo aporta la política de su uso y guarda el vínculo. La [ficha de archivos](../rules/archivos.md) describe la inspección y el guardado fuera de la unidad de trabajo, la apertura con permisos y la limpieza durable.

## 21. Trabajos de fondo

Lo que dispara un hecho es un mensaje de Wolverine que sale con el commit, y lo que corre por reloj es un trabajo recurrente de Hangfire que corre una vez entre copias ([trabajos-de-fondo](../rules/trabajos-de-fondo.md), [ADR 0076](../decisions/0076-mensajeria-y-trabajos-programados.md)). Las dos librerías viven solo en Infrastructure y Api; Application ve los puertos de `Interfaces/Integrations/Messaging/`. Qué mensajes y trabajos existen: [trabajos de fondo](trabajos-de-fondo.md).

**Un mensaje.** El mensaje lleva solo ids, enums, números, `bool` y fechas UTC; se declara una vez, con una identidad estable que nunca se reusa, y lo consume un servicio de Application. Extracto de `Application/Services/Files/StoredFileQueuedMessageContributor.cs`:

```csharp
QueuedMessageDefinition.For<DeleteStoredFiles>("files.delete-stored-files",
    [TimeSpan.FromSeconds(10), TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(5)]),
```

Se encola dentro de `ExecuteInTransactionAsync`, así el sobre se guarda con el commit o desaparece con el rollback, y el consumidor ya corre dentro de `ITenantScope.Enter(message.TenantId)`, con su `OperationLog` y su `IUnitOfWork`.

El consumidor se registra como `IQueuedMessageConsumer<DeleteStoredFiles>` y el contributor como `IQueuedMessageContributor`. Wolverine solo ve el adaptador genérico de Infrastructure (`Queues/QueuedMessageConsumerAdapter.cs`), y el ejecutor (`Queues/QueuedMessageRunner.cs`) abre el scope, entra a la organización, no reintenta un `Result` fallido y guarda la falla saneada. El mismo mensaje puede llegar dos veces: el consumidor comprueba si ya lo hizo.

**Un trabajo.** Vive en Infrastructure, con id `<área>.<qué>` y un cron en UTC, y se registra con `AddScheduledJob<T>()`; si recorre organizaciones, usa `TenantJobRunner`. Extracto de `Infrastructure/Files/StoredFileSafetyNetJob.cs`:

```csharp
internal sealed class StoredFileSafetyNetJob(TenantJobRunner scopes, ...) : IScheduledJob
{
    public static string Id => "files.safety-net";

    public static string Cron => "8 * * * *";
```

Hangfire guarda siempre la misma llamada, `ScheduledJobDispatcher.RunAsync(id, ct)`, sin reintentos y con `[SkipWhenRunning]`, que toma un advisory lock por id en una conexión sin pool y lo suelta al terminar o si la copia se cae. Al arrancar, el catálogo se sincroniza, y un id que una copia vieja no conoce se saltea.

**El presupuesto de conexiones** sale de `DatabaseConnections`, que arma una cadena por uso (la app, las lecturas propias de la caché, Wolverine, Hangfire y la salud) con su `ApplicationName` y el tope de `DatabasePoolOptions` (`Database:Pools`; los valores, en [configuración](../operations/configuracion.md)). Los locks de los trabajos por reloj usan una cadena aparte sin pool, a lo sumo una conexión por worker de Hangfire. El número final de conexiones y de copias se fija con el despliegue (E10). Los esquemas `messaging` y `hangfire` quedan fuera del modelo de EF, son de `mt_owner` y `mt_app` tiene solo DML; el tablero de Hangfire se describe en el [manual de operación](../operations/runbook.md#el-tablero-de-trabajos-opshangfire).

## 22. Qué corre el CI

`.github/workflows/ci.yml` corre en cada PR y en cada push a `main`; un push nuevo a un PR corta la corrida vieja de ese PR. Usa solo el checkout del back ([arnés](arnes.md#5-el-arnés-se-verifica-a-sí-mismo)). Los trabajos corren a la vez:

| Trabajo | Qué hace |
|---|---|
| Verificar formato | `dotnet format --verify-no-changes` sobre la solución |
| Compilar y tests rápidos | los tests del generador de datos de referencia, los `*.test.mjs` de los arneses y del reparto de la integración, el detector `realinear-docs` (informativo: no frena), `dotnet build` en Release, la comparación de `docs/contracts/openapi.json` y `assistant-actions.json` con los generados, y los tests de Domain, Application y Architecture |
| Integración, en cuatro partes | cada parte compila los tests de integración y corre un cuarto de las clases, repartidas según lo que tardaron en la última medición (`Support/repartir-clases.mjs`), con el Docker del runner para Testcontainers |
| `build-and-test` | junta el resultado de los anteriores en un solo check |
| Avisar si main queda en rojo | solo en un push a `main`: abre el issue «main en rojo» si falla, y lo cierra cuando el último commit de `main` vuelve a verde |

Los tests corren con `--hangdump`: si ninguno avanza en 10 minutos, se corta la corrida y queda el volcado como artefacto.

| Otro workflow | Cuándo | Qué hace |
|---|---|---|
| `docs-site.yml` | push a `main` que toca `docs/` o `scripts/docs-site/` | prueba el convertidor, arma la web, la valida con la CLI de Mintlify y la deja en la rama `docs-site` |
| `bot-pruebas.yml` | cambios en `.github/bot/` o en los workflows del bot | los tests del orquestador del bot |
| `bot-planificar.yml` · `bot-programar.yml` | a mano o desde Jira | el [bot de desarrollo](../guides/bot-de-desarrollo.md) |
