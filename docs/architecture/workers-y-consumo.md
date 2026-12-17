# Workers y consumo de recursos

Aunque nadie abra la aplicación, Hangfire coordina las copias y ejecuta el calendario de mantenimiento. En el perfil local habitual el transporte espera avisos de PostgreSQL y entregas de RabbitMQ. Con todos los módulos, el corte local de Aspire deja **21 trabajos por reloj para toda la instalación**. El perfil anterior mantiene 23. Cada copia aporta **2 workers de Hangfire**. En el perfil anterior, Wolverine podía atender hasta 48 mensajes a la vez por copia.

## 1. Qué estamos contando

Un **job** es una tarea, como buscar fotos que quedaron pendientes de descarga. Un **worker** es uno de los lugares disponibles para ejecutarla. Si los dos están ocupados, la siguiente tarea espera. Una **réplica** es una copia de la API con sus propios lugares de ejecución.

| Motor | Qué lo pone a trabajar | Qué pasa al sumar copias |
|---|---|---|
| [Hangfire](hangfire.md) | El calendario compartido dispara limpiezas, avisos y rescates. | Cada copia aporta dos workers. Un bloqueo evita que el mismo trabajo corra simultáneamente en dos copias. |
| [RabbitMQ](../decisions/0083-transporte-rabbitmq.md) | En Aspire recibe las nuevas entregas de las rutas activadas. La transacción del productor despierta al publicador por PostgreSQL. | Cada réplica escucha las colas habilitadas. Un único publicador por origen atiende los avisos. |
| [Wolverine](wolverine.md) | Hay 28 tipos de mensaje, incluidos cinco de versiones anteriores. Las diez colas separan tareas como enviar correos, descargar archivos y responder con IA. | En el perfil manual o durante el drenaje escucha las colas habilitadas. En el arranque local habitual está apagado. |

