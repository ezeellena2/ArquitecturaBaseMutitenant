---
title: "Dominios y proxies"
sidebarTitle: "Dominios"
icon: "globe"
description: "El dominio principal, los subdominios y lo que va delante de la Api."
---

La instalación vive en un **dominio principal**, donde están el ingreso, las cuentas, las organizaciones y Plataforma. Cada organización que publica su página tiene además un subdominio, `<slug>.<dominio>`, que sirve solo lo público. El front y la Api comparten el origen en cada host, sin CORS, y delante puede haber un proxy o una CDN. Esta página dice qué tiene que cumplir cada pieza.

## Un dominio, dos entradas

```mermaid
%%{init: {'theme':'base','themeVariables':{'primaryColor':'#FFF7ED','primaryBorderColor':'#EA580C','primaryTextColor':'#7C2D12','lineColor':'#EA580C','edgeLabelBackground':'#FFF7ED','fontSize':'15px'},'flowchart':{'nodeSpacing':24,'rankSpacing':34,'padding':9,'wrappingWidth':150}}}%%
flowchart TD
  A["Alguien abre una dirección"] --> B["Dominio principal"]
  A --> C["Subdominio de una organización"]
  B --> D["Ingreso, cuentas, organizaciones y Plataforma"]
  C --> E["Solo la página pública de esa organización"]
  D --> F["La misma Api y el mismo front"]
  E --> F
```

**Por ejemplo:** en tu PC, `https://localtest.me:5174` es el dominio principal y `https://acme.localtest.me:5174` es la página pública de `acme`. Entrar por el subdominio no da acceso a esa organización: eso sale de la sesión.

## El dominio principal

El dominio principal es el de `Authentication:Issuer` ([Identidad y certificados](/despliegue/identidad-y-certificados)). De ahí salen:

- **la autoridad de los tokens**: el ingreso y la salida siempre navegan al dominio principal;
- **los subdominios públicos**: la Api resuelve un subdominio solo si termina en el host del emisor y usa su mismo puerto;
- **el tablero `/ops/hangfire`**, que responde solo en el host exacto del emisor.

La organización de un pedido privado nunca sale del dominio: sale de la sesión. El subdominio solo elige qué página pública mostrar.

**En local**, el dominio principal es `https://localtest.me:5174`. `localtest.me` y todos sus subdominios resuelven a 127.0.0.1 por DNS público, así que `https://<slug>.localtest.me:5174` funciona sin tocar el archivo de hosts. El certificado de desarrollo de .NET cubre `localhost`, no `localtest.me`: el navegador avisa, salvo que crees y confíes un certificado propio para `localtest.me` y `*.localtest.me`.

## Qué tenés que hacer

1. **DNS:** el dominio y el comodín `*.<dominio>` apuntan al mismo ingreso.
2. **Certificado:** uno que cubra el dominio y `*.<dominio>`. Un subdominio de segundo nivel (`a.b.<dominio>`) nunca se resuelve.
3. **El emisor:** `Authentication:Issuer=https://<dominio>/`, idéntico al `VITE_AUTH_ISSUER` con que se compiló el front. Tiene que ser un nombre DNS: con una IP no se resuelve ningún subdominio.
4. **El proxy conserva `Host`.** La Api no lee `X-Forwarded-Host`: decide el subdominio con el `Host` que le llega. Si el proxy o la CDN cachea, el `Host` va en la clave de caché, porque rutas como `/api/public-site/logo` comparten la misma URL entre subdominios.
5. **El proxy se declara.** La Api toma la IP del cliente y el esquema solo de `X-Forwarded-For` y `X-Forwarded-Proto`, y solo un salto. Los proxies en los que confía se declaran con una de estas opciones:
   - `ForwardedHeaders:KnownProxies`: una lista de IP;
   - `ForwardedHeaders:KnownNetworks`: una lista de redes en CIDR;
   - `ForwardedHeaders:TrustAll=true`: confía en cualquiera. Solo sirve cuando el proxy es el único camino a la Api, y no se combina con las listas.

   ```text
   ForwardedHeaders__KnownNetworks__0=<tu-red-en-CIDR>
   ```

## Los prefijos del backend

La Api atiende estas rutas, y todas las demás son del front:

`/api`, `/account`, `/connect`, `/signin-google`, `/.well-known`, `/webhooks`, `/swagger`, `/openapi`, `/health`, `/alive`, `/ops`, `/mcp`.

La lista está escrita a mano en dos lugares: `BackendPrefixes` de la Api, que hace que esas rutas nunca devuelvan el `index.html`, y el proxy de desarrollo de Vite ([El front](/despliegue/front)). Un prefijo nuevo se suma en los dos y en el test `Backend_prefixes_return_problem_details_instead_of_spa`. Si falta, sus rutas inexistentes devuelven HTML con 200 en lugar de un 404 con ProblemDetails. `/swagger` y `/openapi` solo responden en desarrollo; afuera dan 404.

Fuera de desarrollo la Api agrega HSTS y redirige a HTTPS.

## Qué pasa si falta

- **Sin `ForwardedHeaders`**, la Api confía solo en un proxy local (la lista por defecto de ASP.NET Core). Detrás de un proxy real ve la IP del proxy como la de todos: **todas las personas y organizaciones comparten la misma cuota**. Hoy nada lo frena al arrancar; la guarda que exige proxies declarados fuera de desarrollo es **plan** (tarea B6).
- **`TrustAll` junto con una lista, o una IP o red mal escrita**, frena el arranque con un mensaje que nombra la entrada (`'ForwardedHeaders:KnownNetworks:0' must be a network in CIDR notation.`).
- **Un proxy que cambia el `Host`** deja sin página pública a los subdominios, y **uno que cachea sin el `Host` en la clave** puede servir el logo de una organización en el subdominio de otra.
- **Sin `Authentication:Issuer`**, no se resuelve ningún subdominio.

## Lo planeado

Todo esto es **plan** de la [Etapa 10](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/docs/plans/despliegue/10-despliegue/plan.md), no existe en el código:

- **Cloudflare delante de la Api** (tarea B8), con el origen cerrado a sus IP, un certificado de origen comodín y una clave nueva, `ForwardedHeaders:EdgeNetworks`, para leer la IP real del navegador detrás de Cloudflare y del ingreso de Azure.
- **Turnstile** (tareas B9 y F7), el control contra bots en los pedidos de código, con `Security:Turnstile:SiteKey` y su clave secreta.
- **En Azure Container Apps**, la excepción decidida: `ForwardedHeaders:TrustAll=true`, porque su ingreso es el único camino a la Api y sus IP internas cambian ([Despliegue en Azure](/despliegue/azure)).

## Dónde está en el código

- Los encabezados reenviados: [`ForwardedHeadersExtensions.cs`](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Api/Hosting/ForwardedHeadersExtensions.cs).
- La resolución de subdominios: [`PublicSiteResolutionMiddleware.cs`](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Api/Tenancy/PublicSiteResolutionMiddleware.cs) y [`PublicOrigin.cs`](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Api/RequestContext/PublicOrigin.cs).
- Los prefijos del backend y el SPA: [`SpaExtensions.cs`](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Api/Hosting/SpaExtensions.cs).
- El orden del pipeline: [`Program.cs`](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Api/Program.cs).
- La regla de accesos y tenant: [Aislar organizaciones](/rules/multitenancy).
