---
title: "Workers y consumo de recursos"
sidebarTitle: "Cuántos recursos usa"
icon: "gauge"
description: "Cuánto trabajo queda encendido en reposo y qué puede aumentar la factura."
---

Con todos los módulos y sus consumidores habilitados, cada copia de la API dispone de **48 lugares de ejecución en 10 colas de RabbitMQ** y **2 workers de Hangfire**. El calendario de **14 trabajos** se comparte entre todas las copias. Una copia que espera mensajes usa conexiones y memoria aunque no haya usuarios.

## 1. Qué estamos contando

Un **job** es una tarea, por ejemplo eliminar invitaciones antiguas. Un **worker** es uno de los lugares disponibles para ejecutarla. Una **réplica** es una copia de la API con sus propios lugares de ejecución.

| Motor | Qué lo pone a trabajar | Qué pasa al sumar copias |
|---|---|---|
| [Hangfire](/architecture/hangfire) | El calendario compartido dispara las limpiezas y la revisión diaria de archivos y plantillas. | Cada copia aporta dos workers. Un bloqueo evita que el mismo trabajo corra simultáneamente en dos copias. |
| [RabbitMQ](/architecture/rabbitmq) | La transacción guarda un evento y avisa al publicador por PostgreSQL. El broker distribuye las entregas. | Cada réplica escucha sus colas habilitadas. Una sola publica por origen. Las demás esperan el bloqueo de PostgreSQL para tomar el relevo. |

