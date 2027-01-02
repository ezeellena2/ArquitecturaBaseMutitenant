---
title: "Autenticación y autorización"
sidebarTitle: "Ingreso y permisos"
icon: "shield-check"
description: "Cómo entra una persona con Identity y OpenIddict, y cómo se decide qué puede hacer."
---

## 13. Autenticación: Identity + OpenIddict

**Cómo se consigue y se renueva una sesión:**

```mermaid
%%{init: {'theme':'base','themeVariables':{'primaryColor':'#EEF2FF','primaryBorderColor':'#4F46E5','primaryTextColor':'#312E81','lineColor':'#4F46E5','edgeLabelBackground':'#EEF2FF','fontSize':'15px'},'flowchart':{'nodeSpacing':24,'rankSpacing':34,'padding':9,'wrappingWidth':150}}}%%
flowchart TD
  A["La aplicación manda el navegador a autorizar"] -->|"Sin sesión abierta"| B["La persona entra con su código o Google"]
  A -->|"Con sesión abierta"| C["La aplicación canjea un código por sus tokens"]
  B --> C
  C --> D["Usa un token de acceso de corta duración"]
  D -->|"Vence, y la API responde 401"| E["Lo renueva y recibe tokens nuevos"]
  E -->|"Sale bien"| D
  E -->|"Falla"| F["Se le pide ingresar de nuevo"]
```

- OpenIddict 7 corre como **servidor en la misma Api**:
  - Authorization Code + PKCE (obligatorio) + refresh tokens. Sin client credentials.
  - Endpoints `connect/authorize|token|logout|userinfo|revoke|introspect` (`AuthServerDefaults`).
  - Scopes `openid profile email offline_access api`.
- **Un solo cliente público, `web`**, para el SPA. El área la decide el claim `access`: `consumer` → espacio personal y páginas públicas; `business` → la organización; `platform` → el backoffice. `SubdomainApplicationManager<TApplication>`, registrado como genérico abierto de OpenIddict, conserva las URI fijas y delega a `SubdomainRedirectUriValidator` únicamente los retornos dinámicos de `web`: `/auth/callback`, `/silent-renew.html` y `/` para la salida. Exige una etiqueta válida sobre el host, esquema y puerto del issuer, sin userinfo, query ni fragmento, con publicación activa y no bloqueada; también amplía la búsqueda de cliente para salir sin `client_id`. No guarda comodines ni desactiva validaciones del protocolo.
- **El issuer es fijo** (el dominio principal). Desde un subdominio, `authorize` y `logout` son navegaciones al dominio principal, donde vive la cookie de `/connect`; el canje del código, la renovación y `userinfo` van a `/connect/*` del propio origen del subdominio (multitenancy.md §5).
- **Recuperación silenciosa en un subdominio:** `ConnectController` usa `GetActiveUserAsync` para `consumer` con `prompt=none`; una cuenta sin espacio personal recibe `login_required` sin crearlo. El ingreso interactivo conserva el alta, y Business mantiene `SelectAccessAsync` para recordar la organización al cambiar de perfil en silencio. La CSP amplía sólo `frame-ancestors` de `/connect/authorize` y `frame-src` del HTML de un subdominio con el esquema y puerto del issuer; las demás directivas y respuestas no cambian.
- Duraciones configurables en `Authentication:Lifetimes` (`SessionLifetimeOptions`); por defecto, código 5 min, access token 15 min, refresh 30 días con rotación y cookie del navegador 30 días. `EnableTokenEntryValidation` permite la revocación inmediata.
- **Claims** (`OpenIdPrincipalFactory`): `sub`, `name`, `email`, `access` (`consumer` | `business` | `platform`) y el tenant del acceso activo: `tenant_id` y `tenant_kind` (`personal` | `business`). Una organización cuyos datos ya se mudaron alguna vez (E10-H) suma `tenant_revision` ([sesiones](/features/identidad#sesiones)). Estos cuatro últimos viajan tanto en el access token como en el id token firmado: el SPA lee este último para elegir la ruta del acceso activo. **Ni los permisos ni los roles viajan en el token**: se consultan en vivo, con caché.
- Cookies de Identity solo para `/account` y `/connect` (HttpOnly, Secure, SameSite Lax). La Api usa bearer. Una política única (`CookiePolicyExtensions`) deja toda cookie de la Api Secure, HttpOnly, SameSite Lax como mínimo y sin `Domain`: ninguna se amplía a los subdominios. La de correlación de Google es Lax, porque Google vuelve con un GET de navegación a `/signin-google`.
- La cookie de cada ingreso lleva un identificador aleatorio de sesión de navegador. Cada autorización OpenIddict conserva ese identificador; al salir se revocan todas las autorizaciones y refresh tokens de esa sesión, incluidos los accesos anteriores, sin cerrar las sesiones de otros dispositivos. La renovación conserva el identificador de autorización.
- La autorización conserva también `access` y, si corresponde, `tenant_id`, para que `TokenRevoker` pueda revocar un acceso o una organización. `RevokeTenantAsync` consulta las autorizaciones de la organización con búsqueda indexada (`IX_OpenIddictAuthorizations_TenantId`), sin recorrer las de otras organizaciones.
- Si la renovación del token falla, el SPA inicia una autorización con `prompt=login`: `ConnectController` presenta el formulario aunque la cookie de Identity siga viva y quita ese prompt del `returnUrl` interno. Tras verificar el código, el authorize reanudado usa la cookie nueva sin volver al formulario.
- En cada request autenticado, `TenantResolutionMiddleware` verifica (con caché de 60 s, invalidado al cambiar de estado) que la identidad, la membresía y el tenant del acceso activo estén activos. Suspender una organización revoca los tokens emitidos para ella; suspender una identidad, todos los suyos, en los dos accesos.

Los recorridos de ingreso, Google, métodos, invitaciones, enlaces y recuperación están en [Identidad](/features/identidad); el modelo de [una cuenta con dos accesos](/architecture/multitenancy#3-una-cuenta-dos-accesos) explica la elección del perfil. Los [operadores](/features/plataforma) usan cuentas exclusivas de Plataforma. La cookie pública permite iniciar OIDC; no sustituye bearer para las rutas privadas. Un cambio de acceso emite tokens nuevos, y el cliente limpia sus consultas antes de montar el contexto nuevo.

## 14. Autorización

[Permisos](/rules/permisos) define los cuatro catálogos, la autorización por acceso y empresa y sus policies. [Roles](/features/roles) explica los alcances de organización y empresa. [Plataforma](/features/plataforma) define los permisos individuales de operadores. Los tokens identifican el acceso y los permisos se consultan en vivo. `ResourceNotFoundResultHandler` devuelve 404 cuando la autorización indica que la empresa queda fuera de la organización activa. Cada requisito lee una sola vez cada proyección de permisos.

**La campana** ([Identidad](/features/identidad#la-campana)): `GET /api/notifications` y marcar leído, en los tres accesos. Los avisos no se guardan: cada área, y cada módulo en su registro, aporta una fuente `INotificationSource` (sufijo `NotificationSource`) que lee con el alcance de quien mira; `NotificationService` las junta de a una, deja afuera la que falla y guarda solo qué abrió cada cuenta (`identity.NotificationReads`, global; se borra con la cuenta y a los 90 días).
