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

## Arranque de la cola de archivos en Aspire

El AppHost de desarrollo incluye RabbitMQ. Con `FileDispatch:LocalCutover=true` (predeterminado del AppHost) la API declara las colas del catálogo instalado y activa las rutas iniciales de generación 1 sin origen después de preparar el broker y validar los roles. Solo se admite en Development con recursos locales. El cambio de las rutas iniciales se confirma en una transacción. Un reinicio conserva una ruta revertida. Si falta una familia o tiene otro origen, falla el arranque. La API fuera del AppHost conserva el corte manual por base.

Con todos los módulos, las diez familias pasan a RabbitMQ para las nuevas entregas en una base inicial. El disparo de difusión sigue la ruta de WhatsApp desde la migración `BroadcastDispatchRoute`. El modo de drenaje de Wolverine permite completar el trabajo anterior y los archivos históricos sin revisión en RabbitMQ. Conservar su infraestructura hasta completar el drenaje y la reversión. Al pasar una instalación existente, detener los productores de versiones anteriores al soporte de marcas duraderas antes del primer corte. Mantener consumidores habilitados para todas las familias.

### Escuchas de Wolverine y reversión en el corte local

Por defecto, el AppHost local arranca la API sin el entorno de ejecución de Wolverine, sus agentes ni el muestreo periódico de su cola de errores. El control de errores de las nuevas entregas corresponde a RabbitMQ y al registro de efectos en PostgreSQL. La API comprueba el inventario en la misma transacción que activa las rutas iniciales. Si una familia instalada necesita Wolverine, se revierte esa activación y la API se detiene antes de aceptar pedidos. Una ruta antigua detectada después del arranque aborta la transacción que intenta usarla.

**Drenaje local con datos anteriores.** Conservá la base y el broker. Iniciá el AppHost con `FileDispatch__DrainLegacy=true` y el corte local habilitado. El aviso de arranque identifica las familias que requieren atención. Conciliá el trabajo anterior, incluidos los mensajes diferidos y fallidos. Comprobá que todas las rutas instaladas estén en RabbitMQ. Detené el AppHost, quitá la variable y reiniciá. El modo de drenaje mantiene los agentes internos de Wolverine mientras esté habilitado, incluso si ya no quedan escuchas.

En modo de drenaje, la API puede omitir las escuchas de `files`, `work`, `outbox`, `assistant`, `forms`, `formpublications`, `whatsapp`, `whatsappassistant`, `whatsappinbound` y `whatsapptranscription` si la ruta local está en RabbitMQ. Una familia nueva conserva su escucha hasta revisar sus productores.

Una entrega inmediata o programada, un sobre entrante sin finalizar, uno saliente o un fallo sin archivar o marcado para reenvío mantiene la escucha de la familia. Una identidad desconocida en las bandejas compartidas conserva todas. Se respetan las opciones de consumo de cada copia. Tras drenar, la escucha se retira en el siguiente arranque. No hay una consulta periódica para decidirlo.

Para `files`, el mismo inventario comprueba las bajas de Plataforma y de todas las organizaciones. Mientras exista una baja con rescates disponibles sin historial de RabbitMQ para ese archivo y su dueño, se mantiene la escucha. Incluye las que esperan el primer rescate o una fecha futura. El rescate incrementa el contador antes de elegir la ruta. La vista `dispatch.file_history` reconoce tanto el envío individual anterior como cada integrante de un lote. Un archivo agotado sin sobre queda para revisión manual. No se cambia el transporte de una baja ni se reinicia su contador.

Para volver a Wolverine en la misma base local, pausá el ingreso, detené las réplicas del corte automático y verificá el inventario de ambos transportes. Conservá la base y el broker. Ejecutá el [cambio de archivos](../../scripts/despliegue/cambiar-ruta-archivos.sql) o el [cambio de otra familia](../../scripts/despliegue/cambiar-ruta-cola.sql) con la generación vigente. Reiniciá las API con `FileDispatch__DrainLegacy=true` y comprobá las entregas en ambos transportes antes de reabrir el ingreso. El modo de drenaje respeta la generación revertida y vuelve a abrir esa escucha. RabbitMQ sigue drenando los mensajes anteriores.

La sesión de publicación de cada copia, también la suplente, mantiene un bloqueo compartido por escucha retirada. Ambos scripts rechazan la reversión si detectan alguno. La protección dura mientras existe la sesión. Si una ruta cambió durante una desconexión, la API se detiene al detectarlo al reconectar y necesita reiniciarse. No modificar las rutas a mano ni interpretar la ausencia del bloqueo como inventario completo.

