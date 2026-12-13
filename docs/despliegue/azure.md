# Despliegue en Azure (plan)

> **Toda esta página es plan.** Hoy no hay imagen de contenedor, Dockerfile, infraestructura como código, scripts de despliegue ni workflow que publique: los únicos workflows son el CI, los bots y la web de la documentación. Lo que sigue es lo decidido y lo planeado en la [Etapa 10](../plans/2026-10-16-etapa-10-despliegue.md) y sus dos partes, [Arranque, varias copias y nube portable](../plans/2026-10-16-etapa-10-arranque-y-copias.md) y [Borde y bots](../plans/2026-10-16-etapa-10-borde-y-bots.md). Cada paso nombra su tarea.

El objetivo es una sola imagen con la Api y el front en Azure Container Apps, con Cloudflare delante. El código no usa nada propio de Azure: mudarse a otra nube es escribir otros scripts y un adaptador de archivos.

## Lo decidido

| Pieza | Decisión |
|---|---|
| Cómputo | Azure Container Apps, consumo, con una copia mínima siempre activa. La región se confirma con la cotización. |
| Base | Azure Database for PostgreSQL Flexible Server 18, B1ms con 32 GB y backup automático. Antes, probar ICU `es-AR`. |
| Caché | Redis en una Container App interna del mismo entorno, sin puerto en Internet, con contraseña, `noeviction` y sin TLS. |
| Archivos | Azure Blob Hot LRS, privado. |
| Dominio | Propio, con DNS en Cloudflare y el proxy prendido; certificado comodín en el origen. |
| Correo | El SMTP de Gmail, hasta lanzar un producto. |
| WhatsApp | Prendido en producción, con una app de Meta y un número propios. |

Costo estimado: unos 45 a 110 USD por mes, a confirmar con la cotización.

## Los pasos planeados

1. **Probar la base antes de comprar nada más** (I1): un servidor de descarte, crear la base con `LOCALE_PROVIDER icu ICU_LOCALE 'es-AR'` y correr la validación de roles. Si falla, se frena y se decide.
2. **Crear la infraestructura con un script que se puede volver a correr** (`scripts/deploy/proveer`, tarea B4). Genera adentro de Azure las contraseñas, la clave HMAC y los PFX como secretos, sin regenerar nunca un PFX. GitHub no guarda secretos.
3. **Preparar PostgreSQL** (tarea B7): los roles `mt_owner` y `mt_app`, la base con ICU `es-AR`, y las extensiones `unaccent`, `pg_trgm` y `btree_gist` permitidas en `azure.extensions` antes de la primera migración ([Base de datos](base-de-datos.md)).
4. **Armar la imagen** (tarea B4) con `dotnet publish /t:PublishContainer`, sin Dockerfile, sobre la imagen `aspnet` completa (trae ICU). Antes se compila el front con `VITE_AUTH_ISSUER` de producción y se copia a `wwwroot` ([El front](front.md)), y se genera el código de Wolverine con `codegen write`, que pide sumar `RunJasperFxCommands` a la Api (tarea B11).
5. **Migrar antes de cada revisión** (tarea B11): un comando de la misma imagen corre como `mt_owner`, con su conexión en `Migrations__ConnectionString`, aplica las migraciones de EF y después crea el esquema de Hangfire. La Api corre solo como `mt_app` y nunca migra.
6. **Desplegar** (tarea B4) con `.github/workflows/deploy.yml` y `scripts/deploy/desplegar`: acceso a Azure por OIDC sin claves permanentes; el mismo artefacto verificado se promueve por digest, sin recompilar; el despliegue corta si faltan las tres pruebas (arranque y vida en `/alive`, disponibilidad en `/health`) y da 45 segundos de gracia al apagar.
7. **Cargar los secretos** de cada página: conexiones, emisor, certificados, correo y WhatsApp ([Secretos](secretos.md)). Dos excepciones propias de Container Apps: `ForwardedHeaders:TrustAll=true` y `Cache:AllowInsecureInternalConnection=true` ([Dominios y proxies](dominios-y-proxies.md), [Redis y caché](redis-y-cache.md)).
8. **Poner Cloudflare delante** (tareas B8, B9 y B10): el origen cerrado a sus IP, `ForwardedHeaders:EdgeNetworks` para la IP real, Turnstile en los pedidos de código y las alertas de seguridad.
9. **WhatsApp de producción**: la app de Meta de la plataforma, el número real, las 16 plantillas aprobadas y el alta embebida en el dominio principal ([WhatsApp y Meta](whatsapp-y-meta.md)).
10. **Probar de punta a punta** (I1), incluidos backup, restauración y volver a la imagen anterior.

## Qué frena hoy un despliegue fuera de desarrollo

Aunque se armara la imagen a mano, hoy:

- **Una base nueva no arranca.** Fuera de Development la Api no aplica migraciones ni crea el esquema de Hangfire: solo valida los roles y los esquemas (entre ellos `hangfire` y `messaging`), y en una base nueva no están. Falta el migrador (tarea B11).
- **Wolverine espera código generado.** `appsettings.json` trae `Queues:TypeLoadMode=Static`, y nadie lo genera. Mientras no esté la tarea B11 hay que fijar `Queues__TypeLoadMode=Dynamic`; no está comprobado en qué momento falla sin hacerlo.
- **Los archivos quedan en el disco de la copia** ([Archivos](archivos.md)), hasta el adaptador de Blob (tarea B3).
- **Nada exige declarar el proxy**, y sin eso todas las personas comparten una cuota (tarea B6).
- **Los certificados no se pueden rotar** hasta las listas `Previous` (tarea B4).

## Dónde está en el código

- El plan y sus tareas: [Etapa 10](../plans/2026-10-16-etapa-10-despliegue.md).
- Lo que ya existe y sirve al despliegue: [`Program.cs`](../../src/ArquitecturaBaseMultitenant.Api/Program.cs) (validación de roles al arrancar, salud, SPA), [`RuntimeRoleValidator.cs`](../../src/ArquitecturaBaseMultitenant.Infrastructure/Persistence/Rls/RuntimeRoleValidator.cs), [`QueuesRegistration.cs`](../../src/ArquitecturaBaseMultitenant.Infrastructure/Queues/QueuesRegistration.cs) y el CI en [`.github/workflows/ci.yml`](../../.github/workflows/ci.yml).
- Dos versiones conviven en cada despliegue: [ADR 0060](../decisions/0060-dos-versiones-conviven.md).
