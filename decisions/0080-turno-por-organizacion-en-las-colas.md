---
title: "ADR 0080 · Un turno por organización en las colas de Wolverine"
sidebarTitle: "Un turno por organización"
icon: "clock"
---

<Info>
**Estado:** enmendada · **Programada:** parcial (E17) · **Aceptada:** 2026-12-12
</Info>

Precisa la [0076](/decisions/0076-mensajeria-y-trabajos-programados) §4 (cómo se encola lo que una organización puede mandar en ráfaga) y reemplaza el «reparto justo por organización» que la ficha [trabajos de fondo](/rules/trabajos-de-fondo) pedía para la cola `whatsapp` sin decir cómo. Programada en `KAN-669` con `DownloadChatMedia`; lo que todavía va por ítem pasa a turno en `KAN-705`.

## Contexto

- Las cuatro colas de Wolverine (`work`, `assistant`, `forms` y `whatsapp`) atienden en orden de llegada, con un tope de mensajes a la vez por copia. Ninguna sabe de organizaciones.
- La revisión de la E18 del 2026-12-12 mostró el efecto: cada archivo que llega por WhatsApp encola un `DownloadChatMedia`. Si una organización recibe 600 fotos, la foto de otra espera detrás de todas, con dos lugares por copia y Meta lento. En la misma cola van los avisos de acciones de Formularios.
- Con cientos de organizaciones en las mismas copias, cualquier mensaje que una sola organización pueda generar en ráfaga tiene el mismo problema: una difusión, una importación, un formulario muy respondido, una organización atacada.
- Ya hay una pieza que reparte bien: el outbox de envíos guarda lo pendiente en su tabla y elige por turnos de organización (`OutboxDispatchStore` y `OutboxFairnessCursor`, 0066 §6). Esta decisión lleva esa idea a las colas.

## Decisión

### 1. Lo pendiente vive en la tabla del módulo; en la cola va el turno

- **Cada mensaje se declara con su forma de reparto** en `QueuedMessageDefinition`:
  - **`PerOrganizationTurn`:** lo que una organización puede generar en ráfaga.
  - **`Bounded`**, con el motivo escrito: lo que ya llega acotado por organización. Por ejemplo, un turno del Asistente con su cupo, una publicación de Formularios por formulario, o una señal de drenaje `runsAsPlatform`.

  Ningún mensaje queda sin declarar. Mientras un mensaje que una organización puede mandar en ráfaga no pasa a turno, se declara **`PerItemUntilTurn`**, con el motivo y su ticket: una deuda escrita, cuya lista solo baja (`KAN-705`; agregado al programarla en `KAN-669`).
- **En `PerOrganizationTurn`, el trabajo pendiente es una fila de la tabla del módulo** (con RLS y en su estado), no un sobre por ítem. Por ejemplo, `WhatsAppChatFiles` en `Pending`. El sobre de la cola es solo el turno (`IOrganizationTurnMessage`): `Guid? TenantId` y el id del turno, `Guid? TurnId`, y nada más, como pide la 0076 §4.
- **El productor**, en la misma unidad de trabajo que guarda la fila, encola el turno solo si la organización no tiene un turno vigente en esa cola (§2). Una ráfaga de 600 fotos deja 600 filas y un solo turno.

### 2. El turno trabaja un tramo y vuelve al final de la fila

