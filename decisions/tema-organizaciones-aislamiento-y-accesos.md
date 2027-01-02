---
title: "Organizaciones, aislamiento y accesos"
sidebarTitle: "Todas las de este tema"
icon: "list"
description: "Una base compartida donde cada organización ve solo lo suyo."
---

- **0008** (enmendada). Una base compartida: cada dato privado lleva `TenantId`, el filtro de EF `"Tenant"` y RLS forzado en el esquema `tenant`. La [0081](/decisions/0081-almacenamiento-hibrido) suma bases dedicadas optativas, todavía sin programar.
- **0010**. Dos roles de base de datos: `mt_owner` para las migraciones y `mt_app`, sin privilegios, para la app. Se validan al arrancar.
- **0011** (enmendada). Las cuentas (`identity.AspNetUsers`) son globales, sin RLS. Los listados de negocio parten de `tenant.Members`, y la búsqueda global vive solo en `Infrastructure/Identity`. Excepciones: «Cuentas» de Plataforma y el nombre de quien actuó en la auditoría.
- **0012**. Las empresas viven dentro de la organización; `companyId` va en la URL, nunca en el token. Los roles valen en la organización o en sus empresas (los alcances, en la 0034).
- **0013** (enmendada). Un solo cliente OIDC, `web`, para las personas: el claim `access` (`consumer`, `business` o `platform`) decide el área, y los permisos no viajan en el token. Las integraciones usan credenciales por organización ([0074](/decisions/0074-ia-integral-reportes-y-mcp)).
- **0021** (enmendada). Cada ruta declara quién entra: `[Access(...)]` o `[PublicSite]`; las anónimas del dominio principal, solo `[AllowAnonymous]`, en la lista de `AccessDeclarationTests`. La persona no tiene roles: tiene los permisos `personal.*`. La organización sale del claim, nunca del cuerpo.
- **0031**. Cada organización publicada tiene su página en un subdominio, con un solo SPA. El subdominio resuelve solo datos públicos; las redirecciones se validan contra los publicados. SPA y Api en el mismo origen, sin CORS; el dominio propio, más adelante.
- **0032**. Tres clases de datos, cada una con su interfaz, filtro y política RLS: privado (`tenant`), público (`public_site`) y compartido entre persona y empresa (`engagement`). La plantilla trae solo la mecánica.
- **0034** (enmendada). Empresas planas, sin matriz ni herencia. Roles con tres alcances: toda la organización, cada empresa o una empresa puntual; en pantalla se elige toda la organización o una empresa. Permisos finos: ver, invitar, administrar y asignar por separado.
