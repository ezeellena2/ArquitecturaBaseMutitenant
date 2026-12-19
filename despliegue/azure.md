---
title: "Despliegue en Azure (plan)"
---

> **Toda esta página es plan.** Hoy no hay imagen de contenedor, Dockerfile, infraestructura como código, scripts de despliegue ni workflow que publique: los únicos workflows son el CI, los bots y la web de la documentación. Lo que sigue es lo decidido y lo planeado en la [Etapa 10](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/docs/plans/2026-10-16-etapa-10-despliegue.md) y sus dos partes, [Arranque, varias copias y nube portable](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/docs/plans/2026-10-16-etapa-10-arranque-y-copias.md) y [Borde y bots](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/docs/plans/2026-10-16-etapa-10-borde-y-bots.md). Cada paso nombra su tarea.

El objetivo es una sola imagen con la Api y el front en Azure Container Apps, con Cloudflare delante. El código no usa nada propio de Azure: mudarse a otra nube es escribir otros scripts y un adaptador de archivos.

## Lo decidido

| Pieza | Decisión |
|---|---|
| Cómputo | Azure Container Apps, consumo, con una copia mínima siempre activa. La región (Brazil South por cercanía o East US 2 por precio) se confirma con la cotización y con que la región ofrezca PostgreSQL B1ms en la suscripción. |
| Base | Azure Database for PostgreSQL Flexible Server 18, B1ms con 32 GB y backup automático. Antes, probar ICU `es-AR`. |
| Caché | Redis en una Container App interna del mismo entorno, sin puerto en Internet, con contraseña, `noeviction` y sin TLS. |
| Archivos | Azure Blob Hot LRS, privado. |
| Dominio | Propio, con DNS en Cloudflare y el proxy prendido; certificado comodín en el origen. |
| Correo | El SMTP de Gmail, hasta lanzar un producto. |
| WhatsApp | Prendido en producción, con una app de Meta y un número propios. |
| Repos | Públicos: `main` protegida (PR aprobado y CI en verde) y producción pide aprobación en el environment de GitHub. |

Costo estimado: unos 45 a 110 USD por mes, a confirmar con la cotización.

## Los pasos planeados

1. **Probar la base antes de comprar nada más** (I1): un servidor de descarte, crear la base con `LOCALE_PROVIDER icu ICU_LOCALE 'es-AR'` y correr la validación de roles. Si falla, se frena y se decide.
2. **Crear la infraestructura con un script que se puede volver a correr** (`scripts/deploy/proveer`, tarea B4). Genera adentro de Azure las contraseñas, la clave HMAC y los PFX como secretos, sin regenerar nunca un PFX. GitHub no guarda secretos.
3. **Preparar PostgreSQL** (tarea B7): los roles `mt_owner` y `mt_app`, la base con ICU `es-AR`, y las extensiones `unaccent`, `pg_trgm` y `btree_gist` permitidas en `azure.extensions` antes de la primera migración ([Base de datos](/despliegue/base-de-datos)).
4. **Armar la imagen** (tarea B4) con `dotnet publish /t:PublishContainer`, sin Dockerfile, sobre la imagen `aspnet` completa (trae ICU). Antes se compila el front con `VITE_AUTH_ISSUER` de producción y se copia a `wwwroot` ([El front](/despliegue/front)).
5. **Migrar antes de cada revisión** (tarea B11): un comando de la misma imagen corre como `mt_owner`, con su conexión en `Migrations__ConnectionString`, aplica las migraciones de EF y después crea el esquema de Hangfire. La Api corre solo como `mt_app` y nunca migra.
6. **Desplegar** (tarea B4) con `.github/workflows/deploy.yml` y `scripts/deploy/desplegar`: acceso a Azure por OIDC sin claves permanentes; el mismo artefacto verificado se promueve por digest, sin recompilar; el despliegue corta si faltan las tres pruebas (arranque y vida en `/alive`, disponibilidad en `/health`) y da 45 segundos de gracia al apagar.
7. **Cargar los secretos** de cada página: conexiones, emisor, certificados, correo y WhatsApp ([Secretos](/despliegue/secretos)). Dos excepciones propias de Container Apps: `ForwardedHeaders:TrustAll=true` y `Cache:AllowInsecureInternalConnection=true` ([Dominios y proxies](/despliegue/dominios-y-proxies), [Redis y caché](/despliegue/redis-y-cache)).
8. **Poner Cloudflare delante** (tareas B8, B9 y B10): el origen cerrado a sus IP, `ForwardedHeaders:EdgeNetworks` para la IP real, Turnstile en los pedidos de código y las alertas de seguridad.
9. **WhatsApp de producción**: la app de Meta de la plataforma, el número real, las 16 plantillas aprobadas y el alta embebida en el dominio principal ([WhatsApp y Meta](/despliegue/whatsapp-y-meta)).
10. **Probar de punta a punta** (I1), incluidos backup, restauración y volver a la imagen anterior: `/alive` y `/health`, el ingreso del operador con TOTP, Google, una persona y una organización, un subdominio publicado y uno sin publicar, un correo recibido y un archivo privado subido y bajado. Se promueve el mismo digest que pasó la prueba, sin recompilar. Volver a la imagen anterior solo se puede con un esquema compatible: las migraciones no se revierten solas ([ADR 0060](/decisions/0060-dos-versiones-conviven)).

