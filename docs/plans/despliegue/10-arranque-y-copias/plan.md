# Etapa 10 · Arranque, varias copias y nube portable (plan, parte)

_Fecha de origen · 2026-10-16_

**Estado:** pendiente · es parte del [plan de la E10](../10-despliegue/plan.md), igual que [Borde y bots](../10-borde-y-bots/plan.md). Sale de la revisión del plan contra el código del 2026-12-12, pedida por el usuario: seis revisores en solo lectura (plan contra código, Azure, módulos, varias copias, otra nube y pendientes), con los hallazgos fuertes comprobados contra el código. Quien programe B3, B4, B6, B7, B11, B12 o la I1 lee los tres archivos.

## 1. Lo que ya está hecho (no se vuelve a programar)

| Pieza | Dónde está | Qué le queda |
|---|---|---|
| Apagado en 30 s | `Api/appsettings.json` (`HostOptions:ShutdownTimeout`), validado por `OutboxOptionsValidator` | `terminationGracePeriodSeconds: 45` en ACA (B4) |
| `/health` barata | `ServiceDefaults/Extensions.cs`: 2 s de caché y tope de 5 s | nada |
| Orden por destinatario del outbox | `Infrastructure/Messaging/OutboxDispatchStore.cs` (`OrderingKey` con `NOT EXISTS`) | solo su test de dos hosts (B6) |
| Retiro de `PeriodicWorker` y `JsonException` de `SharedCache` como miss | KAN-398 y KAN-470 | nada |
| Topes de conexiones por pool | `Database:Pools` en `appsettings.json`, `DatabaseConnections.cs` | ajustarlos a la cuenta de §3.3 (B7) |
| `lock_timeout` y `CREATE INDEX CONCURRENTLY` | [migración](../../../guides/migracion.md) y `MigrationSqlTests` | nada |
| `assistant-actions.json` en el CI y validación de Redis | `ci.yml`, `check-contracts.mjs` del front, `CacheOptionsValidator` con `AllowInsecureInternalConnection` | nada |
| `IFileStorageStatus` | `Application/Interfaces/Integrations/Files/`, con `LocalFileStorageStatus` (verdadero solo en Development y Testing) | la implementación del adaptador de la nube (B3) |
| `index.html` con `no-cache`, `/alive` y `/health`, CSP de Meta | `SpaExtensions.cs`, `ServiceDefaults/Extensions.cs`, `MetaContentSecurityPolicySource.cs` | compresión y caché de `/assets` (B4) |
| CI del front que baja el back y corre `contracts:check` | `ci.yml` del front | que `check-contracts.mjs` falle si falta el hermano (F3) |

## 2. Sin esto la Api no arranca en producción (B11)

### 2.1 El paso migrador

Hoy el esquema `hangfire` **no sale de una migración de EF**: lo crea `HangfireSchemaInstaller.InstallAsync`, que exige `mt_owner`, y solo lo llama el arranque de Development (`DatabaseBootstrapExtensions.cs`). En Production, `RuntimeRoleValidator` exige ese esquema y la Api no arranca (`background_schema_grants`). La ADR 0076 ya lo asigna a la E10.

- Un **job migrador** propio, que corre como `mt_owner` antes de crear la revisión: aplica las migraciones de EF y **después** `HangfireSchemaInstaller.InstallAsync`, en ese orden, una sola vez por ambiente y serializado con advisory lock.
- Se arma como un comando de la misma imagen (`dotnet ArquitecturaBaseMultitenant.Api.dll migrate`, que no levanta Kestrel ni los trabajos), o como el bundle de EF más un paso de Hangfire. **Decisión: el comando de la imagen**, porque necesita las dos cosas y un solo artefacto se promueve sin recompilar.
- `DesignTimeApplicationDbContextFactory` lee `Migrations:ConnectionString` del ambiente en lugar de su cadena fija; sin la variable conserva la de diseño.
- La conexión de `mt_owner` llega solo al job, por `Migrations__ConnectionString`, nunca a la Api.
- **Tests:** `MigratorCommandTests`: sobre una base vacía crea el esquema de EF y el de Hangfire; corrido dos veces no cambia nada; con `mt_app` falla con un mensaje claro; después, `RuntimeRoleValidator` pasa.

### 2.2 RabbitMQ en la imagen

