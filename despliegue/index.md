---
title: "¿Qué necesitás levantar o configurar?"
sidebarTitle: "Guía de despliegue"
icon: "compass"
description: "Correr el sistema en tu máquina, configurarlo y publicarlo. Cada página separa lo que ya anda de lo que falta."
---

<CardGroup cols={2}>
  <Card title="Arrancar" icon="play" href="/despliegue/levantar-en-local">
    Levantá todo en tu máquina y entendé por qué algo no arranca.
  </Card>
  <Card title="Configurar" icon="sliders-horizontal" href="/despliegue/secretos">
    Los secretos, lo que se cambia en pantalla y la lista de todas las claves.
  </Card>
  <Card title="Servicios" icon="plug" href="/despliegue/base-de-datos">
    La base, los mensajes, la caché, el correo, WhatsApp, la IA y los archivos: qué pide cada uno.
  </Card>
  <Card title="Publicar" icon="rocket" href="/despliegue/dominios-y-proxies">
    Los dominios, el front y el plan para Azure.
  </Card>
  <Card title="Operar" icon="activity" href="/despliegue/salud-y-ops">
    Saber si está sano, cuidar las plantillas y atender pedidos de datos.
  </Card>
</CardGroup>

Esta sección junta todo lo que hace falta para configurar, levantar y desplegar el proyecto. Hoy el sistema corre completo **en local**, orquestado por Aspire, y tiene **integración continua** en GitHub Actions. El despliegue a producción está **planeado** y todavía no existe: no hay imagen, ni infraestructura como código, ni un flujo que publique. Cada página separa lo que ya está en el código de lo que es plan, y nombra la tarea del plan que lo trae ([Etapa 10](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/docs/plans/despliegue/10-despliegue/plan.md)).

## Qué hay hoy y qué falta

| Pieza | Estado | Evidencia |
|---|---|---|
| AppHost de Aspire con PostgreSQL, Redis, [RabbitMQ](/despliegue/base-de-datos#arranque-de-la-cola-de-archivos-en-aspire), Api, front y túnel | existe, solo para desarrollo y la prueba E2E aislada | [`AppHost.cs`](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.AppHost/AppHost.cs) |
| Preparación de la base al arrancar (roles, base ICU, migraciones, Hangfire, datos de referencia) | existe, solo en Development | [`Program.cs`](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Api/Program.cs), [`DatabaseBootstrapExtensions.cs`](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Infrastructure/Persistence/DatabaseBootstrapExtensions.cs) |
| Control del rol de la base al arrancar fuera de Development | existe | [`RuntimeRoleValidator.cs`](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Infrastructure/Persistence/Rls/RuntimeRoleValidator.cs) |
| Validación de la configuración al arrancar | existe | [Qué frena el arranque](/despliegue/arranque) |
| `/alive`, `/health`, tablero `/ops/hangfire`, apagado de 30 s, logs JSON, OTLP opcional | existe | [Salud y operación](/despliegue/salud-y-ops) |
| La Api sirve el front desde `wwwroot` con fallback | existe el código; nadie llena `wwwroot` | [`SpaExtensions.cs`](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Api/Hosting/SpaExtensions.cs) |
| CI del back y del front (formato, build, contratos, tests, integración) | existe | [`.github/workflows/ci.yml`](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/.github/workflows/ci.yml) |
| Imagen con `PublishContainer`, `deploy.yml`, `scripts/deploy` | planeado (B4) | no hay ningún archivo en el repo |
| Comando migrador y `Migrations:ConnectionString` | planeado (B11) | [arranque y copias §2.1](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/docs/plans/despliegue/10-arranque-y-copias/plan.md) |
| Entrega de mensajes | requiere broker y rutas activas | [RabbitMQ](/architecture/rabbitmq) |
| Archivos en Azure Blob | planeado (B3) | hoy solo `LocalFileStore` |
| Guarda que exige proxies conocidos fuera de Development | planeado (B6) | [`ForwardedHeadersExtensions.cs`](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Api/Hosting/ForwardedHeadersExtensions.cs) no la tiene |
| Rotación de certificados con listas `Previous` | planeado (B4) | el código lee un solo certificado por uso |
| Cloudflare delante de la Api y Turnstile | planeado (B8, B9) | [borde y bots](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/docs/plans/despliegue/10-borde-y-bots/plan.md) |
| Infraestructura en Azure | decidida, sin crear | [Despliegue en Azure](/despliegue/azure) |

## Lo que frena producción hoy

Si mañana alguien quisiera levantar la Api con `ASPNETCORE_ENVIRONMENT=Production`, se encontraría con esto, en este orden:

1. **Nadie migra la base.** Fuera de Development la Api no aplica migraciones ni crea el esquema `hangfire`; solo controla el rol. Sobre una base nueva, `RuntimeRoleValidator` corta el arranque porque falta ese esquema. Lo resuelve el migrador planeado (B11). Ver [Base de datos](/despliegue/base-de-datos).
2. **Preparar RabbitMQ.** Aplicá las migraciones y validá permisos, rutas y consumidores antes de habilitar productores. Ver [Base de datos](/despliegue/base-de-datos).
3. **Los archivos van al disco de la copia.** El único almacén es `LocalFileStore`, en `<ContentRoot>/.local/private-files`: en un contenedor se pierde y no se comparte entre copias (B3). Ver [Archivos](/despliegue/archivos).
4. **El front se compila con el issuer de desarrollo** si nadie fija `VITE_AUTH_ISSUER`. Ver [El front](/despliegue/front).
5. **`Authentication:Issuer` no se valida al arrancar.** Sin él, OpenIddict deduce el issuer del pedido y los subdominios públicos no se resuelven. Ver [Identidad y certificados](/despliegue/identidad-y-certificados).

## Dependencias con fallas conocidas

Una dependencia con una falla de seguridad conocida frena el CI:

| Dónde | Qué la frena | Desde qué gravedad |
|---|---|---|
| NuGet, directas y transitivas | NuGetAudit: `dotnet restore` falla con NU1901 a NU1904, porque las advertencias son errores | baja |
| npm del front y de `scripts/datos-de-referencia` | `npm audit --audit-level=high` en el `ci.yml` de cada repo | alta |

`dotnet list package --vulnerable` sirve para mirar, no para frenar: sale con 0 aunque encuentre fallas. El CI corre solo con un push o un PR, así que una falla publicada sin movimiento en el repo aparece recién en la corrida siguiente.

**Cuando frena:**

1. Subí el paquete a la versión corregida. En NuGet, una transitiva se fija en «Transitivas fijadas por seguridad» de [`Directory.Packages.props`](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/Directory.Packages.props); en npm, con `overrides` en `package.json`.
2. Si todavía no hay versión corregida, en NuGet callá ese aviso y solo ese, con su motivo y la fecha en un comentario: `<NuGetAuditSuppress Include="https://github.com/advisories/GHSA-…" />`. npm no tiene algo así.
3. Nunca apagues NuGetAudit, ni subas su nivel, ni saques NU190x de los errores. Lo controla `BuildConfigurationTests`.

## Cómo leer estas páginas

Cada clave se escribe con dos puntos, como en `appsettings.json` (`Cache:AllowInsecureInternalConnection`). En una variable de entorno los dos puntos pasan a ser `__` (`Cache__AllowInsecureInternalConnection`) y los elementos de una lista llevan su índice (`__0`, `__1`). La [Todas las claves](/despliegue/referencia) muestra las dos formas. Ninguna página tiene valores de secretos: donde hace falta uno, dice `<tu-valor>`.
