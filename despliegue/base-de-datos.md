---
title: "Base de datos"
sidebarTitle: "Base de datos y RabbitMQ"
icon: "database"
description: "PostgreSQL, sus roles, los respaldos y el servidor de mensajes."
---

El sistema usa una sola base PostgreSQL, `appdb`, compartida por todas las organizaciones y aislada con RLS. La base tiene que usar collation **ICU `es-AR`**, para que ordenar y comparar textos en español dé lo mismo en todos lados, y roles separados por función.

El AppHost y las pruebas de integración usan `postgres:18.7`. La misma versión se aplica en desarrollo, en las pruebas de punta a punta y en el laboratorio de archivos. Este parche corrige una falla de aislamiento de filas con RLS ([aviso oficial CVE-2026-120154](https://www.postgresql.org/support/security/CVE-2026-120154/)).

El cambio en el repositorio no actualiza servidores ni contenedores existentes. Antes de usar una instalación con datos, verificá la versión en ejecución y revisá las [notas de la versión 18.7](https://www.postgresql.org/docs/release/18.7/) con quien administra la base.

## Avisos de seguridad de las imágenes

El control local comprueba la etiqueta de PostgreSQL sin usar la red. En GitHub, la corrida nocturna de **Compilar y probar → Elegir qué se prueba** compara las versiones con los avisos de [PostgreSQL](https://www.postgresql.org/support/security/18/), [Redis](https://github.com/redis/redis/blob/8.6/00-RELEASENOTES) y [RabbitMQ](https://github.com/rabbitmq/rabbitmq-server/security/advisories). Podés repetir la consulta con `node scripts/arneses/reglas/imagenes.mjs`.

Para etiquetas móviles como `redis:8.6` y `rabbitmq:4.4`, el control busca el mismo contenido en Docker Hub. Si falta un parche o no se puede confirmar, aparece un aviso. El AppHost deja que Aspire elija la versión de Redis. Por eso el aviso indica que no pudo verificarla, aunque la etiqueta de las pruebas esté al día. Verificá la versión que corre en cada instalación por separado. Al cambiar de serie, revisá también las fuentes del control.

## Quién toca la base

```mermaid
%%{init: {'theme':'base','themeVariables':{'primaryColor':'#FFF7ED','primaryBorderColor':'#EA580C','primaryTextColor':'#7C2D12','lineColor':'#EA580C','edgeLabelBackground':'#FFF7ED','fontSize':'15px'},'flowchart':{'nodeSpacing':24,'rankSpacing':34,'padding':9,'wrappingWidth':150}}}%%
flowchart TD
  A["Una versión nueva cambia las tablas"] --> B["Entra como mt_owner, el dueño"]
  C["La Api atiende un pedido"] --> D["Entra como mt_app y dice qué organización es"]
  B --> E["Base appdb"]
  D --> E
  E --> F["RLS devuelve solo las filas que esa organización puede ver"]
```

**Por ejemplo:** si una consulta de datos privados se olvida de filtrar por organización, la base igual devuelve solo los de la organización del pedido. La Api entra como `mt_app`, que no puede saltear ese filtro ni cambiar las tablas.

## Roles

| Rol | Para qué | Restricciones |
|---|---|---|
| `postgres` (o el administrador del servidor) | crear los roles y la base; en local, lo usa solo el arranque de Development | — |
| `mt_owner` | dueño de la base y de todas las tablas; aplica las migraciones y crea el esquema de Hangfire | sin superusuario ni `BYPASSRLS` |
| `mt_app` | el rol con el que corre la Api | sin superusuario, sin `BYPASSRLS`, sin `CREATEDB` ni `CREATEROLE`, no es dueño de nada, no pertenece a `mt_owner` y no puede crear en los esquemas de la aplicación |
| `file_publisher` | publicar eventos del origen asignado | lectura de rutas, elección del titular y confirmación de publicación bajo RLS |
| `file_receiver` | consumir entregas del origen asignado | lectura de eventos y registro de efectos bajo RLS |

La Api recibe la cadena de `mt_app` (`ConnectionStrings:appdb`). Las copias con transporte activo reciben además las credenciales de publicación, recepción y RabbitMQ. En Development recibe además `ConnectionStrings:appdb-admin` (`mt_owner`) y `ConnectionStrings:postgres-bootstrap` (`postgres`), que el AppHost arma con las tres contraseñas de [Levantar en local](/despliegue/levantar-en-local).

## Esquemas y extensiones

- **Esquemas de la aplicación**, creados por la primera migración: `platform`, `identity`, `tenant`, `public_site` y `engagement`.
- **`messaging`** contiene las funciones de enrutamiento y, hasta su retiro, las tablas históricas de Wolverine que usa el inventario previo al corte. Conservar los registros anteriores hasta conciliarlos.
- **`dispatch`** guarda rutas, orígenes, eventos, miembros de lotes y efectos del procesamiento.
- **`hangfire`**: los trabajos programados. **No sale de una migración**: lo crea `HangfireSchemaInstaller`, que exige correr como `mt_owner` y da a `mt_app` solo uso y lectura y escritura sobre sus tablas.
- **Extensiones**: `unaccent` y `pg_trgm` (primera migración) y `btree_gist` (una migración posterior), todas en el esquema `public`. En un servicio administrado hay que permitirlas antes de migrar; en Azure, en el parámetro `azure.extensions` (plan, B7).

## Pools

Cada copia de la API tiene cuatro pools de aplicación con nombre en `pg_stat_activity`. Los máximos por defecto son `App` 10, `Cache` 4, `Jobs` 2 y `Health` 1, en total 17. Sumá una conexión sin pool por cada trabajo programado que corre para su bloqueo. Cada copia con transporte activo agrega una sesión directa de publicación y un pool de una conexión que comparten los receptores. Los topes de aplicación se cambian con `Database:Pools:*` ([Referencia](/despliegue/referencia)). Contá todas las copias, incluidas las de la versión anterior durante un despliegue.

## Perfil opcional de B1ms durante la convivencia

[El perfil de B7](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/scripts/despliegue/b1ms.json) contiene sobreescrituras de configuración para una base y una copia de la API por versión. La aplicación no lo carga automáticamente. En el despliegue, convertir cada par en una variable de entorno, reemplazando cada `:` de la clave por `__`. Aplicarlo a **ambas revisiones** antes de habilitar el transporte. Si la anterior usa los valores generales, recalcular la suma y detener el corte si excede la capacidad.

| Concepto por proceso | Sesiones |
|---|---:|
| Aplicación 4, caché 1, Hangfire 2 y salud 1 | 8 |
| Un worker de Hangfire con su lock | 1 |
| Validación de rol al arrancar, sin pool antes de iniciar los servicios | 0 permanentes |
| Publicador activo o en espera y un pool de recepción compartido por la copia | 2 |

La proyección con dos procesos de R3 es **2 × 11 + 3 = 25** plazas, incluidas tres para migración, administración y diagnóstico. Quedan diez sobre las 35 de usuario. Si una copia anterior conserva un pool de mensajería de cuatro, sumá esas cuatro plazas. Reservá margen para las conexiones transitorias de validación y recuperación al iniciar y para comprobar entregas cuando hay trabajo rescatable. Contar también monitores y herramientas de operación. Para la cadena original usar un solo servidor con mínimo de pool cero. Evitar procesos adicionales, otra versión simultánea u otros destinos en el mismo servidor sin rehacer el cálculo. El perfil reduce concurrencia. Vigilar esperas de entrada a transacciones y caché, ejecución de jobs, tiempos de respuesta y errores de conexión. `DeploymentConfigurationTests` controla el perfil declarado. Comprobar también las variables efectivas y las [reservas del servidor](https://learn.microsoft.com/en-us/azure/postgresql/configure-maintain/concepts-limits) antes de cada corte.

```sql
SELECT current_setting('max_connections')::int
     - current_setting('reserved_connections')::int
     - current_setting('superuser_reserved_connections')::int AS disponibles_para_usuarios;
```

## Arranque de la cola de archivos en Aspire

El AppHost de desarrollo incluye RabbitMQ. Con `FileDispatch:LocalCutover=true` (predeterminado del AppHost) la API declara las colas del catálogo instalado y activa las rutas iniciales de generación 1 sin origen después de preparar el broker y validar los roles. Solo se admite en Development con recursos locales. El cambio de las rutas iniciales se confirma en una transacción. El arranque falla si falta una familia, su ruta está pausada o tiene otro origen. La API fuera del AppHost conserva el corte manual por base.

Con todos los módulos hay diez familias. El disparo de difusión usa la ruta de WhatsApp desde la migración `BroadcastDispatchRoute`. Mantené consumidores habilitados para cada familia y revisá los permisos y la configuración de cada réplica.

### Migraciones con varias copias y un índice concurrente

Con todas las copias actualizadas podés ejecutar `CREATE INDEX CONCURRENTLY` sin detener las suplentes. En reposo cada `dispatch-listener` espera avisos sin mantener una consulta ni una transacción abierta. Durante la publicación puede haber esperas por la página en curso. Otras transacciones largas también pueden demorar un índice.

En un despliegue mixto, el publicador anterior conserva el turno entre avisos. Completá el recambio antes de reconstruir índices. Si necesitás hacerlo antes, dejá una sola copia por origen durante el mantenimiento y restablecé las demás al terminar.

Si el índice queda en `waiting for old snapshots`, verificá qué sesión lo demora en la base afectada. Esta consulta de diagnóstico se ejecuta a pedido.

```sql
SELECT p.pid AS index_pid, p.phase, a.pid AS waiting_pid,
       a.application_name, a.wait_event, a.backend_xmin
FROM pg_stat_progress_create_index p
JOIN pg_stat_activity a ON a.pid = p.current_locker_pid
WHERE p.datname = current_database() AND p.phase = 'waiting for old snapshots';
```

No fuerces la terminación del titular. Esperá a que termine la migración, comprobá la validez del índice y verificá las suscripciones.

### Escuchas de Wolverine y reversión en el corte local

**Antes de pasar a R3**, detené las altas y los escritores anteriores. Conservá la base y el broker. Inventariá las rutas y los compromisos de negocio de cada familia, incluidos los diferidos. La API actual solo entrega por RabbitMQ. Si el enrutamiento de una operación exige el transporte anterior, aborta la transacción de negocio.

**Drenaje con la versión anterior.** Si hay pendientes históricos, usá el binario `73e27ddeb` antes de actualizar. Solo en el AppHost de esa versión iniciá con `FileDispatch__DrainLegacy=true` y `FileDispatch__LocalCutover=true`. En una instalación manual usá la configuración de drenaje de esa versión y verificá las suscripciones de cada familia. Conciliá los resultados en destino, incluidos los fallidos. Si quedan programados, mantené esa versión hasta resolverlos. Detené las copias anteriores antes del corte. En R3 se retiró `DrainLegacy`.

El corte local verifica el inventario en la misma transacción que activa las rutas iniciales. Si falla, revierte las activaciones y detiene el arranque. En el corte manual el operador debe hacer el inventario antes de habilitar el tráfico. Una API que arranca con rutas parciales permite inspeccionar y drenar RabbitMQ, pero no acredita que el trabajo histórico esté completo.

Impiden el corte las entregas inmediatas o programadas, los sobres entrantes sin finalizar, los salientes y los fallidos sin archivar o marcados para reenvío. Una identidad desconocida en las bandejas compartidas bloquea todas las familias.

**Retiro opcional en desarrollo local.** Con todas las copias detenidas, confirmar la base y preparar el binario que admite el inventario retirado. Respaldar las tablas con `pg_dump -Fc -t 'messaging.wolverine_*'` y probar la restauración aislada con el esquema y los roles existentes. Revisar los registros históricos de nodos. El [script local](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/scripts/despliegue/retirar-wolverine-local.sql) bloquea las 29 tablas y exige que todas salvo `wolverine_node_records` estén vacías. Si falla, conservar los datos y revisar la causa. No forzar con `CASCADE`. Las funciones compartidas, las rutas y el control de bajas de archivos siguen vigentes. Antes de volver a un binario que requiera esas tablas, detener las copias, conciliar efectos y restaurar el respaldo con `pg_restore --single-transaction --exit-on-error`. El retiro en otros destinos sigue sujeto a I1 e I2.

Para `files`, el mismo inventario comprueba las bajas de Plataforma y de todas las organizaciones. Mientras exista una baja con rescates disponibles sin historial de RabbitMQ para ese archivo y su dueño, se bloquea el corte. Incluye las que esperan el primer rescate o una fecha futura. El rescate incrementa el contador antes de elegir la ruta. La vista `dispatch.file_history` reconoce tanto el envío individual anterior como cada integrante de un lote. Un archivo agotado sin sobre queda para revisión manual. No se cambia el transporte de una baja ni se reinicia su contador.

**Pausa y reanudación.** Cerrá el ingreso y detené todas las copias antes de pausar. Los productores de una versión anterior podrían interpretar la pausa como una orden de escribir en Wolverine. Usá el [cambio de archivos](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/scripts/despliegue/cambiar-ruta-archivos.sql) o el [cambio de otra familia](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/scripts/despliegue/cambiar-ruta-cola.sql) con la generación vigente y destino `pause`. Conservá el origen, el broker y los eventos ya publicados. Para reanudar elegí `rabbitmq` con la generación que dejó la pausa. Verificá todas las rutas, reiniciá las copias y conciliá las obligaciones antes de abrir el ingreso. Si volvés al binario anterior, mantené activas las rutas RabbitMQ.

La sesión de publicación de cada copia, también la suplente, mantiene un bloqueo compartido por familia durante el corte automático. Ambos scripts rechazan la pausa si detectan alguno. La protección dura mientras existe la sesión. Si una ruta cambió durante una desconexión, la API se detiene al detectarlo al reconectar y necesita reiniciarse. No modificar las rutas a mano ni interpretar la ausencia del bloqueo como inventario completo.

### Calendario y modos del AppHost

Hangfire deja de registrar `whatsapp.chat-media-rescue` y `whatsapp.turn-rescue` en todos los perfiles. Cada copia con transporte activo ejecuta una pasada de recuperación al arrancar, incluida la programación futura. En modo manual solo la hace fuera de Testing si todas las rutas instaladas están activas en el origen. Después de habilitar la última ruta reiniciá las copias. Una versión anterior todavía puede mantener los horarios compartidos.

Con `FileDispatch:Enabled=false` se omite el rescate de arranque. Con el transporte activo, una copia que gana la coordinación del arranque puede emitir la señal de salida o de entrada de WhatsApp aunque tenga desactivado su consumo local. Mantené al menos un consumidor habilitado para cada cola.

Los turnos de organización y las señales de drenaje tienen una última oportunidad con el mismo ID y una espera basada en la última demora de la serie. Si se agota, la señal queda en `failed` o el turno en `review`. Al confirmar la revisión se libera la reserva de ese turno para admitir otro pedido. Si persiste el bloqueo, resolvé la causa y verificá que llegue una nueva señal o ejecutá la conciliación correspondiente. No hay un barrido periódico.

Con el transporte activo, el chequeo `rabbitmq` usa el estado de las conexiones abiertas por la aplicación. Exige RabbitMQ 4.4 o posterior para las entregas diferidas. Si falta alguna suscripción habilitada, `/health` informa `Degraded` (HTTP 200 si el resto está sano). Una copia que solo publica queda en ese estado hasta abrir el canal al enviar trabajo. Leé el cuerpo de la respuesta. `/alive` sigue disponible y el chequeo no abre conexiones ni consulta la base.

| Modo | Cómo habilitarlo antes de iniciar el AppHost | Recursos |
|---|---|---|
| Aislado | `FileDispatch__Sandbox=true` | API real en Development, PostgreSQL con 35 plazas de usuario y estadísticas de sentencias, Redis y RabbitMQ en puertos propios. Sin front ni túnel. Datos descartables y almacenamiento en una carpeta temporal del ensayo. Incompatible con el recorrido E2E aislado. |
| Desarrollo habitual | Sin variables adicionales | Suma RabbitMQ 4.4 con volumen y [su panel](#panel-de-rabbitmq-en-local) al entorno local. Mantener este interruptor en todas las copias necesarias mientras haya trabajo asignado. |

Para ensayar el corte manual de archivos desde cero, iniciar el entorno aislado con el corte automático apagado. Ejecutar desde la raíz del back sin otro AppHost del mismo proyecto en ejecución.

```powershell
$env:FileDispatch__Sandbox = 'true'
$env:FileDispatch__LocalCutover = 'false'
try {
    aspire run --apphost src/ArquitecturaBaseMultitenant.AppHost --detach
} finally {
    Remove-Item Env:FileDispatch__Sandbox
    Remove-Item Env:FileDispatch__LocalCutover
}
```

Al terminar, detener las altas, conciliar y ejecutar `aspire stop --apphost src/ArquitecturaBaseMultitenant.AppHost`. La ruta se conserva al reiniciar la API sobre la misma base. El entorno aislado crea recursos nuevos al reconstruir el AppHost.

**Corte manual.** Con `FileDispatch__LocalCutover=false`, configurá las [rutas adicionales](#rutas-adicionales-en-laboratorio) y verificá que el conjunto de copias cubra todas las familias instaladas. Mantené el ingreso cerrado hasta completar el corte. Un consumidor también puede necesitar publicar un relevo en otra familia. Una pausa afecta la selección de rutas nuevas y deja intactos los encargos anteriores, incluso los rescates de archivos con historial.

**Alcance de los nombres.** Las claves `FileDispatch`, las conexiones `file-*` y los roles `file_*` corresponden a todas las colas. Se conservan para las instalaciones locales existentes, igual que el nodo `file-broker@localhost`: ahí están guardadas las colas. En pantalla se ven como `rabbitmq`. El [plan de E10](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/docs/plans/trabajos-de-fondo/10-mensajeria/plan.md#condiciones-de-salida-a-producción) prevé migrarlos junto con los secretos y permisos.

**Configuración del host.** `FileDispatch:Enabled` se lee al iniciar la API. Si está activo requiere `FileDispatch:Origin` y tres cadenas de conexión. `file-publisher` y `file-receiver` deben apuntar al mismo servidor, puerto y base que la aplicación con roles propios `file_publisher` y `file_receiver`, sin multiplexación. `file-broker` contiene la URI AMQP con credenciales. Configurar los secretos fuera del repositorio. Al iniciar se valida acceso al origen de ambos roles. En desarrollo, [la preparación local](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Infrastructure/Queues/DispatchDevelopment.cs) crea los roles y las colas para el origen `local` en loopback. Fuera de Development se requiere aprovisionamiento previo con cuentas separadas y permisos mínimos. Limitá los roles mediante políticas al origen autorizado. El publicador necesita `SELECT (family, origin, rabbit)` sobre `dispatch.routes` para comprobar la activación. No trasladar la cuenta de creación de colas de Aspire al despliegue.

En la base local, el rol `file_publisher` usa [`client_connection_check_interval`](https://www.postgresql.org/docs/18/runtime-config-connection.html#GUC-CLIENT-CONNECTION-CHECK-INTERVAL) de 30 segundos. PostgreSQL en Linux comprueba el cierre del socket mientras espera el bloqueo. No ejecuta SQL adicional. El plazo depende de que el sistema operativo detecte el corte de la conexión. En E10 comprobar el soporte y el ajuste por rol antes de desplegar.

Cada publicador mantiene una sesión directa de PostgreSQL y puede abrir una conexión AMQP de publicación cuando detecta trabajo. Presupuestá hasta una por réplica habilitada. Cada suscripción habilitada usa una conexión AMQP y el paralelismo de su cola. Los receptores de la copia comparten el pool de PostgreSQL. Cada aviso puede generar una comprobación por copia. El turno exclusivo del origen dura una página. La generación avanza por página no vacía. Para recuperar un broker usá los scripts actualizados que comprueban también las sesiones en reposo (`dispatch-online:`). Al apagar, dejar terminar el cierre de las entregas y la escritura de confirmaciones. Antes de retirar la última copia revisar las obligaciones abiertas, incluso después de pausar las altas. La preparación no agrega verificaciones periódicas a la API.

### Panel de RabbitMQ en local

Al iniciar el AppHost, en Aspire aparece el recurso `rabbitmq` y en Docker, el contenedor `arquitecturabase-multitenant-rabbitmq`.

1. Abrí **Panel de RabbitMQ** desde ese recurso o entrá en `http://localhost:15672`. Solo responde en tu PC.
2. Ingresá con el usuario `guest` y la clave del parámetro `file-broker-password`, que está en la página de Aspire.
3. En **Queues and Streams** mirá los mensajes que esperan y las escuchas de cada cola. Las `failed.*` guardan los rechazados.

Usalo para mirar. Desde ahí se pueden borrar colas y mensajes, y la aplicación no se entera. Fuera de desarrollo no existe.

**Si ya tenías el entorno armado,** borrá una vez, con la aplicación cerrada, el contenedor viejo `file-broker-…`. Las colas y los mensajes están en el volumen y se conservan. No los dejes prendidos a la vez: usarían los mismos datos.

## Ensayo de activación y reversión de archivos

**Solo en una base descartable.** La API elige la ruta en la transacción de negocio. El publicador y el receptor de RabbitMQ deben estar habilitados antes del cambio. La salud de la API por sí sola no valida el transporte.

**Dos versiones en local.** Usar la misma base, el mismo origen, Redis, RabbitMQ y un directorio de archivos compartido. Identificar las copias por su nombre de aplicación. Una versión anterior puede respetar la ruta al escribir y carecer de publicador y receptor. Con esa combinación, una sola copia nueva deja el transporte sin relevo. Para probar el relevo, reemplazar la copia anterior por otra con el transporte habilitado. Confirmar dos consumidores y un titular. Con el broker detenido y un lote pendiente, interrumpir al titular, restablecer el broker y exigir el cierre del lote por el sucesor sin generar otra alta.

1. Confirmar que todas las versiones que escriben respetan `dispatch.routes`. Verificar las colas quorum `dispatch.files` y `failed.files`, las credenciales separadas de ejecución, publicación y recepción, un publicador titular, suscripciones conectadas y una entrega de prueba de extremo a extremo en el entorno aislado.
2. Inventariar los archivos por ID y organización. En una base histórica revisar antes del corte la salida, la entrada (incluidos los `Scheduled`), las tablas de la cola y los fallidos. En RabbitMQ mirar listos, diferidos, en curso y fallidos. Usar la consulta de eventos de la sección siguiente para distinguir pendientes del outbox, confirmados y efectos terminados. Conciliar cualquier diferencia antes de cambiar la ruta.
3. Leer el estado con el origen asignado al ensayo. Si la consulta no devuelve exactamente una fila, frenar. Para la orden usar la generación de **la ruta**, independiente de la del publicador.

```sql
SELECT current_database() AS db, o.origin, o.lineage_id, r.generation, r.rabbit
FROM dispatch.routes r JOIN dispatch.dispatch_owner o
  ON r.origin IS NULL OR r.origin = o.origin
WHERE r.family = 'files' AND o.origin = '<origen>';
```

4. Usar una sesión operativa separada con permiso para crear tablas temporales, uso del esquema, lectura de la ruta y actualización de sus columnas `generation`, `rabbit` y `origin`. La lectura de `origin` y `lineage_id` del titular requiere también una política de lectura que deje ver el origen bajo RLS. No dar estos permisos de cambio a la API ni al transporte. Cargar una sola orden con los valores inventariados y destino explícito `rabbitmq` o `pause`. Ejemplo desde la raíz del repositorio en una sesión nueva de psql.

```sql
\set ON_ERROR_STOP on
BEGIN;
CREATE TEMP TABLE file_cutover ON COMMIT DROP AS
SELECT '<base>'::text AS db, '<origen>'::text AS origin, '<linaje>'::uuid AS lineage_id,
       '<generacion_de_ruta>'::bigint AS generation, '<destino>'::text AS target;
\i scripts/despliegue/cambiar-ruta-archivos.sql
COMMIT;
```

5. Verificar la nueva generación con la misma consulta y, solo al activar, producir un lote de prueba. El [script](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/scripts/despliegue/cambiar-ruta-archivos.sql) rechaza órdenes vencidas o repetidas. Si hay error, ejecutar `ROLLBACK` y revisar el inventario. Ante un corte de conexión durante el commit, consultar la ruta antes de decidir. Nunca reenviar la orden con la generación siguiente a ciegas.
6. Para pausar, seguir el [procedimiento de pausa y reanudación](#escuchas-de-wolverine-y-reversión-en-el-corte-local). Mantener el historial hasta conciliar bajas, bytes y efectos. No copiar pendientes entre colas ni deshacer migraciones. Reservar la recuperación manual para pérdida comprobada del broker.
7. **Antes de apagar la última copia con RabbitMQ**, verificar que el outbox no tenga publicaciones pendientes ni cuarentenas y que cada entrega, incluso la diferida, tenga su efecto conciliado. Comprobar también los fallidos en el broker. Una cola vacía puede ocultar un lote sin publicar. Si se retiró la última copia antes de tiempo, levantar una compatible con el mismo origen y almacenamiento, manteniendo el ingreso cerrado.

**Cierre del ensayo.** Conciliar los IDs con las bajas físicas, los efectos y las confirmaciones. Una lectura inmediata de los contadores puede mostrar datos anteriores. Tras cerrar los adaptadores de prueba, verificar que no queden entregas listas, diferidas ni sin confirmar y revisar la cola de fallidos. Si falta un efecto o los estados no coinciden, investigar antes de reabrir encargos. Hacer estas lecturas solo durante la intervención.

## Rutas adicionales en laboratorio

Con copias de distinta configuración, mantené al menos una que escuche `work` con `WhatsApp__ProcessInboundInBackground=true` para procesar los avisos de Flow y de chats en espera. Para pausar solo el consumo de archivos en una copia usá `Queues__FileWorkerEnabled=false`. La publicación sigue activa. Al cambiar estas opciones reiniciá la copia.

Aspire prepara las colas auxiliares al suscribirse a `work`. En E10, antes de mezclar perfiles, aprovisioná `dispatch.work.whatsapp.resend-lost-flow-reply` y `dispatch.work.whatsapp.check-waiting-notices` como quorum durables con la misma política que `dispatch.work` y destino de fallidos `failed.work`. Permití publicar en ellas a todas las copias que consumen `work` y leerlas a las que procesan WhatsApp. Conservá el mismo origen y las diez familias de PostgreSQL. Actualizá primero una copia habilitada y retirala solo después de vaciar las auxiliares o dejar otra habilitada. Una versión anterior desconoce esas colas y no respeta ambos interruptores.

Usar una base descartable con `QueueDispatchRoutes` y `DispatchTurnReservations`. Ninguna ruta cambia al aplicar las migraciones. El script para archivos sigue siendo independiente. Mantener dos copias compatibles con los modelos de mensaje y el esquema durante la prueba de relevo.

1. Inventariar el historial, las entregas de RabbitMQ y las reservas de negocio, incluidos los programados. Drenar o conciliar los turnos de Redis antes del primer cambio. Retirar los escritores que no respeten la ruta y actualizar los lectores antes de emitir `forms.resume-activation`.
2. Configurar `FileDispatch__Enabled=true` y `FileDispatch__AdditionalQueues` con las colas requeridas separadas por comas. Con todos los módulos usar `formpublications,forms,whatsapptranscription,whatsapp,work,whatsappassistant,assistant,outbox,whatsappinbound,helpdesk`. La suscripción a `files` es implícita. Respetar también los interruptores del módulo. Los recursos locales se preparan en Development. En otro ambiente revisar permisos, topología quorum y colas de fallidos antes de conectar. Para Soporte crear `dispatch.helpdesk` y `failed.helpdesk`. Al menos una copia con Soporte configurado debe tener `Helpdesk__SyncWorkerEnabled=true`.
3. Verificar consumidores conectados y un publicador titular para ese origen. Verificar el linaje contra la base esperada. Con cada familia por separado y los valores leídos de `dispatch.routes` y `dispatch.dispatch_owner`, reemplazar los marcadores del ejemplo. Los destinos permitidos son `rabbitmq` y `pause`.

```sql
\set ON_ERROR_STOP on
BEGIN;
CREATE TEMP TABLE queue_cutover ON COMMIT DROP AS
SELECT '<base>'::text AS db, '<origen>'::text AS origin, '<linaje>'::uuid AS lineage_id,
       '<cola>'::text AS family, '<generacion_de_ruta>'::bigint AS generation, '<destino>'::text AS target;
\i scripts/despliegue/cambiar-ruta-cola.sql
COMMIT;
```

4. Confirmar generación, origen y estado por familia. Con todas las rutas activas reiniciar la API, producir un caso identificable y observar el efecto final. Si falla la orden, revertir la transacción. Si se pierde la conexión, leer el estado antes de repetir.
5. Si hace falta interrumpir las altas, aplicar la pausa con la nueva generación. Conservar las marcas de turnos de PostgreSQL. Al reanudar comprobar el relevo entre copias y los efectos en destino.

El disparo `whatsapp.trigger-broadcast` y las dos revisiones de difusiones, `whatsapp.check-broadcasts` y `whatsapp.recheck-broadcasts`, usan la ruta de `whatsapp`. Si la base ya tiene esa ruta en RabbitMQ, la migración activa los disparos nuevos al aplicarse. Preparar previamente consumidores compatibles con revisión, vencimiento y recuperación por destinatario. Conciliar los avisos históricos de inicio y cierre con la versión de drenaje antes del corte. Usar datos de prueba y canales simulados. Comprobar que una difusión vencida quede pausada y verificar las aceptaciones individuales antes de reprogramar.

### Pérdida de las colas con publicaciones confirmadas

Un reinicio con disco íntegro conserva los diferidos. Si se reemplaza el broker por uno vacío, el publicador retoma los registros sin publicar. Los que ya tienen `published_at` quedan fuera de esa selección, incluso si todavía no hay efecto. Una cola vacía no demuestra que se haya completado el trabajo.

1. Aislar el broker anterior y detener todas las copias del transporte del origen. Conservar PostgreSQL, linaje, generaciones y reservas. Distinguir pérdida confirmada de una desconexión temporal.
2. Inventariar por origen, cola, contrato, revisión y organización. Cruzar `dispatch.dispatch_events` con `dispatch.dispatch_effects` por `origin`, `effect_key` y `revision`. Contrastar cada ID con los pendientes de negocio, los vencimientos y los fallidos. Mantener aparte las reservas, los resultados inciertos y las entregas en revisión.
3. Para archivos, seguir el [procedimiento de archivos](#recuperación-manual-de-archivos-si-se-pierde-rabbitmq). Para las otras nueve familias usar el inventario de abajo. Conservar los mecanismos existentes hasta validar cada circuito de negocio en destino (E10). No borrar marcas de publicación en bloque ni repetir llamadas a proveedores por la sola ausencia de un efecto.

### Recuperación manual de las nueve colas adicionales

Usar solo ante pérdida comprobada del broker con PostgreSQL íntegro y la misma identidad de origen. Con disco íntegro, restablecer la conexión y verificar el relevo. Con una restauración de PostgreSQL o posible divergencia de linaje, detener el procedimiento. No ejecutarlo por calendario.

1. Aislar el broker perdido y retirar sus credenciales. Detener receptores, publicadores, suplentes y escritores. Aplicar `pause` a cada familia afectada con la generación vigente antes del inventario. Preparar las colas y permisos del broker nuevo. Mantener el mismo origen y linaje. Conservar el historial de fallidos por separado.
2. Elegir por ID los avisos que necesitan una nueva entrega. Contrastar los resultados con las filas de negocio y, cuando corresponda, con el proveedor. Un mensaje en RabbitMQ representa una referencia al evento. La recuperación nunca crea otro evento de negocio. Conservar los vencimientos y las reservas propias de cada ítem.

| Familias | Comprobación antes de autorizar |
|---|---|
| `outbox`, `whatsappinbound` | Conciliar la salida o el webhook por ID. Una señal puede drenar varios ítems. Conservar aceptaciones, bajas, vigencia y resultados inciertos. |
| `forms`, `whatsapp`, `whatsappassistant`, `whatsapptranscription` | Distinguir turnos por organización y carril de mensajes individuales. Verificar vigencia del turno y sus ítems. Para una difusión recuperar solo el aviso. Comprobar revisión, ventana y estado de cada destinatario. Nunca volver a enviar una aceptación incierta para vaciar la cola. Los avisos de las difusiones y los retiros de formularios ya marcados se vuelven a dejar solos al arrancar y al volver RabbitMQ: este camino es para no esperar, o para un cambio de formulario que se perdió antes de que alguien lo mirara. |
| `helpdesk` | Recuperar el turno `helpdesk.sync-requests` de la organización. Al arrancar y cuando vuelve RabbitMQ se retoman pedidos pendientes. La última revisión publicada prevalece. |
| `assistant`, `formpublications`, `work` | Revisar el turno de IA, publicación, aviso o respuesta específica. Ante una posible llamada ya realizada, conciliar el resultado antes de autorizar. Los avisos de bajas, invitaciones, credenciales, tope del Asistente y chats esperando (`identity.process-account-deletion`, `invitations.check-expiries`, `integrations.check-credential-expiries`, `assistant.recheck-budget-alerts`, `whatsapp.check-waiting-notices`) se vuelven a dejar solos al arrancar y al volver RabbitMQ: este camino es para no esperar. |
| `files`, contrato `assistant.delete-released-files` | Lo vuelve a pedir la limpieza diaria del Asistente. Repetirlo no borra de más: solo saca lo que ya se soltó. El borrado común de archivos tiene [su procedimiento](#recuperación-manual-de-archivos-si-se-pierde-rabbitmq). |
| Exportación de la cuenta | Sin organización en ambos casos. Para `identity.prepare-data-export` en `files`, reponer la señal solo para pedidos pendientes tras confirmar la pérdida. La cola común controla los intentos. Un pedido fallido requiere una solicitud nueva del titular. Para `identity.expire-data-export` en `work`, conservar la hora de vencimiento. No volver a mandar el correo ni crear otro pedido. |

3. En una misma sesión administrativa de la base verificada, cargar de 1 a 100 IDs revisados. El ejemplo captura las versiones de las filas sin mostrar cuerpos. Comparar la cantidad, el origen, el linaje, la generación del titular y las rutas con el inventario de la intervención. Guardar el listado fuera del repositorio. Si falta un ID o hay un resultado dudoso, detenerse.

```sql
\set ON_ERROR_STOP on
CREATE TEMP TABLE queue_recovery AS
SELECT current_database() AS db,o.origin,o.lineage_id,o.generation,r.generation AS route_version,
       e.queue,e.contract,e.tenant_id,e.event_id,e.xmin::text AS event_version,f.xmin::text AS effect_version
FROM unnest(ARRAY['<evento>']::uuid[]) AS selected(id)
LEFT JOIN dispatch.dispatch_events e ON e.event_id=selected.id
LEFT JOIN dispatch.dispatch_owner o ON o.origin=e.origin
LEFT JOIN dispatch.routes r ON r.origin=e.origin AND r.family=e.queue
LEFT JOIN dispatch.dispatch_effects f ON f.origin=e.origin AND f.effect_key=e.effect_key AND f.revision=e.revision;
TABLE queue_recovery;
```

4. Con las copias aún detenidas ejecutar el [script de recuperación](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/scripts/despliegue/recuperar-colas.sql) en una transacción breve. Si cambió el inventario, hay una reserva vigente, un resultado terminal o un efecto en revisión, excluirlo y conciliarlo aparte. Para una entrega interrumpida en `sending` se exige reserva vencida y un contrato explícitamente admitido por el script. Se incluyen los turnos, las señales de drenaje y los contratos con política `Retry` o `RetryThenClose`, que el script enumera. Para `identity.notify-account-recovery`, `identity.process-account-deletion`, `assistant.recheck-budget-alerts` y `whatsapp.recheck-waiting-notices` se exige la cola `work` sin organización. Para `whatsapp.sync-templates` y `whatsapp.check-flow-deprecation` se exige la cola `whatsapp`, y también para las dos revisiones de difusiones: `whatsapp.check-broadcasts` con su organización y `whatsapp.recheck-broadcasts` sin ninguna. Conservá el aviso original por cuenta o con `OperationId` y recuperalo solo con lectores compatibles. Recuperar la señal no autoriza a repetir una operación en Meta. El receptor conserva el presupuesto de intentos y, cuando corresponde, ejecuta solo el cierre. Un ID inválido aborta todo el lote.

```sql
BEGIN;
\i scripts/despliegue/recuperar-colas.sql
SELECT e.event_id,e.published_at,e.published_by,e.delivery_at,e.attempts
FROM dispatch.dispatch_events e JOIN pg_temp.queue_recovery i USING (origin,event_id);
-- Confirmar con COMMIT solo si coinciden los IDs y ambas marcas de publicación son nulas.
-- Ante dudas ejecutar ROLLBACK.
```

5. Verificar el nuevo broker y reactivar las rutas con `rabbitmq` y su generación actual, todavía sin ingreso externo. Arrancar una copia compatible en modo manual y comprobar por ID la nueva confirmación, el efecto, los resultados de negocio y los diferidos. El publicador lee al tomar el control. Antes de restablecer las altas, revisar también fallidos, cuarentena y resultados inciertos. Cerrar la sesión administrativa para descartar el inventario temporal.

### Conciliación de una señal de salida agotada

Si aparece el evento de log `3410`, buscar el efecto en `dispatch.dispatch_effects` y la referencia en `failed.outbox`. El aviso puede haber fallado por otro motivo o una nueva señal puede haber conciliado ya las reservas. Conservar el historial. Usar el [script de conciliación](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/scripts/despliegue/conciliar-salida.sql) solo si la ruta sigue en RabbitMQ, el bloqueo ya terminó y queda una reserva vencida. La operación despierta **todos los canales y organizaciones** del drenaje. La reserva elegida acredita trabajo pendiente y no limita el alcance.

1. Con el rol de mantenimiento, contrastar el origen, linaje, versiones, vigencia y resultados con las filas de negocio y las aceptaciones del proveedor. Revisar también el resto de las salidas listas. Un resultado incierto requiere conciliación con el proveedor antes de plantear un reenvío. Si falta autorización para el drenaje global o el linaje es dudoso, detenerse.
2. En una sesión exclusiva de `psql` desde la raíz del back, cargar las variables `evento` y `salida` con los UUID investigados. Obtener una sola fila y revisar sus valores antes de aprobar. La señal agrupa trabajo y no tiene relación uno a uno con esa salida.

```sql
\set ON_ERROR_STOP on
CREATE TEMP TABLE outbox_recovery AS
SELECT current_database() AS db, o.origin, o.lineage_id, o.generation, r.generation AS route_version,
       e.event_id, e.xmin::text AS event_version, f.xmin::text AS effect_version, false AS all_channels,
       m."Id" AS message_id, m."TenantId" AS tenant_id, m."LeaseId" AS lease_id, m."Channel" AS channel
FROM dispatch.dispatch_events e JOIN dispatch.dispatch_effects f USING(origin,effect_key,revision)
JOIN dispatch.dispatch_owner o USING(origin)
JOIN dispatch.routes r ON r.family=e.queue AND r.origin=o.origin
JOIN platform."OutboxMessages" m ON m."Id"=:'salida'::uuid
WHERE e.event_id=:'evento'::uuid AND e.queue='outbox' AND f.status='failed';
TABLE pg_temp.outbox_recovery;
```

3. Solo con la aprobación registrada, en la misma sesión y sin regenerar el manifiesto, ejecutar una vez.

```sql
BEGIN;
UPDATE pg_temp.outbox_recovery SET all_channels=true;
\i scripts/despliegue/conciliar-salida.sql
COMMIT;
DROP TABLE pg_temp.outbox_recovery;
```

4. Si se rechaza la solicitud, cancelar la transacción y revisar el estado actual. El ID nuevo es estable por evento original. Ante una desconexión comprobar el commit por ese ID antes de volver a intervenir. El log de solicitud por sí solo no confirma el commit. Comprobar la publicación y el efecto `done` del aviso nuevo, el original en `failed`, la reserva despejada y el resultado individual de cada salida. La aceptación por el proveedor no acredita entrega al teléfono. Las salidas `Uncertain` siguen en revisión. Conservar ambos IDs en el registro de intervención.

## Recuperación manual de archivos si se pierde RabbitMQ

Aplicable únicamente al borrado común de la familia `files` con PostgreSQL íntegro y pérdida confirmada de las colas. Los archivos del Asistente (`assistant.delete-released-files`) y la preparación de copias (`identity.prepare-data-export`) van en la misma cola y se reponen con el [procedimiento de las colas adicionales](#recuperación-manual-de-las-nueve-colas-adicionales). Un día después de cuando se esperaba, la app vuelve a pedir sola cada borrado perdido, al arrancar, al volver RabbitMQ o en la pasada diaria. Este procedimiento es para no esperar. Un reinicio con disco conservado usa el relevo normal. Pausar la ruta de altas mantiene el historial de los archivos anteriores. Nunca ejecutar este procedimiento como tarea periódica.

1. Aislar el broker perdido y revocar el acceso de los procesos anteriores. Detener los escritores, las suscripciones y los publicadores del origen, incluidos suplentes. Aplicar `pause` a la ruta `files` y comprobar `rabbit=false` con el origen asignado. Si queda alguna copia antigua activa, frenar.
2. Preparar el broker vacío con sus permisos, las colas quorum `dispatch.files` y `failed.files`, rechazo al llenarse y transferencia a fallidos al menos una vez. Verificar publicación, consumo y diferidos en un entorno aislado. Inventariar también los fallidos en el respaldo o registro operativo. El outbox no reconstruye el contenido perdido de una cola de fallidos.
3. Contrastar cada ID con su última revisión, miembros, organización, archivos liberados y efectos antes de autorizarlo. Guardar el manifiesto y la generación observada fuera del repositorio. Ejemplo de inventario de **solo lectura** para el origen elegido.

```sql
SELECT o.origin, o.lineage_id, o.generation, e.route_generation, e.published_by,
       e.event_id, e.revision, e.tenant_id,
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

5. El [script](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/scripts/despliegue/recuperar-archivos.sql) exige el origen, linaje y generación correctos. Solo reabre publicaciones confirmadas del contrato v1 sin efecto, en estado `ready` o con reserva de borrado vencida. Conserva los IDs, las fechas, los intentos, las revisiones y la ruta. Un ID repetido, inválido o inelegible aborta todo el grupo. Los eventos sin publicar siguen en el outbox. Esperar las reservas vigentes y conciliar la cuarentena por separado. Los fallidos, los casos en revisión, las reservas vencidas y los perdidos hace más de un día los vuelve a pedir `files.safety-net` mientras a cada archivo le queden rescates. Si ya emitió otra revisión, el script rechaza el evento anterior.
6. Con el ingreso cerrado, reactivar `files` con `rabbitmq` y la generación actual. Arrancar publicador y receptor compatibles contra el broker nuevo. El publicador lee al adquirir la titularidad. Verificar por ID la publicación, el estado de negocio y los archivos restantes antes de volver a habilitar altas. Mantener aislado el broker anterior. Este procedimiento no autoriza repetir envíos de WhatsApp, correo o IA.

## Cómo se aplican las migraciones hoy

**En Development** lo hace la Api al arrancar, antes de atender (`DatabaseBootstrapExtensions.BootstrapAsync`):

1. Crea o actualiza `mt_owner` y `mt_app` con las contraseñas del AppHost, y le quita a `mt_app` cualquier pertenencia a otro rol.
2. Crea `appdb` con dueño `mt_owner` y collation ICU `es-AR`. Si ya existe con otra collation y está vacía, la recrea; si tiene tablas, frena.
3. Aplica las migraciones de EF como `mt_owner`.
4. Instala el esquema `hangfire`.
5. Siembra los datos de referencia.
6. Corre `RuntimeRoleValidator` sobre la conexión de `mt_app`.

**Fuera de Development no se aplica nada.** La Api solo corre `RuntimeRoleValidator`, que exige el rol correcto, la collation ICU `es-AR` y los esquemas `hangfire` y `messaging` con sus permisos. Sobre una base nueva, la Api no arranca (`background_schema_grants`).

Para crear una migración nueva, seguí la [guía de migración](/guides/migracion): se genera con `dotnet ef migrations add` y tiene que convivir con la versión anterior de la Api.

## El migrador planeado (B11)

Todavía no existe. El plan ([arranque y copias §2](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/docs/plans/despliegue/10-arranque-y-copias/plan.md)) define:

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

**Qué se respalda:** la base, los archivos privados ([Archivos](/despliegue/archivos)) y la configuración que no es secreta. Las claves y los certificados se guardan aparte, en el gestor de secretos. Un backup de la base no trae los bytes de los archivos ni el PFX de Data Protection, y sin ese PFX lo cifrado de la base no se lee: el contenido de los chats de WhatsApp, por ejemplo, sale vacío y sin error ([Identidad y certificados](/despliegue/identidad-y-certificados)). Redis no se respalda: se reconstruye solo.

**Ensayar una restauración** en un ambiente aislado: recrear los roles y la base ICU `es-AR`, restaurar como `mt_owner` y comprobar que la Api arranca como `mt_app` (pasa `RuntimeRoleValidator`); cargar el anillo y los certificados; reponer los archivos que la base nombra, y comprobar el aislamiento entre organizaciones. Durante el ensayo no se manda nada a destinatarios reales.

**Una restauración real** arranca la primera vez con el trabajo de fondo apagado, porque una Api sobre una copia restaurada vuelve a mandar lo que en ese momento estaba pendiente. Los interruptores son de cada copia, no de cada organización:

| Interruptor | Qué apaga en esa copia |
|---|---|
| `FileDispatch:Enabled=false` y `FileDispatch:LocalCutover=false` | el publicador y los receptores de RabbitMQ. Frena también las bajas de cuenta, los vencimientos y los demás [avisos con fecha](/architecture/trabajos-de-fondo#avisos-con-fecha). Al prenderlo salen los atrasados: antes de ese paso, conciliar las bajas. Aislar también las credenciales y evitar escrituras de negocio hasta conciliar el origen restaurado |
| `Messaging:Outbox:DrainInBackground=false` | la entrega de la cola de salida: correos y mensajes de WhatsApp |
| `WhatsApp:ProcessInboundInBackground=false` | la entrada de WhatsApp, las difusiones, los avisos de espera y los chequeos de Flow |
| `Assistant:TurnWorkerEnabled=false` | los turnos del asistente |
| `Forms:PublicationWorkerEnabled=false` | las publicaciones de formularios |

Las limpiezas de Hangfire, incluida la revisión diaria de archivos, no tienen interruptor y corren igual. Antes de prender todo, se comprueba el ingreso, la lectura de un dato cifrado, el texto de un chat y la descarga de un archivo. Una restauración no puede reactivar exportaciones vencidas, cuentas dadas de baja ni enlaces revocados: antes de prender RabbitMQ y de abrir el acceso, se concilian las bajas y purgas posteriores al punto restaurado, y no se usa un backup para reconstruir datos personales ya borrados dentro de la aplicación.

## Qué pasa si falta

Sin `ConnectionStrings:appdb` la Api no arranca; con un rol privilegiado, otra collation o sin los esquemas de fondo, `RuntimeRoleValidator` frena con la lista de violaciones ([Qué frena el arranque](/despliegue/arranque)). Si la base se cae con la Api andando, `/health` responde 503 por el chequeo `postgres`.

## Dónde está en el código

- [`DatabaseBootstrapExtensions.cs`](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Infrastructure/Persistence/DatabaseBootstrapExtensions.cs) y [`RuntimeRoleValidator.cs`](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Infrastructure/Persistence/Rls/RuntimeRoleValidator.cs).
- [`HangfireSchemaInstaller.cs`](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Infrastructure/Scheduling/HangfireSchemaInstaller.cs).
- [`DatabaseConnections.cs`](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Infrastructure/Persistence/DatabaseConnections.cs) y [`DatabasePoolOptions.cs`](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Application/Configuration/Background/DatabasePoolOptions.cs).
- Las migraciones, en [`Persistence/Migrations`](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Infrastructure/Persistence/Migrations).