## El borde: Cloudflare

Plan de las tareas B8 a B10 ([borde y bots](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/docs/plans/2026-10-16-etapa-10-borde-y-bots.md)), en el plan gratis:

- **DNS:** el dominio y `*` con el proxy prendido. Universal SSL cubre el dominio y el primer nivel de subdominios, donde viven las organizaciones.
- **TLS:** modo Full (strict) y «Always Use HTTPS». En el origen, un certificado de Cloudflare Origin CA subido a Container Apps: dura hasta 15 años, y el certificado administrado de Container Apps no cubre `*.dominio`.
- **Origen cerrado:** el ingreso de Container Apps acepta solo los rangos IPv4 publicados de Cloudflare; si no, se lo saltea pegándole a `*.azurecontainerapps.io`. Lo carga `scripts/deploy`, que avisa si la lista publicada cambió.
- **IP real:** una clave nueva, `ForwardedHeaders:EdgeNetworks`, con los mismos rangos, para que las cuotas cuenten la IP del navegador y no la de Cloudflare.
- **Seguridad:** el WAF administrado y «Block AI bots» prendidos; «Bot Fight Mode» apagado, porque no admite excepciones y frenaría el webhook de Meta y los clientes de `POST /mcp`. Ninguna regla de desafío sobre `/api`, `/connect`, `/signin-google`, `/webhooks` ni `/mcp`. Un límite en el borde: más de 30 `POST` a `/api/auth/*` en 10 segundos desde una IP la bloquea 10 segundos.
- **Caché:** la de siempre, que incluye el `Host` en la clave; ninguna regla «Cache Everything», porque el logo público y el HTML cambian según el subdominio.
- **Turnstile:** un widget «managed» para el dominio y el comodín, con `Security:Turnstile:SiteKey` y la secreta en `Security__Turnstile__SecretKey`.
- **Antes de abrir:** la política de privacidad nombra a Cloudflare como proveedor.

## WhatsApp en producción

Plan de la decisión P8: la app de Meta de desarrollo queda para desarrollo, y producción usa una app nueva del portafolio de la plataforma, porque una app tiene una sola URL de webhook y Meta firma cada aviso con su secreto. El aviso de un alta terminada (`account_update`) y el estado de las plantillas van siempre a la URL de la app, aunque haya un webhook propio por cuenta o por número.

- **La app de producción:** el webhook en el dominio principal con los campos y el `VerifyToken` de [WhatsApp y Meta](/despliegue/whatsapp-y-meta); Facebook Login for Business con los seis interruptores, el dominio principal exacto en los dominios permitidos y una configuración del alta embebida v4 con un acceso que no vence.
- **El número de la plataforma:** real, con código de área, que reciba SMS o llamadas y no esté en WhatsApp; con PIN de 6 dígitos, nombre visible y medio de pago en su cuenta. Antes de abrir, las 16 plantillas del sistema creadas y aprobadas en esa cuenta.
- **Los límites de Meta:** hasta verificar la empresa, 10 organizaciones nuevas cada 7 días, 250 destinatarios por día fuera de la ventana de 24 horas y 2 números; con la verificación y App Review, 200 organizaciones por semana, 2.000 destinatarios y 20 números. App Review pide acceso avanzado a `whatsapp_business_messaging` y `whatsapp_business_management`, con dos videos: un mensaje enviado y recibido, y la creación de una plantilla.
- **Los secretos** van por nombre en el gestor del ambiente, con los valores de la app y de la cuenta de producción.

## La restauración

