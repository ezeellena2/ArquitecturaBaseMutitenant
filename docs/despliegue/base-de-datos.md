# Base de datos

El sistema usa una sola base PostgreSQL, `appdb`, compartida por todas las organizaciones y aislada con RLS. Los tests corren contra PostgreSQL 18 (`postgres:18.3`); en local, el AppHost levanta la imagen que trae su versión de Aspire. La base tiene que usar collation **ICU `es-AR`**, para que ordenar y comparar textos en español dé lo mismo en todos lados, y dos roles que no se mezclan.

## Roles

| Rol | Para qué | Restricciones |
|---|---|---|
| `postgres` (o el administrador del servidor) | crear los roles y la base; en local, lo usa solo el arranque de Development | — |
| `mt_owner` | dueño de la base y de todas las tablas; aplica las migraciones y crea el esquema de Hangfire | sin superusuario ni `BYPASSRLS` |
| `mt_app` | el rol con el que corre la Api | sin superusuario, sin `BYPASSRLS`, sin `CREATEDB` ni `CREATEROLE`, no es dueño de nada, no pertenece a `mt_owner` y no puede crear en los esquemas de la aplicación |

La Api recibe solo la cadena de `mt_app` (`ConnectionStrings:appdb`). En Development recibe además `ConnectionStrings:appdb-admin` (`mt_owner`) y `ConnectionStrings:postgres-bootstrap` (`postgres`), que el AppHost arma con las tres contraseñas de [Levantar en local](levantar-en-local.md).

## Esquemas y extensiones

- **Esquemas de la aplicación**, creados por la primera migración: `platform`, `identity`, `tenant`, `public_site` y `engagement`.
- **`messaging`**: las colas de Wolverine. Lo crea una migración de EF; Wolverine no crea nada por su cuenta.
- **`hangfire`**: los trabajos programados. **No sale de una migración**: lo crea `HangfireSchemaInstaller`, que exige correr como `mt_owner` y da a `mt_app` solo uso y lectura y escritura sobre sus tablas.
- **Extensiones**: `unaccent` y `pg_trgm` (primera migración) y `btree_gist` (una migración posterior), todas en el esquema `public`. En un servicio administrado hay que permitirlas antes de migrar; en Azure, en el parámetro `azure.extensions` (plan, B7).

## Pools

Cada copia de la Api arma cinco pools sobre la misma cadena, con un nombre de aplicación propio para verlos en `pg_stat_activity`: `App` 10, `Cache` 4, `Messaging` 4, `Jobs` 2 y `Health` 1, o sea 21 conexiones con pool. Además abre una conexión sin pool por cada trabajo programado que corre, para su lock. Los topes se cambian con `Database:Pools:*` (ver [Referencia](referencia.md)). Al calcular cuántas copias entran en un servidor, sumá las conexiones de todas las copias y de las dos versiones que conviven durante un despliegue.

## Perfil opcional de B1ms durante la convivencia

[El perfil de B7](../../scripts/despliegue/b1ms.json) contiene sobreescrituras de configuración para una base y una copia de la API por versión. La aplicación no lo carga automáticamente. En el despliegue, convertir cada par en una variable de entorno, reemplazando cada `:` de la clave por `__`. Aplicarlo a **ambas revisiones** antes de habilitar el transporte. Si la anterior usa los valores generales, recalcular la suma y detener el corte si excede la capacidad.

| Concepto por proceso | Sesiones |
|---|---:|
| Aplicación 4, caché 1, Wolverine 4, Hangfire 2 y salud 1 | 12 |
| Un worker de Hangfire con su lock | 1 |
| Validación de rol al arrancar, sin pool antes de iniciar los servicios | 0 permanentes |
| Publicador activo o en espera y un pool de recepción de archivos compartido por la copia | 2 |