El [inventario](/architecture/trabajos-de-fondo#2-mensajes) reúne 36 tipos de mensaje, incluidos cinco de compatibilidad. De los 48 lugares, 25 corresponden al Asistente y 23 a las otras nueve colas. Un lugar puede estar esperando al proveedor sin usar CPU ni mantener una conexión a la base. Consultá el [reparto por cola y los interruptores](/architecture/trabajos-de-fondo#1-dónde-corre-cada-cosa) antes de dimensionar.

Cada suscripción habilitada abre una conexión AMQP. La copia que publica abre otra al enviar. Las suscripciones comparten un único pool de recepción de PostgreSQL por copia. Para registrar y ejecutar encargos se consulta la ruta, se reservan los efectos y se guardan los resultados. El costo varía según el tipo de mensaje, los lotes y los reintentos. Un aviso de recuperación puede llegar cuando el trabajo ya terminó.

## 2. Un día sin usuarios

En reposo, el publicador espera un aviso de PostgreSQL o la fecha de un reintento conocido. Cada copia activa `LISTEN` antes de revisar pendientes al iniciar o reconectar. Solo compite por el turno si hay trabajo listo y lo libera al terminar cada lote. Los consumidores esperan entregas de RabbitMQ. Ninguno necesita ejecutar una búsqueda periódica de mensajes en las diez colas vacías.

Las cifras son estimaciones para 24 horas sin reinicios, con todos los módulos activos, sin tráfico, sin pendientes ni fallas de conexión.

| Actividad en 24 horas | Una copia | Tres copias |
|---|---:|---:|
| Horarios previstos entre todas las copias | 37 | 37 |
| Pasadas de difusiones incluidas en esos horarios | 0 | 0 |
| Pasadas de recuperación general incluidas en esos horarios | 0 | 0 |
| Pasadas programadas para rescatar turnos de WhatsApp o descargas de chat | 0 | 0 |
| Búsquedas SQL periódicas del transporte en colas vacías | 0 | 0 |

El [calendario UTC](/architecture/trabajos-de-fondo#3-trabajos-por-reloj) tiene un trabajo por hora y trece diarios. Suman 37 horarios por día o 1.110 en 30 días. Una ejecución puede demorarse, saltearse por superposición o terminar sin hacer cambios.

El retiro del barrido global de 15 minutos evita **96 ejecuciones programadas por día** entre todas las copias. Al arrancar, una copia recupera los pendientes de salida, entrada y chats en espera de WhatsApp, avisos de cuenta, bajas, invitaciones, credenciales, Asistente, Formularios y borrados de archivos liberados. Cada lote continúa por evento o por la fecha del trabajo pendiente.

El retiro del recorrido de los avisos del tope del Asistente evita otras **144 por día**. El aviso que no tiene quién lo reciba espera sin consultar la base hasta el [cambio que lo despierta](/features/asistente-configuracion#cupos-topes-y-uso). El del retiro de formularios en WhatsApp evita **96 más**, que volvían a preguntar por cada formulario publicado aunque siguiera en uso. Ahora se mira cuando [cambia, vence un envío o se cierra una respuesta](/features/whatsapp-flows#formularios-por-whatsapp). El de los chats en espera evita otras **96**: cada equipo se mira [cuando vence su plazo o cambia algo que lo afecta](/features/whatsapp-atencion#equipos-y-atención). El de las difusiones, que buscaba pendientes cada cinco minutos, evita otras **288**: cada espera termina con [el aviso de lo que la suelta](/features/whatsapp-plantillas-y-difusiones#difusiones).

Siete limpiezas corren **una vez por día** en lugar de cada hora o cada 15 minutos: las marcas de la campana, los contadores de cuotas, las claves de idempotencia, las sesiones de formularios de WhatsApp, los archivos, los documentos de Formularios y la retención del Asistente. La de copias temporales del Asistente corre una vez por hora en lugar de cuatro. Son **377 ejecuciones menos por día**. Lo vencido deja de usarse en el momento y queda guardado hasta la pasada siguiente.

Las bajas de cuenta y los vencimientos de invitaciones salen [con su fecha](/architecture/trabajos-de-fondo#avisos-con-fecha), sin un recorrido por hora cada uno: otras **48 menos**.

**La cuenta completa.** Sin contar el barrido global, esos cambios suman 1.049 ejecuciones menos por día (144 + 96 + 96 + 288 + 377 + 48): de 1.086 horarios quedan los 37 de la tabla.

**Sí quedan consultas periódicas.** Son las limpiezas y la revisión diaria de archivos y plantillas, y una por hora para las copias temporales del Asistente. Una difusión que espera el cupo diario le vuelve a preguntar el tope a Meta una vez por hora, solo mientras espera. Las descargas, ráfagas, transcripciones y copias de avisos de WhatsApp se revisan al arrancar y avanzan por turnos.

Hangfire también consulta su almacenamiento. La [configuración inicial](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Api/appsettings.json) fija 30 segundos para la cola de Hangfire, 60 para su programador y 30 para el latido y la revisión de cancelaciones. Mientras se ejecuta un trabajo, `ScheduledJobLocks` comprueba cada cinco segundos con `SELECT 1` que siga viva la conexión que mantiene su bloqueo. A esto se suman las [pruebas de salud](/despliegue/salud-y-ops) y las comunicaciones de mantenimiento de conexiones. Las cifras de horarios no cuentan sentencias SQL.

Para interpretar el consumo en reposo, mirá las operaciones de cada réplica. Hangfire revisa por separado los trabajos recurrentes y los diferidos. En una pasada sin vencimientos, con el proveedor PostgreSQL actual, se observaron tres operaciones de bloqueo, una lectura de calendario, dos aperturas y dos cierres de transacción, y una limpieza de conexión. Estas nueve sentencias no equivalen a nueve viajes de red. El intervalo de un minuto reduce las pasadas sin modificar los horarios. Una tarea recién vencida puede esperar hasta el próximo ciclo antes de entrar en la cola. La entrega de mensajes de RabbitMQ es independiente de ese intervalo.

## 3. Qué aumenta con los clientes y qué pasa al fallar

| Caso | Cómo cambia el consumo |
|---|---|
| Más cuentas de WhatsApp | Si el procesamiento está activo y las claves funcionan, los cambios disparan la sincronización de plantillas. La pasada de las 04:55 UTC busca pendientes y consulta a Meta solo por esas cuentas. Con 100 cuentas y 3 con pendientes se consultan esas 3. Cada página adicional agrega otra solicitud. |
| Una pestaña privada abierta | El canal de avisos mantiene un pedido HTTP abierto y revalida el acceso cada 30 segundos. En ocho horas son unas 960 revalidaciones por pestaña, además de los eventos. |
| Más consultas al Asistente | Durante una respuesta se comprueba si debe continuar, se renueva su reserva y se guarda el texto que va llegando. Aumentan las escrituras, las lecturas del usuario conectado y el uso del proveedor de IA. |
| Un proveedor caído | Se acumulan pendientes y reintentos. Al volver, el trabajo atrasado compite con el nuevo. Compará la edad del pendiente más viejo con la cantidad que termina por minuto. |
| Redis caído | Las cuotas pasan a PostgreSQL y hay más lecturas de datos. La API puede seguir respondiendo con salud degradada. |
| Un borrado que falla | El archivo sigue ocupando espacio y el rescate puede volver a pedir su eliminación. Consultá [limpiezas y retención](/architecture/limpiezas-y-retencion). |

## 4. Cómo leer el costo en Azure

El [despliegue previsto para E10](/despliegue/azure) usa Container Apps por consumo, PostgreSQL Flexible Server, Redis en otra aplicación y Blob para archivos. Para estimar una instalación real, mirá los medidores de cada recurso.

- **Cómputo.** [Container Apps](https://learn.microsoft.com/en-us/azure/container-apps/billing) cobra por vCPU y memoria asignadas durante el tiempo de ejecución. La tarifa reducida requiere estar en el mínimo de réplicas, mayor que cero, con los contenedores iniciados, sin HTTP en curso, menos de 0,01 vCPU y menos de 1.000 bytes recibidos por segundo por réplica. Una pestaña conectada o las respuestas de la base pueden afectar esa tarifa. Los probes de salud están exentos del cargo por solicitud.
- **Base.** Para estimar la capacidad de [PostgreSQL](https://azure.microsoft.com/en-us/pricing/details/postgresql/flexible-server/), mirá CPU, créditos, disco, esperas y conexiones. Por copia, los pools de aplicación, caché, Hangfire y salud suman hasta 17 conexiones (10 + 4 + 2 + 1). Agregá una para recepción, una para el publicador incluso en las copias suplentes y hasta dos para bloqueos de trabajos. Es un presupuesto de 21 por copia en régimen, hasta 42 con dos copias. Reservá margen adicional para el arranque, las migraciones y la administración. Compará el pico medido con el [límite del servidor](https://learn.microsoft.com/en-us/azure/postgresql/flexible-server/concepts-limits).
- **RabbitMQ.** Incluí el cómputo del broker, las conexiones AMQP, el disco de las colas durables y el tráfico. Revisá también la antigüedad y el tamaño de las colas de fallos y el [historial de transporte en PostgreSQL](/architecture/limpiezas-y-retencion#5-historial-técnico-y-copias-de-seguridad).
- **Archivos, copias y registros.** Medí espacio ocupado, operaciones sobre archivos, transferencia, copias de seguridad y volumen de logs y trazas ingeridos. Separá los cargos de Meta, correo e IA. Consultar plantillas y entregar mensajes son operaciones diferentes.

Para comparar un cambio, medí una ventana tranquila con una copia y otra con tres, con los mismos datos y controles de salud. Separá el arranque y cubrí también la sincronización diaria de plantillas. Compará sentencias, filas modificadas, CPU, tráfico recibido, segundos de tarifa activa y demora de entrega. Si bajaron las consultas pero los mensajes llegan tarde, compará cuánto tarda la publicación, cuánto espera cada entrega y cuánto tarda el consumidor.