- **Cada organización tiene a lo sumo un turno vigente por mensaje de turno en su cola, y por carril si el mensaje declara varios** (enmienda de `KAN-705` y `KAN-706`: antes era por cola; las descargas y las copias de avisos comparten `whatsapp` y una no tapa a la otra): una marca compartida entre copias (`IOrganizationTurnQueue`, en Redis con la etiqueta `{turn}`), con el id del turno y un vencimiento. Encolar un turno es poner la marca con un id nuevo si no hay otra (`SET NX`, por la espera del envío más un margen de 30 min) y mandar el turno con ese id; si ya hay marca, no se encola nada, salvo que la marca sea de un turno agendado para más tarde que el nuevo: entonces el nuevo la reemplaza y el agendado, al llegar, termina sin trabajar (un archivo que llega mientras los demás esperan un reintento no espera hasta una hora). La marca guarda también cuándo corre su turno. Así el productor y el rescate nunca suman una segunda cadena: la de la organización grande no se duplica aunque la cola esté atrasada.
- **Al empezar, el turno vuelve a tomar la marca** (la suya, o ninguna) por su plazo más el margen. Si es de otro turno, este es de más: termina sin trabajar y sin volver a encolar. Un turno de la versión anterior llega sin id (0060) y trabaja solo si no hay marca; con la marca de otro, su archivo sigue pendiente en la tabla y lo baja la cadena vigente.
- **Después toma el lugar de su organización en esa cola entre copias:** `IExclusiveSlots`, con la clave `turn:<cola>:<mensaje>:<organización>` (enmienda de `KAN-705`: una organización ocupa a lo sumo un lugar por mensaje de turno y carril de la cola). Si el lugar está tomado, suelta su marca y termina sin trabajar; la cadena la sigue el dueño del lugar o el rescate. Así una organización nunca ocupa más de un lugar a la vez.
- **Trabaja un tramo acotado:** los ítems vencidos más viejos, hasta un tope de cantidad y de tiempo que declara el módulo. En `DownloadChatMedia` son 5 archivos o 20 segundos. Es un tope para empezar ítems: el que ya empezó termina dentro del plazo del consumidor (2 minutos), así que un tramo puede pasarse hasta ese plazo; cortar una descarga a medias se perdería y habría que repetirla.
- **Al terminar suelta el lugar y la marca y, si la organización todavía tiene ítems vencidos, vuelve a encolar su turno con una marca nueva, que entra al final de la cola.** Si tiene ítems que vencen más tarde, lo agenda para cuando venza el próximo. Si en el medio otro tomó la marca (el productor), no encola: ya hay una cadena. Si el tramo lanza, la marca queda, y el reintento del mismo sobre la vuelve a tomar.
- **Si Redis no responde, la marca abre:** se encola igual y el turno se da por vigente, porque una organización nunca se queda sin turno; queda en el log. Sin Redis configurado, la marca es de la copia (0058).
- **Un aviso que mira todo lo de la organización también usa la marca** (enmienda del trabajo 12, 2026-12-26), aunque no lleve ítems propios ni columnas de reintento: es `Bounded`. `IOrganizationTurnQueue.TryStartAsync` comprueba que sea el vigente y suelta la marca en la misma transacción, antes de trabajar. Lo que cambie desde ahí deja otro, y dos a la vez se ordenan con el bloqueo de cada fila. Al recuperar la cola, `ReplaceAsync` le pasa la marca al aviso nuevo aunque haya otro vigente: ese se pudo perder con la suya puesta y taparía a los que siguen hasta que venza. Si no se había perdido, llega y no empieza. El primero son las difusiones, que comparten el cupo diario.
- Con N organizaciones activas, la cola tiene a lo sumo N turnos, y cada una avanza un tramo por vuelta. Lo que espera la organización B es un tramo de cada una de las que tiene delante, no todo lo que mandaron.

### 3. Los reintentos son por ítem, en la tabla

- **Cada fila de un mensaje `PerOrganizationTurn` lleva su intento y su próxima vez:** `Attempts` y `NextAttemptAtUtc`, con las mismas esperas que hoy declara el mensaje (la 0075 §8: desde 30 s, duplicando hasta una hora, durante un día). Al agotarse, la fila queda en su estado final (`Failed`) y se avisa por el abandono del módulo.
- Es una excepción acotada a «sin columnas de turno, lease o reintento» de la 0076 y de la ficha. El precedente es el outbox (`KAN-422`), que conserva las suyas. Vale solo para las filas de un mensaje `PerOrganizationTurn`, y lo controla el test de §6.
- **Los reintentos de Wolverine quedan para el turno en sí:** si el turno lanza, por ejemplo con la base caída, Wolverine lo reintenta. Un ítem que falla no hace fallar el turno: se anota en su fila y el turno sigue con el siguiente.

### 4. El rescate