Los 48 lugares de las colas se reparten entre 25 del Asistente y 23 de las otras nueve colas. Un lugar ocupado puede estar esperando al proveedor sin usar CPU ni mantener una conexión a la base. Consultá el [reparto por cola y los interruptores](trabajos-de-fondo.md#1-dónde-corre-cada-cosa) antes de dimensionar.

El [corte local de RabbitMQ](../despliegue/base-de-datos.md#escuchas-de-wolverine-y-reversión-en-el-corte-local) omite las diez escuchas y todos los agentes de Wolverine, incluido el muestreo de fallos, en una base limpia. Si queda trabajo histórico o se revirtió una ruta, el arranque pide habilitar el drenaje con `FileDispatch__DrainLegacy=true`. Los disparos de difusión y de cierre siguen la ruta de WhatsApp. Durante el drenaje, Archivos mantiene la escucha si hay sobres anteriores o bajas recuperables sin historial en RabbitMQ. Cada familia con trabajo anterior o revertida mantiene su escucha hasta un arranque limpio. El perfil manual mantiene las diez. Cada suscripción activa abre una conexión AMQP y comparte el pool PostgreSQL de recepción de la copia. El publicador tiene su propia sesión de escucha. Con la misma cola activa en los dos transportes, los límites de cada uno se aplican por separado. Medí la concurrencia conjunta antes del corte.

El productor consulta la ruta al escribir, una vez por sobre o lote de archivos. Al solicitar, renovar o soltar un turno también consulta la marca por carril probado. Una reserva o un reintento pueden generar un aviso programado. Si la operación ya terminó cuando llega el aviso, el drenaje puede encontrar cero pendientes. Es un costo por trabajo concreto. El ensayo en reposo de archivos cubre solo los roles de transporte nuevos.

## 2. Un día sin usuarios

La tabla refleja el perfil anterior o la convivencia con una copia que todavía registra ambos rescates. Con todas las copias en el corte local desaparecen los dos horarios de cinco minutos de medios y turnos de WhatsApp. Quedan 1.182 ejecuciones programadas diarias. Se evitan 576 ejecuciones y hasta 1.152 búsquedas de pendientes por día según el calendario. Cada arranque consulta esos cuatro tipos de trabajo una vez. Cada escucha de Wolverine que permanece activa sigue consultando su cola. Al omitir las diez escuchas se evitan las 576.000 sentencias diarias estimadas por copia sobre sus tablas físicas vacías. Siguen los agentes compartidos y el pool de conexiones de Wolverine.

Supongamos 24 horas sin pestañas abiertas, reinicios ni mensajes pendientes, con todos los módulos instalados y las diez escuchas activas en cada copia. Los números siguientes son **estimaciones del código**, sujetas a la configuración y a la duración de cada operación.

| Actividad en 24 horas | Una copia | Tres copias |
|---|---:|---:|
| Horarios previstos entre todas las copias | 1.758 | 1.758 |
| Revisiones de fotos pendientes incluidas en esos horarios | 288 | 288 |
| Fotos descargadas si no hay pendientes | 0 | 0 |
| Sentencias SQL estimadas solo para escuchar las colas vacías | 576.000 | 1.728.000 |
| Comprobaciones de mensajes recientes en la cola de errores | 1.440 | 4.320 |

**Cómo sale la cuenta del reloj.** En el [calendario UTC](trabajos-de-fondo.md#3-trabajos-por-reloj) hay tres trabajos cada cinco minutos, uno cada diez, seis cada quince, siete por hora y seis diarios. Suman 1.758 horarios por día o 52.740 en 30 días. Una ejecución puede demorarse, saltearse por superposición o terminar sin hacer cambios.

En el perfil anterior, `whatsapp.chat-media-rescue` revisa cada cinco minutos si hay descargas con más de dos minutos de atraso. Una consulta busca las organizaciones afectadas y comprueba también Plataforma. Si no hay pendientes, termina ahí. Con cien organizaciones vacías sigue haciendo una búsqueda por vuelta. Si encuentra una foto, intenta reponer el turno. La descarga la hace otro proceso en la cola.

**Cómo sale la cuenta de las colas.** Con Wolverine 6.65.1, cada escucha de PostgreSQL intenta pasar mensajes diferidos a la cola lista y limpia vencimientos en las dos tablas. Son tres sentencias cada cinco segundos. La búsqueda de mensajes listos usa otras dos sentencias cada 30 segundos en reposo. Un aviso puede despertarla antes.

- Por cola y día, 17.280 vueltas de tres sentencias y 2.880 de dos dan unas 57.600 sentencias.
- Para diez colas, unas 576.000 por copia y día, equivalentes a 6,67 por segundo en promedio. Varias se envían juntas y muchas afectan cero filas.
- Aparte quedan la recuperación de mensajes, los latidos, los bloqueos, el mantenimiento de Hangfire, las [pruebas de salud](../despliegue/salud-y-ops.md) y la lógica de los trabajos. Cada arranque también revisa pendientes.

La estimación usa `Queues:ScheduledPollSeconds` y `Queues:FallbackPollSeconds` de [appsettings.json](../../src/ArquitecturaBaseMultitenant.Api/appsettings.json) y los métodos de promoción, expiración y recepción durable de [PostgresqlQueueListener](https://github.com/JasperFx/wolverine/tree/1a8fde0675c9e334aea64fd8d83de3968b700ee7). Revisá la cuenta al cambiar de versión o de intervalos.

## 3. Qué aumenta con los clientes y qué pasa al fallar

| Caso | Cómo cambia el consumo |
|---|---|
| Más cuentas de WhatsApp | Si el procesamiento está activo y las claves funcionan, los cambios disparan la sincronización de plantillas. La pasada de las 04:55 UTC busca pendientes y consulta a Meta solo por esas cuentas. Con 100 cuentas y 3 con pendientes se consultan esas 3. Cada página adicional agrega otra solicitud. |
| Una pestaña privada abierta | El canal de avisos mantiene un pedido HTTP abierto y revalida el acceso cada 30 segundos. En ocho horas son unas 960 revalidaciones por pestaña, además de los eventos. |
| Más consultas al Asistente | Durante una respuesta se comprueba si debe continuar, se renueva su reserva y se guarda el texto que va llegando. Aumentan las escrituras, las lecturas del usuario conectado y el uso del proveedor de IA. |
| Un proveedor caído | Se acumulan pendientes y reintentos. Al volver, el trabajo atrasado compite con el nuevo. Compará la edad del pendiente más viejo con la cantidad que termina por minuto. |
| Redis caído | Las cuotas pasan a PostgreSQL y hay más lecturas de datos. La API puede seguir respondiendo con salud degradada. |
| Un borrado que falla | El archivo sigue ocupando espacio y el rescate puede volver a pedir su eliminación. Consultá [limpiezas y retención](limpiezas-y-retencion.md). |

## 4. Cómo leer el costo en Azure

El [despliegue previsto para E10](../despliegue/azure.md) usa Container Apps por consumo, PostgreSQL Flexible Server, Redis en otra aplicación y Blob para archivos. Para estimar una instalación real, mirá los medidores de cada recurso.

- **Cómputo.** [Container Apps](https://learn.microsoft.com/en-us/azure/container-apps/billing) cobra por vCPU y memoria asignadas durante el tiempo de ejecución. La tarifa reducida requiere estar en el mínimo de réplicas, mayor que cero, con los contenedores iniciados, sin HTTP en curso, menos de 0,01 vCPU y menos de 1.000 bytes recibidos por segundo por réplica. Una pestaña conectada o las respuestas de la base pueden afectar esa tarifa. Los probes de salud están exentos del cargo por solicitud.
- **Base.** Las consultas consumen capacidad de [PostgreSQL](https://azure.microsoft.com/en-us/pricing/details/postgresql/flexible-server/). Para decidir si hace falta subir de plan, mirá CPU, créditos, disco, esperas y conexiones durante el despliegue. Los cinco pools permiten en conjunto 21 conexiones por copia y los dos workers pueden sumar dos sesiones de bloqueo. Dos versiones con una copia cada una ya permiten 46 frente a las [35 conexiones de usuario de referencia de B1ms](https://learn.microsoft.com/en-us/azure/postgresql/flexible-server/concepts-limits). Es un techo de diseño. Verificá el uso real y reservá margen para administrar y migrar.
- **Archivos, copias y registros.** Medí espacio ocupado, operaciones sobre archivos, transferencia, copias de seguridad y volumen de logs y trazas ingeridos. Separá los cargos de Meta, correo e IA. Consultar plantillas y entregar mensajes son operaciones diferentes.

Para comparar un cambio, medí una ventana tranquila con una copia y otra con tres, con los mismos datos y controles de salud. Separá el arranque y cubrí también la sincronización diaria de plantillas. Compará sentencias, filas modificadas, CPU, tráfico recibido, segundos de tarifa activa y demora de entrega. Si bajaron las consultas pero los mensajes llegan tarde, revisá el intervalo que cambiaste.
