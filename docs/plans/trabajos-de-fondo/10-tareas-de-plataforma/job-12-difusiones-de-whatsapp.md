# E10 · Job 12 · Difusiones de WhatsApp

_Fecha de origen · 2026-12-18_

**Estado:** pendiente · Falta borrar dos funciones en el próximo despliegue y comprobarlo en destino. Parte de JP4 del [plan de tareas de Plataforma](plan.md#jobs).

**Retirado el 26/12/2026.** El recorrido de `whatsapp.broadcast` cada cinco minutos salió del calendario. Ahora cada espera termina con el aviso de lo que la suelta: [cómo funciona](../../../features/whatsapp-plantillas-y-difusiones.md#difusiones). La programación, el cierre y la reprogramación de cada campaña siguen en Difusiones.

## Quién retoma cada espera

| Por qué estaba quieta | Qué la retoma |
|---|---|
| Programada para más adelante | Su aviso de inicio, guardado al crearla o reprogramarla. Si llega antes de hora, vuelve a esperar la suya. |
| El cupo diario está lleno | Un aviso por organización, para la hora en que se libera el primer lugar. A más tardar en una hora, por si Meta subió el tope sin avisar. |
| Otro ocupaba su lugar y lo dejó: retiró el consentimiento, venció, o su difusión se pausó o se canceló | Ese mismo cambio pide mirar la organización. Entra la que más espera. |
| Meta no dijo el tope de su número | Una revisión a los cinco minutos, la misma para toda la organización. A la tercera seguida, las de ese número quedan en pausa. |
| WhatsApp apagado o la organización suspendida | Plataforma lo prende o la reactiva. |
| Su número pide reconectar, está restringido, sin medio de pago o desconectado | Lo avisa Meta, o alguien lo conecta o lo revisa. Queda en pausa en ese momento, también si solo esperaba el cupo. |
| Meta aprueba, rechaza, pausa o da de baja su plantilla | El aviso de Meta o la sincronización. |
| La cola frenó uno de sus mensajes | El envío frenado pide mirar la organización a los diez segundos. |
| Terminó su plazo | Su aviso de cierre. Si otra copia tenía un envío tomado, vuelve a mirar cada cinco minutos, hasta un día después. |
| Plataforma acortó la vigencia | Se vuelven a dejar los cierres, con la hora nueva. |
| Queda por mandar después de veinte tandas o un minuto | Una continuación al final de la cola. |
| Se perdió la cola, se cortó una copia o la atendió la versión anterior | El arranque de una copia o la vuelta de RabbitMQ, y una segunda vuelta una hora después. No respetan la marca de una revisión que se pudo perder. |

**Lo prueban** `WhatsAppBroadcastTests`, donde nada recorre las difusiones: si falta un aviso, la difusión se queda quieta y la prueba falla. Incluye mil personas con quinientos lugares por día, dos campañas que compiten, una vecina y dos copias. `WhatsAppBroadcastTriggerServiceTests` cubre el reparto y los tramos, `WhatsAppMinuteJobsDiscoveryTests` que en reposo no se consulte nada, `WhatsAppBroadcastPlaceIndexTests` y `WhatsAppOpenBroadcastIndexTests` que ni el cupo ni el arranque recorran el historial, y `WhatsAppBroadcastNoticeRouteMigrationTests` las dos versiones.

## Decisiones

- **Suspendida no es «Pausada»** (Ezequiel, 25/12/2026). Las difusiones de una organización suspendida esperan hasta que se la reactive. No cambian de estado, porque en la difusión no hay nada para resolver.
- **Una revisión por organización, no una por difusión.** El cupo es de toda la organización, así que las que esperan comparten la marca del turno ([ADR 0080](../../../decisions/0080-turno-por-organizacion-en-las-colas.md)). La revisión reemplazada por otra más temprana llega a su hora y no hace nada. Mira una vez a cada difusión, así que ninguna tapa a la que le sigue.
- **Esperar no es avanzar.** Con Meta sin contestar, la revisión pregunta una vez por número y no vuelve hasta los cinco minutos. Si volviera enseguida, los avisos se multiplicarían justo cuando Meta anda mal.
- **Quien guarda un cambio no toma esa marca.** El módulo, el número y la plantilla dejan una señal de Plataforma, que la pide después. Así nadie espera un bloqueo de las difusiones para guardar lo suyo.
- **La cuenta de las veces que Meta no dijo el tope va en la revisión.** Antes la llevaba cada copia en su memoria. La revisión que deja un cambio empieza de cero.
- **`messaging.route_message` sigue sin clave de efecto ni revisión.** El aviso lleva la revisión de la campaña y la compara con la campaña bloqueada: uno viejo o repetido no hace nada.
- **La pausa no se levanta sola.** Un número que vuelve no reanuda lo que se pausó: lo decide una persona con «Reanudar», igual que antes.

**Volver atrás.** La versión anterior recorre las difusiones por reloj, encuentra lo pendiente en sus tablas y conserva sus dos funciones de búsqueda. Revertí las cuatro migraciones recién cuando no quede ninguna copia nueva: sin la ruta, un cambio que deja la señal no se guarda.

## Pendiente

- **Borrar en el próximo despliegue** `tenant.list_whatsapp_organizations_with_due_broadcasts` y `tenant.list_whatsapp_organizations_with_broadcast_work`, que solo lee la versión anterior.
- **Avisar que una difusión espera por el límite diario.** Hoy figura «Enviando» o «Programada», con sus pendientes. Si se avisa, y a quién, lo decide Ezequiel.