- **Un turno puede perderse:** si llega a la cola de muertos, si su copia se cae, si la transacción que lo encolaba se deshace después de poner la marca (la marca queda sin turno hasta que vence: la espera más 30 min, o el plazo del turno más 30 min), o si el productor encontró la marca de un turno que ya estaba terminando y que no llegó a ver la fila nueva. Entonces nadie vuelve a despertar a esa organización.
- **Lo cubre un trabajo recurrente por módulo, cada 5 minutos**. Descubre con una sola consulta (`SECURITY DEFINER`, `KAN-456`) las organizaciones con ítems vencidos hace más de 2 minutos y les encola un turno con la misma marca (§2): si la organización ya tiene un turno vigente, por ejemplo con la cola atrasada, no suma otro. Una marca que vence con la cadena todavía en la cola deja, como mucho, un turno de más que se descarta al llegar.
- **Ya no hay un trabajo recurrente** (enmienda del 26/12/2026). El turno perdido lo retoma el rescate, que respeta la misma marca, o el próximo cambio de esa organización, que encola su turno si no hay otro vigente. El de las acciones de Formularios (`FormActionSafetyNetParticipant`) corre al arrancar una copia, una hora después y al volver RabbitMQ. Los de WhatsApp (`WhatsAppChatMediaRescueJob` y `WhatsAppTurnRescueJob`: descargas, ráfagas, audios y copias de avisos) corren solo al arrancar una copia, e incluyen lo que vence más adelante.

### 5. La capacidad

- **El paralelismo de cada cola por copia no cambia** (`whatsapp` sigue en 2). Lo que cambia es quién lo usa: un turno por organización a la vez, así que con más copias crecen la capacidad total y la cantidad de organizaciones atendidas a la vez, sin que ninguna acapare.
- **Un tramo nunca pasa el plazo de su lugar:** el tope de tiempo del tramo es menor que el vencimiento del lease de `IExclusiveSlots`.
- **Sin Redis,** `IExclusiveSlots` pasa al lugar de la copia (0058). En el peor caso, dos copias atienden a la misma organización a la vez. El reclamo de cada fila (`FOR UPDATE SKIP LOCKED`) evita el trabajo doble.

### 6. Dónde vive

- **En el núcleo:**
  - la forma de reparto en `QueuedMessageDefinition`;
  - la marca del turno vigente: el puerto `IOrganizationTurnQueue` de Application, con su implementación en Redis y la de la copia;
  - una pieza común de Infrastructure que toma la marca y el lugar, corre el tramo, vuelve a encolar y registra métricas por cola, sin la organización en las etiquetas (`MetricTagsTests`);
  - el puerto de Application con el que el servicio del módulo declara cómo se leen los ítems vencidos, cómo se procesa uno y cómo se anota el reintento.
- **En el módulo:** las columnas de su tabla (todo ítem que espera nace con su próxima vez puesta, y la base le da `now()` por defecto a los que escribe la versión anterior, así las consultas y el índice parcial usan la columna directa; los que ya esperaban antes de la migración quedan con la columna nula y las consultas los aceptan aparte, sin rellenarlos con la tabla bloqueada), el índice parcial por organización y vencimiento, su servicio y su trabajo de rescate.
- **Lo verifica `QueuedMessageFairnessArchitectureTests`:** cada mensaje declara su reparto; un `Bounded` tiene motivo; un `PerOrganizationTurn` es un `IOrganizationTurnMessage` que lleva solo `TenantId` y `TurnId` (este último opcional, para leer los sobres viejos); y solo las tablas de mensajes `PerOrganizationTurn` tienen columnas de reintento.
- **La conducta la cubre una integración por módulo:** 600 ítems de A y 1 de B, con el proveedor lento, y B termina antes que el último de A.

## Alternativas descartadas

- **Una cola por organización:** con 500 organizaciones serían 500 oyentes, tablas y conexiones de `LISTEN`. Además, el tope de conexiones de la 0076 §6 no lo permite.
- **N colas repartidas por organización** (particiones por hash): si la organización ruidosa cae en la misma partición que otra, la sigue tapando. Mejora el promedio pero no garantiza nada.
- **Un sobre por ítem con admisión por organización** (si la organización ya ocupa su lugar, se vuelve a agendar sin gastar intento): no hay que tocar las tablas, pero una ráfaga de 600 ítems gira en la cola reagendándose cada pocos segundos. Son cientos de escrituras por segundo en `messaging`, y la espera de B depende de cuántos sobres ajenos tiene delante.
- **Prioridad por organización en el `ORDER BY` de Wolverine:** el transporte de PostgreSQL de la librería no permite ordenar por un dato del mensaje, y el sobre no tiene que llevar más que ids.

## Consecuencias