### Calendario y modos del AppHost

En este perfil Hangfire deja de registrar `whatsapp.chat-media-rescue` y `whatsapp.turn-rescue`. Al arrancar cada copia hace una pasada de recuperación, incluida la programación futura. Una réplica anterior aún puede mantener los horarios compartidos. La decisión de revisión ante intentos agotados y la recuperación manual del broker siguen vigentes.

| Modo | Cómo habilitarlo antes de iniciar el AppHost | Recursos |
|---|---|---|
| Aislado | `FileDispatch__Sandbox=true` | API real en Development, PostgreSQL con 35 plazas de usuario y estadísticas de sentencias, Redis y RabbitMQ en puertos propios. Sin front ni túnel. Datos descartables y almacenamiento en una carpeta temporal del ensayo. Incompatible con el recorrido E2E aislado. |
| Desarrollo habitual | Sin variables adicionales | Suma RabbitMQ 4.4 con volumen al entorno local. Mantener este interruptor en todas las copias necesarias mientras haya trabajo asignado. |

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

Al terminar, volver las altas a Wolverine, conciliar y ejecutar `aspire stop --apphost src/ArquitecturaBaseMultitenant.AppHost`. La ruta se conserva al reiniciar la API sobre la misma base. El entorno aislado crea recursos nuevos al reconstruir el AppHost.

**Vuelta al calendario anterior.** Seguí el procedimiento de reversión por familia antes de volver a habilitar los rescates. Con `FileDispatch__LocalCutover=false` vuelven los dos horarios y la selección por `FileDispatch__AdditionalQueues`. Mantener esa lista completa para drenar los avisos ya publicados y las entregas futuras. Usar `FileDispatch__Enabled=false` únicamente si la base no tiene rutas para RabbitMQ ni obligaciones abiertas.

**Configuración del host.** `FileDispatch:Enabled` se lee al iniciar la API. Si está activo requiere `FileDispatch:Origin` y tres cadenas de conexión. `file-publisher` y `file-receiver` deben apuntar al mismo servidor, puerto y base que la aplicación con roles propios `file_publisher` y `file_receiver`, sin multiplexación. `file-broker` contiene la URI AMQP con credenciales. Configurar los secretos fuera del repositorio. Al iniciar se valida acceso al origen de ambos roles. En desarrollo, [la preparación local](../../src/ArquitecturaBaseMultitenant.Infrastructure/Queues/FileDispatchDevelopment.cs) crea los roles y las colas para el origen `local` en loopback. Fuera de Development se requiere aprovisionamiento previo con cuentas separadas y permisos mínimos. Mantener el publicador limitado por política a los eventos de archivos del origen. No trasladar la cuenta de creación de colas de Aspire al despliegue.