El transporte se registra en `QueuesRegistration` con el catálogo de los módulos instalados. El mismo binario debe iniciar el publicador y los receptores configurados sin generar código para el transporte anterior. La topología, las credenciales y las rutas de cada origen se preparan antes del ingreso, fuera de la API. La activación automática del AppHost corresponde solo a Development.

- Probar la imagen con los roles de ejecución y sin credenciales de migrador. Contrastar las rutas requeridas con las suscripciones efectivas entre réplicas. Impedir la promoción con rutas incompletas, origen o linaje incorrectos, mensajes anteriores sin conciliar o consumidores ausentes.
- Probar publicación, confirmación, efecto, reentrega y apagado con dos revisiones. Al restaurar, aislar el origen anterior antes de reabrir las salidas. Ver [operación](../../../despliegue/base-de-datos.md) y [pruebas en destino](../../trabajos-de-fondo/10-mensajeria/plan.md#escala-revisión-y-verificación).

### 2.3 Crear la base en Azure

- Desde PostgreSQL 16, para `CREATE DATABASE ... OWNER mt_owner` el administrador necesita `GRANT mt_owner TO <admin>`. Va en el runbook, en la creación de roles.
- `unaccent`, `pg_trgm` y `btree_gist` se habilitan en `azure.extensions` antes del primer migrador (B7 (1)).
- **ICU `es-AR` en Azure:** no hay documentación oficial que lo confirme. **Es lo primero que se prueba**, antes de comprar nada más: un servidor B1ms de descarte por una hora (centavos), crear la base con `LOCALE_PROVIDER icu ICU_LOCALE 'es-AR'` y correr `RuntimeRoleValidator`. Si falla, se frena y se decide con el usuario.

## 3. Varias copias y dos versiones (B6 y B7)

Lo que la base dejó para el apagado y las dos versiones está en el [backlog](../../../backlog.md#queda-afuera-de-la-segunda-parte-de-la-base): se toma acá.

### 3.1 Los avisos en vivo cortan al apagar (B6)

`Api/Notifications/LiveNoticeStreamResult.cs` y el stream del asistente (`Api/Modules/Assistant/AssistantStreamResult.cs`) solo miran `RequestAborted`. En el apagado, Kestrel espera a que terminen los pedidos abiertos hasta que vence `ShutdownTimeout`, y cada pestaña con sesión tiene un aviso en vivo abierto. Con una sola pestaña, el apagado se come los 30 s y Hangfire, el transporte RabbitMQ y el outbox reciben el token ya vencido: los trabajos se cortan sin terminar.

- Los dos streams enlazan `IHostApplicationLifetime.ApplicationStopping` con `RequestAborted` y cierran apenas empieza el apagado. El front ya reconecta, y el aviso «resync» existe.
- **Test:** `GracefulShutdownTests`: con un aviso en vivo abierto, el host para en mucho menos de 30 s y el outbox termina lo que tenía.

### 3.2 Convivencia de dos versiones (B6)

- **El seed no baja de versión.** `SeedDatabaseAsync` corre en cada arranque, en cada copia. Con dos versiones, una copia vieja que reinicia durante el despliegue (o un rollback):
  - deshabilita datos de referencia que la nueva agregó (`ReferenceDataSeeder`, upsert con `disableMissing: true`);
  - vuelve a escribir las URI del cliente web (`OpenIddictSeeder`);
  - vuelve a escribir el token del número de Plataforma desde su configuración (`WhatsAppChannelBootstrapService`).

  Arreglo: el seed guarda su versión (un número que sube cuando cambian sus datos) y una copia con una versión **menor** no deshabilita ni reescribe. **Test:** dos versiones del seed sobre la misma base, en los dos órdenes.
- **Un trabajo programado desconocido no se pierde.** `Infrastructure/Scheduling/ScheduledJobDispatcher.cs`: cuando una copia vieja toma un trabajo que solo existe en la nueva, lo registra y termina con éxito, y esa vuelta se pierde. Antes de habilitar tareas nuevas, verificar que las revisiones activas las entiendan o conservar la ocurrencia para una copia compatible. Evitar reintentos sin límite. **Test:** el de B6 «un tipo desconocido vuelve a la cola» cubre también Hangfire.
- **El cron que cambió:** cada copia hace `AddOrUpdate` con su catálogo al arrancar, así que una copia vieja que reinicia vuelve al cron viejo hasta que arranque una nueva. Impacto bajo y solo durante el despliegue: se documenta en la [migración](../../../guides/migracion.md#convivencia-de-versiones), sin código.

### 3.3 La cuenta de conexiones (B7)

Los valores generales permiten 17 conexiones de pool por proceso y dos locks de Hangfire. Con publicador y una sesión de recepción por copia proyectan 2 × (17 + 2 + 2) + 3 = 45. La B1ms ofrece por defecto [35 plazas de usuario](https://learn.microsoft.com/en-us/azure/postgresql/configure-maintain/concepts-limits).

- Aplicar el [perfil opcional B1ms](../../../despliegue/base-de-datos.md#perfil-opcional-de-b1ms-durante-la-convivencia) a ambas revisiones. Una sola réplica por revisión y como máximo dos simultáneas en el servidor. App 4, Cache 1, Jobs 2, Health 1 y un lock de Hangfire. El validador libera la sesión al terminar. Con publicador y receptor compartido da 2 × (8 + 1 + 2) + 3 = 25. Por cada proceso de una versión anterior que mantenga el pool de mensajería, sumar su límite de conexiones y reservar margen para el arranque. Los tres lugares compartidos cubren operación, migrador y diagnóstico.
- `DeploymentConfigurationTests` valida la configuración propuesta con las cadenas de `DatabaseConnections`. Antes del corte, comprobar los límites reales, todos los procesos y consumidores del servidor y las variables del despliegue. Si el perfil anterior no cabe durante la transición, preparar primero el cambio de límites en una ventana controlada. No activar otra réplica permanente ni sumar destinos sin recalcular.
- La I1 valida en destino tiempos de espera, salud, cola de trabajos y rendimiento de HTTP y caché durante el despliegue. Un perfil que entra en las conexiones puede saturar CPU o demorar los trabajos. Evaluar capacidad adicional solo a partir de esa medición.

### 3.4 Archivos en el disco de una copia (B3)

`Infrastructure/DependencyInjection.cs` registra `LocalFileStore` sin condición. Con dos copias, un archivo subido a la A no se encuentra desde la B, y el diario de no confirmados es de cada copia. B3 trae el adaptador de la nube y además:
- `LocalFileStore` **no arranca** fuera de Development y Testing: falla al arrancar y nombra la clave que falta.
- `PrivateFileBuffer` sigue usando el temporal del contenedor: es efímero y por pedido, está bien, pero el tamaño de las subidas tiene que entrar en el disco efímero de ACA. Va en el runbook.

## 4. Nube portable (B3 y B4)

El código de hoy **no usa nada de Azure**: PostgreSQL, Redis, SMTP y OTLP son estándar, y no hay paquetes `Azure.*`. Lo que podría atar es lo que escribe la E10. Reglas:

- **Archivos (P4 sigue en Azure Blob):** la suite de conformidad se escribe **contra los puertos** `IFileStore` e `IFileStoreMaintenance` y corre con `LocalFileStore` y con el adaptador de Blob (en Azurite). Un adaptador S3 futuro pasa la misma suite y nada más. El diario de no confirmados son **objetos marcador** bajo un prefijo con su fecha, nunca índices de etiquetas de Blob ni reglas de ciclo de vida del proveedor. La credencial llega por configuración (`DefaultAzureCredential` toma la identidad del host en Azure; en otra nube, una cadena o clave); nada de identidad de Azure en Application.
- **Scripts en dos capas:** `scripts/deploy/proveer/` (propio de la nube: `az`) y `scripts/deploy/desplegar/` (igual en todas: imagen por digest, migrador, variables, probes). Generar las contraseñas, la clave HMAC y los PFX es un paso aparte que no depende del proveedor y solo los carga en el gestor de secretos.
- **Sin funciones exclusivas:** solo OTLP (no Application Insights en el código), nada de Azure Monitor en el código, nada de un pooler en modo transacción.
- **Lo propio de ACA queda escrito como excepción:** `ForwardedHeaders:TrustAll` (en otro host vuelve `KnownNetworks`) y `Cache:AllowInsecureInternalConnection` (un Redis administrado usa TLS sin cambios).
- **Runbook, sección «Mudanza de proveedor»:** `pg_dump` y restore sobre una base ya creada con ICU, copia de los objetos con `rclone`, los PFX (el anillo viaja con la base), el DNS en Cloudflare y el chequeo de las tres extensiones. Equivalencias: ACA → ECS Fargate con ALB; PostgreSQL Flexible → RDS; Blob → S3; Redis → ElastiCache con TLS. Lo no comprobado (PG 18 e ICU en RDS, RDS Proxy con `set_config` de sesión) se marca así.

## 5. Módulos en producción (B12)

**Prender o apagar un módulo por organización es fácil** y ya anda: es un dato desde Plataforma, lo ven todas las copias enseguida y los datos quedan. **Sacar un módulo de la instalación es difícil** (código, compilar y una migración a mano), y las guías `docs/guides/quitar-*.md` están pensadas para una base vacía. B12 cierra los huecos para producción:

- **Retiro en dos despliegues** en las cuatro guías: primero la versión sin el módulo, con sus tablas intactas, mientras las copias viejas todavía lo usan; en el despliegue siguiente, la migración `DropX`. Con un solo `DropX`, las copias viejas leen tablas borradas y no se puede volver atrás ([ADR 0060](../../../decisions/0060-dos-versiones-conviven.md)). En WhatsApp, además, dar de baja la suscripción del webhook en Meta y vaciar sus colas antes del `DropX`.
- **Test «apagar no borra» de Integraciones**, como los de los otros tres módulos (`tests/.../Modules/*/…ModuleOffKeepsDataTests`).
- **Apagado de emergencia parejo:** `FeatureManagement:<clave>=false` hoy apaga la ruta de chat del Asistente, pero las rutas de Plataforma de Formularios e Integraciones siguen respondiendo (`FormsApiModule.cs`, `IntegrationsApiModule.cs`). Que todas las rutas de un módulo respeten el interruptor, con su test.
- **La ficha [modulos-habilitados](../../../rules/modulos-habilitados.md)** dice que `appsettings` declara cada módulo con `EnabledFor`, pero los valores de entrada se arman en código (`FeaturesRegistration.cs`): se corrige la ficha.

**WhatsApp · decisión 323 aprobada.** KAN-57 acusa y descarta mensajes y ecos nuevos durante el apagado. Los estados de entrega de envíos previos se siguen conciliando. Para entradas aceptadas antes de perder el último derecho, [KAN-825](../../modulos-y-suscripciones/spec-parte-pasos-y-verificar.md#kan-825--reactivación-de-whatsapp) exige revisar mensajes comunes vigentes y registrar una sola vez los Flows válidos. Conciliar ecos y estados. Vencer con motivo lo que corresponda según su retención. Al probar corte y vuelta, impedir que una reserva o un consumidor anterior dispare respuestas al reactivar.

## 6. Más pruebas en la I1

Además de las del plan y de [Borde §5](../10-borde-y-bots/plan.md#5-antes-del-primer-despliegue-i1-y-lanzamiento):
- **Primero, ICU `es-AR`** en un servidor de descarte (§2.3).
- El migrador sobre la base vacía y después la Api con `mt_app` (§2.1); el arranque con RabbitMQ y las rutas de los módulos instalados (§2.2).
- **El comodín en ACA:** la documentación no lo menciona; se vincula `*.<dominio>` validando con el TXT `asuid` (la validación por CNAME no anda con el proxy de Cloudflare prendido) y recién después se prende el proxy.
- Los avisos en vivo y el stream del asistente a través de Cloudflare y del ingress de ACA (latidos de 30 s y 15 s, por debajo de los cortes de 100 s de Cloudflare y 240 s de ACA). La compresión de B4 no toca `text/event-stream`.
- Las conexiones con carga y un despliegue en curso (§3.3); el apagado con una pestaña abierta (§3.1).
- `/ops/hangfire` en producción, con el acceso del runbook.
- `maxmemory` de Redis por debajo de la memoria de su contenedor: con `noeviction`, si no, el contenedor muere por falta de memoria en lugar de rechazar escrituras.

## 7. Costo estimado

Central US, precios públicos de Azure consultados el 2026-12-12: PostgreSQL B1ms con 32 GB ≈ 18 USD; la Api en ACA (1 vCPU, 2 GiB, una copia siempre) ≈ 24 USD quieta y ≈ 79 USD siempre activa; Redis ≈ 6 a 20 USD; Blob, Log Analytics y el registro de imágenes, unos pocos dólares. **Total: unos 45 a 110 USD por mes.** B2s suma la diferencia de la base. En I1 medir si Hangfire, las comprobaciones de salud y el tráfico de conexión mantienen la copia «activa». Se confirma con la cotización de P1, antes de crear recursos.
