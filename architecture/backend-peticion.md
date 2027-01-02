---
title: "Petición y pipeline HTTP"
sidebarTitle: "Cómo entra un pedido"
icon: "log-in"
description: "Qué sabe el backend de cada petición y por qué pasos pasa antes de llegar a un controller."
---

## 8. Contexto de la petición

| Interfaz (Application) | Implementación | Fuente |
|---|---|---|
| `ICurrentUser` | `Api/RequestContext/CurrentUser` | claims `sub` y `access` (`consumer`, `business` o `platform`) |
| `IPublicSiteContext` | `Api/Tenancy/PublicSiteContext` | `BusinessTenantId?` y `Slug?` de la organización publicada y activa del subdominio; **solo** para leer lo público |
| `ITenantContext` | `Infrastructure/Persistence/TenantContext` | tenant del acceso activo (`TenantId` y `TenantKind`: el espacio personal en B2C, la organización en B2B). Lo carga `TenantResolutionMiddleware` desde los claims, o `ITenantScope.Enter(tenantId)` en plataforma, workers y altas |
| `IRequestInfo` | `Api/RequestContext/RequestInfo` | IP (después de ForwardedHeaders) y user agent |

- `ITenantContext.TenantId` **nunca** sale de un header, del body ni de la query.
- `PublicSiteResolutionMiddleware` consulta `IPublicSiteReader` una vez por pedido y solo para rutas `[PublicSite]`. El host debe ser exactamente `<slug>.<host del issuer>`, sin distinguir mayúsculas y con el mismo puerto; `TenantSlug.Create` valida la etiqueta y el reader descarta los nombres reservados. Sin sitio, `[PublicSite]` devuelve 404 `PublicSite.PublicPage.NotFound` con `traceId`. El contexto público nunca modifica `ITenantContext` y no usa caché por decisión ([sitio público](/features/sitio-publico)).
- Las rutas de plataforma reciben el `tenantId` en la URL como **objetivo**; el servicio de plataforma, después de autorizar, entra con `ITenantScope.Enter(tenantId)`.

## 16. Pipeline HTTP (`Program.cs`)

**Por qué pasos pasa un pedido antes del controller:**

```mermaid
%%{init: {'theme':'base','themeVariables':{'primaryColor':'#EEF2FF','primaryBorderColor':'#4F46E5','primaryTextColor':'#312E81','lineColor':'#4F46E5','edgeLabelBackground':'#EEF2FF','fontSize':'15px'},'flowchart':{'nodeSpacing':24,'rankSpacing':34,'padding':9,'wrappingWidth':150}}}%%
flowchart TD
  A["Llega el pedido"] --> B["Se preparan encabezados, idioma y errores"]
  B --> C["Se identifica quién llama"]
  C --> D["Se cuenta la cuota por IP y por persona"]
  D --> E["Se valida la organización y se cuenta su cuota"]
  E --> F["Se miran términos, módulo encendido y permisos"]
  F -->|"Todo bien"| G["Llega al controller"]
  F -->|"Algo no se cumple"| H["Se corta con un error"]
  D -->|"Superó la cuota"| H
  E -->|"No es válida, o superó la suya"| H
```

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
| 16 | `FeatureGateMiddleware` | 404 a un módulo apagado, después de validar el acceso y antes de autorizar ([Módulos por organización](/rules/modulos-habilitados)) |
| 17 | `UseAuthorization` · `UseRequestTimeouts` | |
| 18 | OpenAPI y Swagger UI en Development; `UseHsts` en el resto · `UseHttpsRedirection` | |
| 19 | `UseStaticFiles` (si hay wwwroot) | |
| 20 | `MapDefaultEndpoints` · `MapControllers` · `MapIntegrationsMcp` · `UseSpaFallback` | `/health` y `/alive`, los controllers, el servidor MCP en `/mcp` y el `index.html` del SPA para lo demás |

Ya en MVC, un pedido autorizado pasa por los filtros en este orden: el acceso declarado (`AccessFilter`), la prueba reciente de Plataforma (`RecentPlatformProofFilter`) o si la organización está disponible (`TenantAvailabilityFilter`, E10-H), el lugar de subida, la idempotencia, el cuerpo y la acción. Lo que rechazan los primeros no gasta la clave de idempotencia ni lee el archivo.

Las cuotas van en dos pasadas para que un pedido sin organización válida no llegue a consultarla, y para que la cuota de una organización cuente solo a sus miembros activos.

Con el argumento `PdfInspectionWorker.Command`, el mismo ejecutable inspecciona un PDF en un proceso aparte y termina, sin armar la Api.

Antes del pipeline, `Program.cs` prepara la base: en Development, el bootstrap (roles, base ICU y migraciones); fuera de él, la validación del rol de runtime; y el seed, salvo en Testing.

`PublicSiteResolutionMiddleware` resuelve el host solo si el endpoint declara `[PublicSite]`. `PublicSiteReader` une la página pública con la organización, sin ignorar filtros ni cambiar el contexto privado: exige página publicada, sin bloqueo de moderación, organización Business activa y slug no reservado. Las rutas privadas no consultan ese reader.