En la base local, el rol `file_publisher` usa [`client_connection_check_interval`](https://www.postgresql.org/docs/18/runtime-config-connection.html#GUC-CLIENT-CONNECTION-CHECK-INTERVAL) de 30 segundos. PostgreSQL en Linux comprueba el cierre del socket mientras espera el bloqueo. No ejecuta SQL adicional. El plazo depende de que el sistema operativo detecte el corte de la conexión. En E10 comprobar el soporte y el ajuste por rol antes de desplegar.

El titular mantiene una sesión directa de PostgreSQL y abre la conexión AMQP de publicación cuando tiene trabajo. Cada suscripción habilitada usa una conexión AMQP y el paralelismo de su cola. Los receptores de la copia comparten el pool de PostgreSQL. El suplente espera el lock del origen. Al apagar, dejar terminar el cierre de las entregas y la escritura de confirmaciones. Antes de retirar la última copia revisar las obligaciones abiertas, incluso después de volver las altas a Wolverine. La preparación no agrega verificaciones periódicas a la API.

## Ensayo de activación y reversión de archivos

**Solo en una base descartable.** La API elige la ruta en la transacción de negocio. El publicador y el receptor de RabbitMQ deben estar habilitados antes del cambio. La salud de la API por sí sola no valida el transporte.

**Dos versiones en local.** Usar la misma base, el mismo origen, Redis, RabbitMQ y un directorio de archivos compartido. Identificar las copias por su nombre de aplicación. Una versión anterior puede respetar la ruta al escribir y carecer de publicador y receptor. Con esa combinación, una sola copia nueva deja el transporte sin relevo. Para probar el relevo, reemplazar la copia anterior por otra con el transporte habilitado. Confirmar dos consumidores y un titular. Con el broker detenido y un lote pendiente, interrumpir al titular, restablecer el broker y exigir el cierre del lote por el sucesor sin generar otra alta.

1. Confirmar que todas las versiones que escriben respetan `dispatch.routes`. Verificar las colas quorum `dispatch.files` y `failed.files`, las credenciales separadas de ejecución, publicación y recepción, un publicador titular, suscripciones conectadas y una entrega de prueba de extremo a extremo en el entorno aislado. Conservar Wolverine en servicio.
2. Inventariar los archivos por ID y organización. En Wolverine mirar la salida, la entrada (incluidos los `Scheduled`), las tablas de la cola y los fallidos. En RabbitMQ mirar listos, diferidos, en curso y fallidos. Usar la consulta de eventos de la sección siguiente para distinguir pendientes del outbox, confirmados y efectos terminados. Conciliar cualquier diferencia antes de cambiar la ruta.
3. Leer el estado con el origen asignado al ensayo. Si la consulta no devuelve exactamente una fila, frenar. Para la orden usar la generación de **la ruta**, independiente de la del publicador.

```sql
SELECT current_database() AS db, o.origin, o.lineage_id, r.generation, r.rabbit
FROM dispatch.routes r JOIN dispatch.dispatch_owner o
  ON r.origin IS NULL OR r.origin = o.origin
WHERE r.family = 'files' AND o.origin = '<origen>';
```

4. Usar una sesión operativa separada con permiso para crear tablas temporales, uso del esquema, lectura de la ruta y actualización de sus columnas `generation`, `rabbit` y `origin`. La lectura de `origin` y `lineage_id` del titular requiere también una política de lectura que deje ver el origen bajo RLS. No dar estos permisos de cambio a la API ni al transporte. Cargar una sola orden con los valores inventariados y destino explícito `rabbitmq` o `wolverine`. Ejemplo desde la raíz del repositorio en una sesión nueva de psql.

```sql
\set ON_ERROR_STOP on
BEGIN;
CREATE TEMP TABLE file_cutover ON COMMIT DROP AS
SELECT '<base>'::text AS db, '<origen>'::text AS origin, '<linaje>'::uuid AS lineage_id,
       '<generacion_de_ruta>'::bigint AS generation, '<destino>'::text AS target;
\i scripts/despliegue/cambiar-ruta-archivos.sql
COMMIT;
```

5. Verificar la nueva generación con la misma consulta y producir un lote de prueba. El [script](../../scripts/despliegue/cambiar-ruta-archivos.sql) rechaza órdenes vencidas o repetidas. Si hay error, ejecutar `ROLLBACK` y revisar el inventario. Ante un corte de conexión durante el commit, consultar la ruta antes de decidir. Nunca reenviar la orden con la generación siguiente a ciegas.
6. Para revertir, repetir el inventario y elegir `wolverine` con la generación actual. Mantener el origen, el historial y ambos transportes hasta conciliar las bajas, los bytes y los efectos de cada encargo. El cambio solo afecta a encargos nuevos. No copiar pendientes entre colas ni deshacer migraciones. Si falla el consumo, volver las altas a Wolverine y recuperar los pendientes por su ruta original. Reservar la reapertura manual para pérdida comprobada del broker.
7. **Antes de apagar la última copia con RabbitMQ**, verificar que el outbox no tenga publicaciones pendientes ni cuarentenas y que cada entrega, incluso la diferida, tenga su efecto conciliado. Comprobar también los fallidos en el broker. Una cola vacía puede ocultar un lote sin publicar. La API anterior puede estar sana y procesar rescates por Wolverine mientras queda un lote confirmado sin consumir. Si se retiró la última copia antes de tiempo, levantar una compatible con el mismo origen y almacenamiento, dejando las altas en Wolverine. Comprobar el cierre antes de retirarla.

**Cierre del ensayo.** Conciliar los IDs con las bajas físicas, los efectos y las confirmaciones. Una lectura inmediata de los contadores puede mostrar datos anteriores. Tras cerrar los adaptadores de prueba, verificar que no queden entregas listas, diferidas ni sin confirmar y revisar la cola de fallidos. Si falta un efecto o los estados no coinciden, investigar antes de reabrir encargos. Hacer estas lecturas solo durante la intervención.

## Rutas adicionales en laboratorio

Usar una base descartable con `QueueDispatchRoutes` y `DispatchTurnReservations`. Ninguna ruta cambia al aplicar las migraciones. El script para archivos sigue siendo independiente. Mantener dos copias compatibles con los modelos de mensaje y el esquema durante la prueba de relevo.

1. Inventariar ambos transportes y las reservas de negocio, incluidos los programados. Drenar o conciliar los turnos de Redis antes del primer cambio. Retirar los escritores que no respeten la ruta y actualizar los lectores antes de emitir `forms.resume-activation`.
2. Configurar `FileDispatch__Enabled=true` y `FileDispatch__AdditionalQueues` con las colas requeridas separadas por comas. Para M2 se agregan `formpublications,forms`. M3 comprende `whatsapptranscription,whatsapp,work,whatsappassistant,assistant`. M4 agrega `outbox,whatsappinbound`. La suscripción a `files` es implícita. Respetar también los interruptores del módulo. Los recursos locales se preparan en Development. En otro ambiente revisar permisos, topología quorum y colas de fallidos antes de conectar.
3. Verificar consumidores conectados y un publicador titular para ese origen. Verificar el linaje contra la base esperada. Con cada familia por separado y los valores leídos de `dispatch.routes` y `dispatch.dispatch_owner`, reemplazar los marcadores del ejemplo. Los destinos permitidos son `rabbitmq` y `wolverine`.

```sql
\set ON_ERROR_STOP on
BEGIN;
CREATE TEMP TABLE queue_cutover ON COMMIT DROP AS
SELECT '<base>'::text AS db, '<origen>'::text AS origin, '<linaje>'::uuid AS lineage_id,
       '<cola>'::text AS family, '<generacion_de_ruta>'::bigint AS generation, '<destino>'::text AS target;
\i scripts/despliegue/cambiar-ruta-cola.sql
COMMIT;
```

4. Confirmar generación y transporte por familia. Producir un caso identificable, observar su efecto final y conciliar las dos colas. Si falla la orden, revertir la transacción. Si se pierde la conexión, leer el estado antes de repetir.
5. Volver con la generación nueva y destino `wolverine`. Mantener el receptor y el publicador hasta agotar los compromisos pendientes de RabbitMQ. La marca de los turnos sigue en PostgreSQL después de revertir. No volver a un binario que solo consulta Redis. Eliminar el esquema o borrar marcas rompe esta garantía.

El disparo `whatsapp.trigger-broadcast` usa la ruta de `whatsapp`. Si la base ya tiene esa ruta en RabbitMQ, la migración activa los disparos nuevos al aplicarse. Preparar previamente consumidores compatibles con revisión, vencimiento y recuperación por destinatario. Los avisos de inicio y cierre anteriores siguen en Wolverine hasta su vencimiento o ejecución. Para deshacer la migración, revertir primero la ruta y conciliar todos los disparos de RabbitMQ. El descenso se rechaza si queda alguno sin completar. El drenaje de salida puede alcanzar difusiones ya encoladas. Usar solo datos de prueba y canales simulados. Antes del corte, comprobar vencimientos y conciliación de aceptaciones en ambas versiones, incluida la de retorno. Volver la ruta a Wolverine conserva el trabajo ya publicado en RabbitMQ.

### Pérdida de las colas con publicaciones confirmadas

Un reinicio con disco íntegro conserva los diferidos. Si se reemplaza el broker por uno vacío, el publicador retoma los registros sin publicar. Los que ya tienen `published_at` quedan fuera de esa selección, incluso si todavía no hay efecto. Una cola vacía no demuestra que se haya completado el trabajo.

1. Aislar el broker anterior y detener todas las copias del transporte del origen. Conservar PostgreSQL, linaje, generaciones y reservas. Distinguir pérdida confirmada de una desconexión temporal.
2. Inventariar por origen, cola, contrato, revisión y organización. Cruzar `dispatch.dispatch_events` con `dispatch.dispatch_effects` por `origin`, `effect_key` y `revision`. Contrastar cada ID con los pendientes de negocio, los vencimientos y los fallidos. Mantener aparte las reservas, los resultados inciertos y las entregas en revisión.
3. Para archivos, seguir el [procedimiento de archivos](#recuperación-manual-de-archivos-si-se-pierde-rabbitmq). Para las otras nueve familias usar el inventario de abajo. Conservar los mecanismos existentes hasta validar cada circuito de negocio en destino (E10). No borrar marcas de publicación en bloque ni repetir llamadas a proveedores por la sola ausencia de un efecto.

### Recuperación manual de las nueve colas adicionales

Usar solo ante pérdida comprobada del broker con PostgreSQL íntegro y la misma identidad de origen. Con disco íntegro, restablecer la conexión y verificar el relevo. Con una restauración de PostgreSQL o posible divergencia de linaje, detener el procedimiento. No ejecutarlo por calendario.

1. Aislar el broker perdido y retirar sus credenciales. Volver a Wolverine las altas de cada familia afectada con la generación vigente. Detener receptores, publicadores, suplentes y escritores antes del inventario. Preparar las colas y permisos del broker nuevo. Mantener el mismo origen y linaje. Conservar el historial de fallidos por separado.
2. Elegir por ID los avisos que necesitan una nueva entrega. Contrastar los resultados con las filas de negocio y, cuando corresponda, con el proveedor. Un mensaje en RabbitMQ representa una referencia al evento. La recuperación nunca crea otro evento de negocio. Conservar los vencimientos y las reservas propias de cada ítem.

| Familias | Comprobación antes de autorizar |
|---|---|
| `outbox`, `whatsappinbound` | Conciliar la salida o el webhook por ID. Una señal puede drenar varios ítems. Conservar aceptaciones, bajas, vigencia y resultados inciertos. |
| `forms`, `whatsapp`, `whatsappassistant`, `whatsapptranscription` | Distinguir turnos por organización y carril de mensajes individuales. Verificar vigencia del turno y sus ítems. Para una difusión recuperar solo el aviso. Comprobar revisión, ventana y estado de cada destinatario. Nunca volver a enviar una aceptación incierta para vaciar la cola. |
| `assistant`, `formpublications`, `work` | Revisar el turno de IA, publicación, aviso o respuesta específica. Ante una posible llamada ya realizada, conciliar el resultado antes de autorizar. |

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

4. Con las copias aún detenidas ejecutar el [script de recuperación](../../scripts/despliegue/recuperar-colas.sql) en una transacción breve. Si cambió el inventario, hay una reserva vigente, un resultado terminal, un contrato desconocido en revisión o un intento individual interrumpido, excluirlo y conciliarlo aparte. Solo para señales de drenaje y turnos con reserva vencida se permite recuperar la entrega interrumpida. El receptor decide si puede continuar según el presupuesto de intentos. Un ID inválido aborta todo el lote.

```sql
BEGIN;
\i scripts/despliegue/recuperar-colas.sql
SELECT e.event_id,e.published_at,e.published_by,e.delivery_at,e.attempts
FROM dispatch.dispatch_events e JOIN pg_temp.queue_recovery i USING (origin,event_id);
-- Confirmar con COMMIT solo si coinciden los IDs y ambas marcas de publicación son nulas.
-- Ante dudas ejecutar ROLLBACK.
```

5. Arrancar una copia compatible y comprobar por ID la nueva confirmación, el efecto, los resultados de negocio y los diferidos. El publicador lee al tomar el control. Antes de restablecer las altas, revisar también fallidos, cuarentena y resultados inciertos. Cerrar la sesión administrativa para descartar el inventario temporal.

### Conciliación de una señal de salida agotada

Si aparece el evento de log `3410`, buscar el efecto en `dispatch.dispatch_effects` y la referencia en `failed.outbox`. El aviso puede haber fallado por otro motivo o una nueva señal puede haber conciliado ya las reservas. Conservar el historial. Usar el [script de conciliación](../../scripts/despliegue/conciliar-salida.sql) solo si la ruta sigue en RabbitMQ, el bloqueo ya terminó y queda una reserva vencida. La operación despierta **todos los canales y organizaciones** del drenaje. La reserva elegida acredita trabajo pendiente y no limita el alcance.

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

Aplicable únicamente a la familia `files` con PostgreSQL íntegro y pérdida confirmada de las colas. Un reinicio con disco conservado usa el relevo normal. Volver la ruta de altas a Wolverine mantiene el historial de los archivos anteriores. Nunca ejecutar este procedimiento como tarea periódica.

1. Aislar el broker perdido y revocar el acceso de los procesos anteriores. Detener todas las suscripciones y publicadores del origen, incluidos suplentes. Comprobar que la ruta `files` esté en Wolverine y que el origen siga asignado. Si queda alguna copia antigua activa, frenar.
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