- **`KAN-669` lo programa en `DownloadChatMedia`:** migración de `WhatsAppChatFiles` con `Attempts`, `NextAttemptAtUtc` e índice parcial; el mensaje pasa a ser el turno de la organización; y la red de rescate de WhatsApp. Por la 0060, durante el despliegue la versión anterior sigue consumiendo los `DownloadChatMedia` por ítem que queden en la cola, y la nueva los acepta y los atiende como turno si la organización no tiene uno vigente. Al revés, una copia vieja que recibe un turno nuevo (sin `ChatId` ni `MessageId`) no encuentra qué bajar y lo da por atendido: la cadena se corta, su marca vence y la retoma el rescate. **Es una excepción acotada a la regla de la 0060** (un mensaje nuevo se lee un despliegue antes de escribirse): mientras convivan las dos versiones, una organización puede esperar hasta unos 35 minutos (la marca más el rescate) para bajar archivos nuevos, y nada se pierde, porque lo pendiente está en la tabla. Volver a la imagen anterior sí deja quietos los pendientes que esperan solo su turno, porque la versión vieja no los descubre: se bajan al reinstalar esta versión. Por eso no se vuelve atrás de esta versión con descargas pendientes salvo que haga falta, y si se vuelve, se reinstala antes de que venzan (un día).
- **El mismo ticket clasifica los demás mensajes de las cuatro colas.** Pasa a `PerOrganizationTurn` cada uno que una organización pueda mandar en ráfaga; `CopyWhatsAppFormActionNotice` es el primer candidato.
- **`KAN-705` y `KAN-706` pasan a turno el bot, los audios y las copias de avisos de WhatsApp** con identidades nuevas (`whatsapp.run-assistant-turns`, `whatsapp.transcribe-chat-audios` en su cola `whatsapptranscription`, y `whatsapp.copy-form-action-notices`). Lo pendiente vive en el chat (la ráfaga) y en el mensaje (el audio y el aviso), con `Attempts` y `NextAttemptAtUtc`. Por la 0060 los sobres por ítem de antes quedan en el catálogo y esta versión los atiende de a uno pero ya no los publica; una copia vieja que recibe un turno nuevo no lo conoce y lo reagenda (`QueuedMessageMissingHandler`) hasta que se actualiza: sin la excepción de la descarga. `whatsapp.resend-lost-flow-reply` sigue por ítem: su recibo es un `WhatsAppMessage` global, cuyos intentos son del envío, y no tiene una fila propia de la organización.
- **Carriles (enmienda de `KAN-706`):** un turno de a uno sirve para lo que puede esperar, no para una respuesta que una persona espera. Un mensaje puede declarar varios carriles por organización (`QueuedMessageFairness.WithLanesPerOrganization`); el bot declara 4. Cada carril es un turno con su marca (`<cola>:<mensaje>:<organización>:<carril>`) y su lugar (`turn:<cola>:<mensaje>:<carril>`); el carril 0 conserva las claves de un solo carril. El productor, la vuelta y el rescate encolan en el primer carril libre, y los carriles se reparten los ítems con el reclamo `FOR UPDATE SKIP LOCKED`, que nunca da el mismo a dos. El sobre lleva además su `Lane` (0 por omisión). El reparto sigue siendo justo porque los carriles quedan por debajo del paralelismo de la cola: `whatsappassistant` pasa a 8 lugares por copia, el doble de los carriles, así otra organización siempre encuentra lugar. Cada lugar usa una conexión de `App` solo mientras dura cada sentencia: la IA se espera fuera de la transacción (0076 §6). Un chat se sigue contestando una vez y con su última ráfaga: la escritura final relee el chat bajo su lock y descarta la ráfaga vieja, como con los sobres por ráfaga.
- **La ficha de trabajos de fondo** cambia «con reparto justo por organización» por esta regla, y suma el test a su lista cuando exista.

## Verificación

- `QueuedMessageFairnessArchitectureTests` (§6).
- `WhatsAppChatMediaFairnessTests`: 600 de A y 1 de B, un solo turno de A en la cola, el turno que no es el vigente (con un id viejo o sin id) que termina sin trabajar, el reintento por ítem, el rescate que no suma otra cadena con la cola atrasada y el que retoma un turno perdido cuando su marca venció.
- `MetricTagsTests` y `QueuedMessageShapeTests`, con la forma nueva.
