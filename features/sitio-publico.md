---
title: "Sitio público de las organizaciones"
sidebarTitle: "Página pública"
icon: "globe"
description: "Cómo se publica la página de una organización en su propia dirección."
---

<Tip>¿Querés usar o probar esta función? [Ver el manual](/manual/organizacion/pagina-publica) · [Recorridos de QA](/manual/pruebas/index)</Tip>

Lo que ve cualquiera, sin entrar: la página de una organización en su subdominio `<slug>.<host del issuer>` (con el esquema y el puerto de `Authentication:Issuer`) y el directorio de organizaciones del dominio principal. El host resuelve solo lo público: nunca da acceso a la organización ni cambia el `tenant_id` del token. La edición y la publicación están en [Organizaciones y empresas](/features/organizaciones#página-pública); el manual, en [Página pública](/manual/organizacion/pagina-publica).

## El recorrido de una visita

```mermaid
%%{init: {'theme':'base','themeVariables':{'primaryColor':'#EEF2FF','primaryBorderColor':'#4F46E5','primaryTextColor':'#312E81','lineColor':'#4F46E5','edgeLabelBackground':'#EEF2FF','fontSize':'15px'},'flowchart':{'nodeSpacing':24,'rankSpacing':34,'padding':9,'wrappingWidth':150}}}%%
flowchart TD
  A["Alguien abre el subdominio de una organización"] --> B["Se comprueba que esté activa y con la página publicada"]
  B -->|"Sí"| C["Ve la página, sin entrar"]
  B -->|"No"| D["«Esta página no está disponible»"]
  C --> E["Si quiere, ingresa como persona"]
  E --> F["Vuelve a la misma página"]
```

**Por ejemplo:** una organización armó su página y todavía no la publicó. Quien abre el subdominio ve «Esta página no está disponible», sin el motivo. Le pasa también a alguien del equipo que puede editarla.

## Resolución del subdominio

- `PublicSiteResolutionMiddleware` acepta exactamente una etiqueta válida sobre el host y el puerto del issuer, sin distinguir mayúsculas, y llena `IPublicSiteContext` (`BusinessTenantId`, `Slug`) solo cuando la ruta declara `[PublicSite]`.
- `PublicSiteReader` resuelve el slug en la caché compartida (`s:<slug>`, 5 minutos, etiqueta `PublicSites`) y no guarda subdominios inexistentes. Cualquier cambio de una organización, su página o los slugs reservados avanza la generación de esa etiqueta ([Caché](/rules/cache)).
- Un sitio existe si la organización es Business y `Active`, la página está publicada y sin bloqueo de Plataforma, y el slug no está en `ReservedTenantSlugs` (tabla sembrada).
- El contenido y el logo se releen con esas mismas condiciones, con los filtros EF y RLS, sin `IgnoreQueryFilters` ni alcance privado: un retiro o una suspensión posterior a la resolución también deja de mostrarse.

## La página publicada

| Ruta | Acceso | Responde |
|---|---|---|
| `GET /api/public-site` | `[PublicSite][AllowAnonymous]` | `slug`, `name`, `description`, `logoUrl`, `address`, `phone` (E.164), `email` y `website`; lo no cargado va en `null` |
| `GET /api/public-site/logo` | `[PublicSite][AllowAnonymous]` | los bytes PNG, JPEG o WebP guardados |

- Nunca expone identificadores, versión, estado de publicación ni datos de moderación.
- `logoUrl` es relativo al subdominio: `/api/public-site/logo?v=<version>`. El `ETag` usa esa versión, `If-None-Match` responde 304 y la respuesta exige revalidación (`public, max-age=0, must-revalidate`), para que un retiro oculte también un logo que el navegador ya vio.
- `GET /api/public-site/slug-availability` comparte el prefijo pero no es `[PublicSite]`: la usan el registro y el editor de la página ([Organizaciones y empresas](/features/organizaciones#página-pública)).
- Los servicios de lectura usan `Result` y `OperationLog.RunAsync` sin registrar los datos de contacto.

## No disponible

- El dominio principal, un slug reservado o desconocido, una página inexistente, en borrador o bloqueada y una organización que no está activa responden el mismo 404 `PublicSite.PublicPage.NotFound`. El cuerpo es igual salvo `traceId`: no dice por qué.
- Vale también para un miembro de la organización: poder editar el borrador no lo publica.
- Una organización en [mantenimiento](/features/contrato-http#la-organización-no-está-disponible) (E10-H) sigue mostrando su sitio: se frena su acceso de empresa, no lo público.
- Una sesión Business de otra organización ve en el subdominio solo lo publicado; sus rutas privadas siguen leyendo su propio tenant.
- El front muestra «Esta página no está disponible» e «Ir a ArquitecturaBase».

## Ingresar desde la página

- La página ofrece «Ingresá para continuar» a quien no tiene sesión; entra como persona (`access=consumer`) y vuelve a la misma página.
- Hay un solo servidor OIDC con el issuer fijo en el dominio principal. `SubdomainApplicationManager` amplía solo el cliente `web`, sin guardar comodines, y `SubdomainRedirectUriValidator` acepta como retorno `/auth/callback` y `/silent-renew.html` (y `/` para la salida) de un subdominio que hoy resuelve como sitio, con el mismo esquema y puerto y sin usuario, query ni fragmento.
- `authorize` y `logout` navegan al dominio principal, donde vive la cookie de `/connect`; el canje del código, la renovación y `userinfo` van a `/connect/*` del propio subdominio, así que no hay CORS.
- La renovación silenciosa (`prompt=none`) recupera solo un espacio personal existente; si falta, responde `login_required`. La CSP deja enmarcar solo `/connect/authorize` desde los subdominios del issuer.

## El directorio

- `GET /api/directory` (solo `[AllowAnonymous]`, en la lista cerrada de `AccessDeclarationTests`) alimenta la portada y `/empresas`. Pagina con `page`, `pageSize`, `sort` y `search` (`ListDirectoryRequest : PagedRequest`) y devuelve por tarjeta solo `slug`, `name`, `description` y `logoUrl`.
- Lista las mismas organizaciones que resuelven como sitio, leyendo la base sin caché (`DirectoryReader`, `AsNoTracking`, filtro `Public` y RLS): nunca un borrador, aunque la sesión sea de esa organización.
- La búsqueda alcanza solo el nombre de la página, con `ApplySearch` (sin acentos ni mayúsculas; `%` y `_` como texto). El orden es `name` o `-name` con la collation `es-AR` y desempate por Id; el tamaño, 10 por defecto, con los valores de `PagedRequestValidator`. Una página fuera de rango vuelve vacía con el total real; un pedido inválido, 400 `Validation.Failed`.
- `logoUrl` es relativo al dominio principal: `GET /api/directory/{slug}/logo` vuelve a exigir los filtros del listado y responde 404 `PublicSite.PublicPage.NotFound` si la organización no se puede listar o no tiene logo, aun con `If-None-Match`.
- En pantalla, `/empresas` busca por nombre, pagina de a 10 y no tiene selector de tamaño.

## Diseño aprobado

Las [cuatro parejas públicas de V5D](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/3582ec65e3706346c4e6f957da8726956c2d3910/docs/design/estudio/inventario-v5.md#v5d) se aprobaron en diseño el 18/12/2026. La [revisión V5E](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/3582ec65e3706346c4e6f957da8726956c2d3910/docs/design/estudio/revision-v5.md#h06) documenta las correcciones de diseño H06–H08 aprobadas el 18/12/2026. El menú conserva el perfil activo, los documentos comparten un origen de regreso conocido y el directorio mantiene el filtro al paginar. El retorno a resultados desde el sitio y la navegación entre documentos se describen en el [plan de modernización](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/docs/plans/modernizacion-visual/plan-maestro.md#v5-por-tarea-y-acceso). Esta ficha describe el comportamiento actual.

## Carpetas

| Carpeta | Responsabilidad |
|---|---|
| `src/ArquitecturaBaseMultitenant.Domain/PublicSite` | contenido, publicación, logo y errores |
| `src/ArquitecturaBaseMultitenant.Application/Models/PublicSite` | proyecciones públicas, pedido y tarjetas del directorio |
| `src/ArquitecturaBaseMultitenant.Application/Services/PublicSite` | lectura del sitio resuelto y del directorio |
| `src/ArquitecturaBaseMultitenant.Application/Validation/PublicSite` | paginado del directorio |
| `src/ArquitecturaBaseMultitenant.Api/Contracts/PublicSite` | salida HTTP y query del directorio |
| `src/ArquitecturaBaseMultitenant.Api/Controllers/PublicSite` | página y logo del subdominio; directorio y logos |
| `src/ArquitecturaBaseMultitenant.Api/Tenancy` | resolución del host, contexto y filtro `[PublicSite]` |
| `src/ArquitecturaBaseMultitenant.Infrastructure/Identity/OpenIddict` | retornos de ingreso a los subdominios |
| `src/ArquitecturaBaseMultitenant.Infrastructure/Persistence/Readers` | resolución con caché y directorio |
| `src/ArquitecturaBaseMultitenant.Infrastructure/Persistence/Configurations/PublicSite` | esquema `public_site` y clasificación pública |
| `tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/PublicSite` | contrato, logo, estados y directorio |
| `tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Tenancy` | host público, OIDC e independencia del tenant privado |

## Lo verifica

- `PublicSiteTests`: los ocho campos exactos, el logo con ETag y 304, el 404 uniforme, el borrador de un miembro y el token de otra organización en el sitio.
- `DirectoryTests` y `DirectoryQueryCountTests`: estados excluidos, búsqueda, tamaños, orden, logos y una cantidad fija de consultas.
- `SubdomainTests`: una etiqueta sobre el issuer, slugs reservados, estados, una sola resolución por pedido y el ingreso OIDC real desde el subdominio sin crear Personal.
- `SecurityHeadersTests` y `SpaHostingTests`: la CSP, el mismo origen por host y la ausencia de CORS.
- `PublicPagesTests` y `PublicPageModerationTests`: edición, publicación y moderación que alimentan el sitio.
- `AccessDeclarationTests`, `ExplicitRouteInventoryTests`, `ControllerOutputContractTests` y `OpenApiContractTests`: rutas, acceso y contratos; `SearchIndexTests`: el índice de búsqueda del directorio; `CacheArchitectureTests`: la caché permitida de la resolución.

---

*Revisado el 26/12/2026.*