El límite proyectado es **2 × 15 + 3 = 33**, incluidas tres plazas para migración, administración y diagnóstico. Quedan dos plazas de margen sobre las 35 de usuario. El validador de rol cierra su sesión al terminar. Una versión antigua que conserve esa conexión ocupa una plaza adicional. Contar también monitores y herramientas de operación. Para la cadena original usar un solo servidor con mínimo de pool cero. Evitar procesos adicionales, otra versión simultánea u otros destinos en el mismo servidor sin rehacer el cálculo. El perfil reduce concurrencia. Vigilar esperas de entrada a transacciones y caché, ejecución de jobs, tiempos de respuesta y errores de conexión. `DeploymentConfigurationTests` controla el perfil declarado. Comprobar también las variables efectivas y las [reservas del servidor](https://learn.microsoft.com/en-us/azure/postgresql/configure-maintain/concepts-limits) antes de cada corte.

```sql
SELECT current_setting('max_connections')::int
     - current_setting('reserved_connections')::int
     - current_setting('superuser_reserved_connections')::int AS disponibles_para_usuarios;
```

## Recuperación manual de archivos si se pierde RabbitMQ

Aplicable únicamente a la familia `files` con PostgreSQL íntegro y pérdida confirmada de las colas. Un reinicio con disco conservado usa el relevo normal. Volver la ruta de altas a Wolverine mantiene el historial de los archivos anteriores. Nunca ejecutar este procedimiento como tarea periódica.

1. Aislar el broker perdido y revocar el acceso de los procesos anteriores. Detener todas las suscripciones y publicadores del origen, incluidos suplentes. Comprobar que la ruta `files` esté en Wolverine y que el origen siga asignado. Si queda alguna copia antigua activa, frenar.
2. Preparar el broker vacío con sus permisos, las colas quorum `dispatch.files` y `failed.files`, rechazo al llenarse y transferencia a fallidos al menos una vez. Verificar publicación, consumo y diferidos en un entorno aislado. Inventariar también los fallidos en el respaldo o registro operativo. El outbox no reconstruye el contenido perdido de una cola de fallidos.
3. Contrastar cada ID con su última revisión, miembros, organización, archivos liberados y efectos antes de autorizarlo. Guardar el manifiesto y la generación observada fuera del repositorio. Ejemplo de inventario de **solo lectura** para el origen elegido.

```sql
SELECT o.origin, o.lineage_id, o.generation, e.event_id, e.revision, e.tenant_id,
       coalesce(m.file_id,e.effect_key) AS file_id, e.published_at, e.quarantined,
       f.status, f.lease_expires_at, e.delivery_at, f.not_before
FROM dispatch.dispatch_owner o
JOIN dispatch.dispatch_events e USING (origin)
LEFT JOIN dispatch.dispatch_effects f USING (origin,effect_key,revision)
LEFT JOIN dispatch.file_members m ON m.event_id=e.event_id
WHERE o.origin = '<origen>' AND e.contract='files.delete-stored-files'
ORDER BY e.event_id, file_id;
```

4. Como dueño de la base, en una sola sesión de psql desde la raíz del back, reemplazar los marcadores por los valores **ya revisados**. Autorizar entre 1 y 100 eventos por transacción. Ante un error, ejecutar `ROLLBACK` y rehacer el inventario. La API nunca recibe este privilegio.

```sql
\set ON_ERROR_STOP on
BEGIN;
CREATE TEMP TABLE files_to_recover ON COMMIT DROP AS
SELECT '<origen>'::text AS origin, '<linaje>'::uuid AS lineage_id,
       <generacion>::bigint AS generation, unnest(ARRAY['<evento>']::uuid[]) AS event_id;
\i scripts/despliegue/recuperar-archivos.sql
SELECT e.event_id, e.published_at, e.published_by
FROM dispatch.dispatch_events e JOIN pg_temp.files_to_recover i USING (origin,event_id);
-- Si coinciden los IDs autorizados y ambas marcas son nulas, ejecutar COMMIT. Si hay dudas, ROLLBACK.
```

5. El [script](../../scripts/despliegue/recuperar-archivos.sql) exige el origen, linaje y generación correctos. Solo reabre publicaciones confirmadas del contrato v1 sin efecto, en estado `ready` o con reserva de borrado vencida. Conserva los IDs, las fechas, los intentos, las revisiones y la ruta. Un ID repetido, inválido o inelegible aborta todo el grupo. Los eventos sin publicar siguen en el outbox. Esperar las reservas vigentes y conciliar por separado la cuarentena, los fallidos y los casos en revisión.
6. Arrancar publicador y receptor compatibles contra el broker nuevo. El publicador lee al adquirir la titularidad. Verificar por ID la publicación, el estado de negocio y los archivos restantes antes de volver a habilitar altas. Mantener aislado el broker anterior. Este procedimiento no autoriza repetir envíos de WhatsApp, correo o IA.

## Cómo se aplican las migraciones hoy

**En Development** lo hace la Api al arrancar, antes de atender (`DatabaseBootstrapExtensions.BootstrapAsync`):

1. Crea o actualiza `mt_owner` y `mt_app` con las contraseñas del AppHost, y le quita a `mt_app` cualquier pertenencia a otro rol.
2. Crea `appdb` con dueño `mt_owner` y collation ICU `es-AR`. Si ya existe con otra collation y está vacía, la recrea; si tiene tablas, frena.
3. Aplica las migraciones de EF como `mt_owner`.
4. Instala el esquema `hangfire`.
5. Siembra los datos de referencia.
6. Corre `RuntimeRoleValidator` sobre la conexión de `mt_app`.

**Fuera de Development no se aplica nada.** La Api solo corre `RuntimeRoleValidator`, que exige el rol correcto, la collation ICU `es-AR` y los esquemas `hangfire` y `messaging` con sus permisos. Sobre una base nueva, la Api no arranca (`background_schema_grants`).

Para crear una migración nueva, seguí la [guía de migración](../guides/migracion.md): se genera con `dotnet ef migrations add` y tiene que convivir con la versión anterior de la Api.

## El migrador planeado (B11)

Todavía no existe. El plan ([arranque y copias §2](../plans/2026-10-16-etapa-10-arranque-y-copias.md)) define:

- Un comando de la misma imagen, `dotnet ArquitecturaBaseMultitenant.Api.dll migrate`, que no levanta el servidor ni los trabajos. Corre como `mt_owner`, una vez por ambiente y serializado con un advisory lock: primero las migraciones de EF y después `HangfireSchemaInstaller`.
- La cadena de `mt_owner` le llega solo a ese paso, por `Migrations__ConnectionString`; nunca a la Api.
- `DesignTimeApplicationDbContextFactory` leerá esa clave; hoy tiene fija `Host=localhost;Database=appdb;Username=mt_owner`.

Para crear la base en un servidor administrado, el plan agrega: desde PostgreSQL 16, `GRANT mt_owner TO <admin>` antes de `CREATE DATABASE … OWNER mt_owner`, y comprobar primero que el servidor acepte ICU `es-AR`.

## Qué tenés que hacer

En local, nada más que cargar las tres contraseñas del AppHost. Para un ambiente nuevo, hasta que exista el migrador:

1. Crear los roles `mt_owner` y `mt_app` con las restricciones de la tabla y contraseñas distintas, como hace el arranque de Development: `LOGIN NOSUPERUSER NOBYPASSRLS NOCREATEDB NOCREATEROLE NOREPLICATION`. `mt_app` no es miembro de `mt_owner` ni de ningún rol privilegiado.
2. Crear la base vacía con dueño `mt_owner` (desde PostgreSQL 16, el administrador necesita antes `GRANT mt_owner TO <admin>`):

   ```sql
   CREATE DATABASE appdb OWNER mt_owner
     LOCALE_PROVIDER icu ICU_LOCALE 'es-AR' TEMPLATE template0;
   ```

   Una base que ya tiene datos no se convierte ni se recrea para cambiarle la collation.
3. Permitir `unaccent`, `pg_trgm` y `btree_gist`.
4. Aplicar las migraciones y el esquema de Hangfire como `mt_owner`. Hoy no hay un comando para hacerlo fuera de Development.

## Backup y restauración

**Qué se respalda:** la base, los archivos privados ([Archivos](archivos.md)) y la configuración que no es secreta. Las claves y los certificados se guardan aparte, en el gestor de secretos. Un backup de la base no trae los bytes de los archivos ni el PFX de Data Protection, y sin ese PFX lo cifrado de la base no se lee: el contenido de los chats de WhatsApp, por ejemplo, sale vacío y sin error ([Identidad y certificados](identidad-y-certificados.md)). Redis no se respalda: se reconstruye solo.

**Ensayar una restauración** en un ambiente aislado: recrear los roles y la base ICU `es-AR`, restaurar como `mt_owner` y comprobar que la Api arranca como `mt_app` (pasa `RuntimeRoleValidator`); cargar el anillo y los certificados; reponer los archivos que la base nombra, y comprobar el aislamiento entre organizaciones. Durante el ensayo no se manda nada a destinatarios reales.

**Una restauración real** arranca la primera vez con el trabajo de fondo apagado, porque una Api sobre una copia restaurada vuelve a mandar lo que en ese momento estaba pendiente. Los interruptores son de cada copia, no de cada organización:

| Interruptor | Qué apaga en esa copia |
|---|---|
| `Messaging:Outbox:DrainInBackground=false` | la entrega de la cola de salida: correos y mensajes de WhatsApp |
| `WhatsApp:ProcessInboundInBackground=false` | la entrada de WhatsApp, las difusiones, los avisos de espera y los chequeos de Flow |
| `Assistant:TurnWorkerEnabled=false` | los turnos del asistente |
| `Forms:PublicationWorkerEnabled=false` | las publicaciones de formularios |

Los trabajos programados de Hangfire (retenciones, bajas, vencimientos) no tienen interruptor y corren igual. Antes de prender todo, se comprueba el ingreso, la lectura de un dato cifrado, el texto de un chat y la descarga de un archivo. Una restauración no puede reactivar exportaciones vencidas, cuentas dadas de baja ni enlaces revocados: antes de abrir el acceso, se concilian las bajas y purgas posteriores al punto restaurado, y no se usa un backup para reconstruir datos personales ya borrados dentro de la aplicación.

## Qué pasa si falta

Sin `ConnectionStrings:appdb` la Api no arranca; con un rol privilegiado, otra collation o sin los esquemas de fondo, `RuntimeRoleValidator` frena con la lista de violaciones ([Qué frena el arranque](arranque.md)). Si la base se cae con la Api andando, `/health` responde 503 por el chequeo `postgres`.

## Dónde está en el código

- [`DatabaseBootstrapExtensions.cs`](../../src/ArquitecturaBaseMultitenant.Infrastructure/Persistence/DatabaseBootstrapExtensions.cs) y [`RuntimeRoleValidator.cs`](../../src/ArquitecturaBaseMultitenant.Infrastructure/Persistence/Rls/RuntimeRoleValidator.cs).
- [`HangfireSchemaInstaller.cs`](../../src/ArquitecturaBaseMultitenant.Infrastructure/Scheduling/HangfireSchemaInstaller.cs).
- [`DatabaseConnections.cs`](../../src/ArquitecturaBaseMultitenant.Infrastructure/Persistence/DatabaseConnections.cs) y [`DatabasePoolOptions.cs`](../../src/ArquitecturaBaseMultitenant.Application/Configuration/Background/DatabasePoolOptions.cs).
- Las migraciones, en [`Persistence/Migrations`](../../src/ArquitecturaBaseMultitenant.Infrastructure/Persistence/Migrations).