El plan suma un interruptor único, `BackgroundExecution:Enabled` (tarea B6), que apaga Hangfire y los consumidores de RabbitMQ para levantar una copia sobre una base restaurada. Hoy hay solo los interruptores de cada trabajo ([Base de datos](/despliegue/base-de-datos#backup-y-restauración)), y los trabajos programados no tienen. La recuperación de una sola organización y los traslados son del plan de [almacenamiento híbrido](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/docs/plans/2026-12-12-etapa-10-almacenamiento-hibrido.md).

## Al lanzar un producto

Lo que tiene que hacer cada producto que salga de esta plantilla antes de abrir al público:

1. **Países:** la plantilla trae solo Argentina en [`habilitados.json`](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/scripts/datos-de-referencia/habilitados.json). Se habilitan los del producto con el generador de datos de referencia y sus tests, y después los que reciben códigos por WhatsApp, en `/plataforma/whatsapp`: habilitar un país no lo habilita para WhatsApp.
2. **Tech Provider propio en Meta:** cada producto con su marca tramita su app, la verificación de su empresa y App Review; la app de desarrollo de la plantilla no sirve. Se registran solo el `AppId`, el `config_id` y los identificadores públicos; el `AppSecret` y los tokens van al gestor de secretos.
3. **Invitación por WhatsApp en español:** Meta la clasifica Marketing; se presupuesta así, sin cambiar el catálogo de plantillas para forzar otra categoría.
4. **Acceso del alta embebida:** con acceso que no vence, se comprueba igual que siga válido; con acceso de 60 días, se renueva antes con responsable y fecha anotados fuera de los secretos.
5. **Correo:** un producto real deja el Gmail compartido y pasa a un servicio transaccional con su dominio verificado (SPF, DKIM y DMARC). Es solo configuración ([Correo](/despliegue/correo)).
6. **Antivirus del almacenamiento:** antes de recibir archivos de clientes reales, activar el análisis de malware y decidir qué pasa con un archivo marcado ([Archivos](/despliegue/archivos)).

## Mudarse de proveedor

El código no usa nada propio de Azure: PostgreSQL, Redis, SMTP y OTLP son estándar. Lo propio de Azure queda en `scripts/deploy` y en dos excepciones de configuración: `ForwardedHeaders:TrustAll` (en otro host vuelve a `KnownNetworks`) y `Cache:AllowInsecureInternalConnection` (con un Redis administrado con TLS se apaga).

- **En AWS:** Container Apps → ECS Fargate con ALB; PostgreSQL Flexible → RDS PostgreSQL; Blob → S3, un adaptador nuevo que pasa la misma suite de los puertos; Redis → ElastiCache con TLS; secretos → Secrets Manager; OIDC de GitHub → un rol de IAM. Sin comprobar: PostgreSQL 18 con ICU `es-AR` en RDS, y si RDS Proxy convive con el `set_config` de sesión del tenant.
- **Los datos:** la base nueva con ICU `es-AR` y las tres extensiones, `pg_dump` y restauración como `mt_owner`, los archivos copiados con `rclone`, los mismos PFX (el anillo de Data Protection viaja con la base) y el cambio de DNS en Cloudflare.

## Qué frena hoy un despliegue fuera de desarrollo

Aunque se armara la imagen a mano, hoy:

- **Una base nueva no arranca.** Fuera de Development la Api no aplica migraciones ni crea el esquema de Hangfire: solo valida los roles y los esquemas (entre ellos `hangfire` y `messaging`), y en una base nueva no están. Falta el migrador (tarea B11).
- **RabbitMQ.** Antes de habilitar tráfico verificá el origen, los permisos del broker y las rutas de [mensajería](/despliegue/base-de-datos).
- **Los archivos quedan en el disco de la copia** ([Archivos](/despliegue/archivos)), hasta el adaptador de Blob (tarea B3).
- **Nada exige declarar el proxy**, y sin eso todas las personas comparten una cuota (tarea B6).
- **Los certificados no se pueden rotar** hasta las listas `Previous` (tarea B4).

## Dónde está en el código

- El plan y sus tareas: [Etapa 10](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/docs/plans/2026-10-16-etapa-10-despliegue.md).
- Lo que ya existe y sirve al despliegue: [`Program.cs`](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Api/Program.cs) (validación de roles al arrancar, salud, SPA), [`RuntimeRoleValidator.cs`](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Infrastructure/Persistence/Rls/RuntimeRoleValidator.cs), [`QueuesRegistration.cs`](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Infrastructure/Queues/QueuesRegistration.cs) y el CI en [`.github/workflows/ci.yml`](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/.github/workflows/ci.yml).
- Dos versiones conviven en cada despliegue: [ADR 0060](/decisions/0060-dos-versiones-conviven).
