---
title: "Turnos"
icon: "repeat"
description: "Qué pasa entre una pregunta y su respuesta."
---

<Tip>¿Querés usar o probar esta función? [Ver el manual](/manual/asistente/preguntar) · [Recorridos de QA](/manual/pruebas/index)</Tip>

Cómo se admite, encola y corre un turno, qué pasa con lo que no entra en un pedido, la respuesta en vivo por SSE y cómo se llama al proveedor y se clasifican sus fallas. Lo común del módulo (accesos, rutas y errores) está en el [resumen](/features/asistente).

## Turnos

**La vida de una consulta:**

```mermaid
%%{init: {'theme':'base','themeVariables':{'primaryColor':'#EEF2FF','primaryBorderColor':'#4F46E5','primaryTextColor':'#312E81','lineColor':'#4F46E5','edgeLabelBackground':'#EEF2FF','fontSize':'15px'},'flowchart':{'nodeSpacing':24,'rankSpacing':34,'padding':9,'wrappingWidth':150}}}%%
flowchart TD
  A["La persona manda una consulta"] -->|"No hay lugar"| B["En espera"]
  A -->|"Hay lugar"| C["Respondiendo"]
  B -->|"Se libera un lugar"| C
  C -->|"Termina bien"| D["Completa"]
  C -->|"Se corta antes"| E["Detenida o con falla"]
```

**Cómo se detiene y cómo se reintenta una consulta:**

```mermaid
%%{init: {'theme':'base','themeVariables':{'primaryColor':'#EEF2FF','primaryBorderColor':'#4F46E5','primaryTextColor':'#312E81','lineColor':'#4F46E5','edgeLabelBackground':'#EEF2FF','fontSize':'15px'},'flowchart':{'nodeSpacing':24,'rankSpacing':34,'padding':9,'wrappingWidth':150}}}%%
flowchart TD
  A["Consulta en espera o respondiendo"] -->|"La persona toca Detener"| B["«Detuviste la respuesta»: queda lo recibido"]
  A -->|"Falla o vence el plazo"| C["«El asistente no responde ahora»"]
  C -->|"Reintentar, si se puede"| D["Sale una consulta nueva"]
```

**Qué pasa si se corta la copia de la aplicación que atendía una consulta:**

```mermaid
%%{init: {'theme':'base','themeVariables':{'primaryColor':'#EEF2FF','primaryBorderColor':'#4F46E5','primaryTextColor':'#312E81','lineColor':'#4F46E5','edgeLabelBackground':'#EEF2FF','fontSize':'15px'},'flowchart':{'nodeSpacing':24,'rankSpacing':34,'padding':9,'wrappingWidth':150}}}%%
flowchart TD
  A["Se corta la copia que la atendía"] --> B["Vence su reserva y la toma otra copia"]
  B -->|"No había llamado al modelo"| C["La responde desde el principio"]
  B -->|"Ya lo llamó o venció plazo"| D["Se cierra con falla, sin volver a llamar"]
```

- **La admisión** captura el actor del servidor, relee autorización, aviso, versión y adjuntos, reserva cupo y costo, y guarda los dos mensajes, el turno y su trabajo técnico (`AssistantTurnWorks`, sin textos ni claves) en un commit. Hay un solo turno pendiente o en curso por conversación: otro da 409 `Assistant.Turn.InProgress`.
- **Idioma de las lecturas.** `AssistantTurnRunner` usa el [idioma de la cuenta revalidada](/rules/textos-y-traducciones#qué-cultura-se-usa) en cada lectura. El monitor lo obtiene por separado porque arranca sin heredar el contexto del turno. `AssistantTurnRevocationTests` contrasta los [avisos](/manual/identidad/avisos) con la campana y comprueba que perder el permiso interrumpe la entrega.
- **La cola:** el mismo commit guarda el evento `ExecuteAssistantTurn` en PostgreSQL. El publicador envía la referencia a la cola `assistant` de RabbitMQ ([ADR 0083](/decisions/0083-transporte-rabbitmq)). Cada copia corre hasta `AssistantTechnicalLimits.TurnsPerCopy` turnos; el consumidor reserva su turno con `FOR UPDATE SKIP LOCKED` y un lease corto que el claim extiende. Dos copias nunca toman el mismo.
- **Consultas a la vez** (`AssistantTurnPlaces`, [0064 §12](/decisions/0064-reglas-de-toda-la-ia)): un tope por organización y otro entre todas las que usan la clave de Plataforma, que se cambian en la configuración de Plataforma. La que no tiene lugar queda en espera sin ocupar el oyente; la despierta la que termina. El plazo del turno corre desde que empieza, y detener una en espera la cierra enseguida. Los turnos del canal de WhatsApp no ocupan estos lugares.
- **Autorización del worker.** Al comprobar el aviso, `AssistantNoticePolicy` agrupa la lectura de [versiones de caché](/rules/cache) para documentos legales, habilitación del módulo y permisos. Con la caché de Empresa cargada alcanza una lectura para esa decisión. El alcance se cierra aunque se deniegue el acceso. La próxima autorización vuelve a comprobar las versiones, incluso si la misma persona sigue en el mismo turno o cambia de organización.
- **Herramientas y reportes de Empresa.** Al preparar cada lista, `CapabilityInvoker` filtra por acceso y requisitos. El asistente comprueba una vez por lista la sesión, la organización, los documentos legales, el aviso y los permisos efectivos. Comprueba cada módulo requerido y aplica todos los permisos de cada elemento. Descarta las lecturas al terminar la lista. Antes y después de ejecutar una lectura vuelve a autorizar con los permisos vigentes y el alcance de la empresa indicada. Lo verifican `AssistantAccessPolicyTests`, `AssistantExecutionActorBusinessTests` y `AssistantDynamicAuthorizationTests`.
- **Permiso quitado mientras contesta.** Cada guardado de texto, cada llamada nueva al modelo, el título y el cierre vuelven a mirar lo que la respuesta ya consultó (`AssistantReadRequirement`): sus permisos, todos los módulos de la lectura y sus empresas, con una sola lectura de permisos. Si falta algo, cierra con `Assistant.Turn.AccessRevoked`. Lo que ya se guardó queda y la conversación sigue. Sin nada consultado no suma ninguna lectura.
- **El turno** (`AssistantTurnRunner`): el proveedor corre fuera de toda transacción; cada fase que escribe (claim, llamada, checkpoint, herramienta, cierre, recuperación) tiene su propia transacción. Hasta `MaxCallsPerTurn` llamadas, título incluido, y `MaxToolCallsPerStep` herramientas por paso, dentro de `MaxInputTokens` ([qué pasa con lo que no entra](#lo-que-no-entra-en-un-pedido)) y `MaxOutputTokens`. Los datos de una herramienta nunca son instrucciones.
- **El lease** dura `LeaseDuration` y se renueva con un latido mientras espera al proveedor; el plazo técnico es `TurnTimeout` (`AssistantOptions`). El monitor se despierta al recibir Detener o al renovar la reserva (10 s por defecto). Al renovar revalida la cuenta, los permisos, el aviso y la habilitación. Un trabajo recuperado que ya llamó al proveedor cierra `Failed` sin repetir la llamada y conserva el costo estimado.
- **Al arrancar**, `AssistantTurnSafetyNetParticipant` recupera por páginas los turnos listos sin señal propia. Primero atiende las señales perdidas y después los turnos que esperan cupo. El consumidor reclama cada turno antes de procesarlo.
- **Cerrar la pestaña** o cambiar de conversación corta solo la lectura: el turno sigue y se guarda. Reabrir la conversación recupera el parcial o el final. Reintentar es un turno nuevo con otra clave.
- **El título** lo genera, tras la primera respuesta, el modelo elegible más barato; si falla queda uno determinista, y nunca pisa un nombre que puso la persona.
- **Versiones del motor** (`AssistantTurnWork.EngineVersion`, [0064 §6](/decisions/0064-reglas-de-toda-la-ia)): una copia toma solo las que conoce; lo vencido se cierra y devuelve el cupo.

| Versión | Turno |
|---|---|
| 1 | Inicio sin acciones |
| 2 | Inicio con acciones selladas |
| 3 | canal de WhatsApp |
| 4 | Inicio con audio o autoría, o canal con autoría |
| 5 | Inicio que puede derivar un pedido a la autoría; se escribe solo con `Assistant:Authoring:HomeHandoffWritesEnabled` |
| 6 | Inicio o ícono con la pantalla de referencia; se escribe solo con `Assistant:Context:WritesEnabled` |

- **Una conversación ilegible** (un rol o estado que esta versión no conoce) sale `available: false`; leerla, exportarla o escribirle da 409 `Assistant.Conversation.Unavailable`, y se puede borrar.
- **El apagado** deja de tomar turnos y lo no reservado vuelve a pendiente. **Planeado (E10):** el estado `Interrupted` para el turno que no termina antes del apagado; hoy no existe.

### Cuando falta elegir una empresa

Si hay varias empresas posibles, el turno se detiene y ofrece las que puede consultar esa persona. La respuesta conserva en su contexto la pregunta, la consulta con su versión, los argumentos y los identificadores ofrecidos. Si se repite un nombre, cada botón incluye una referencia tomada del identificador de esa empresa. Al abrir el historial se leen los nombres en lote y se comprueban los permisos por mensaje antes y después de la lectura. La pérdida de acceso a una opción de una pregunta anterior no invalida las de otra pregunta.

El clic envía `choice.messageId` (el mensaje que ofreció las opciones) y `choice.choiceId` (la empresa) con la versión vigente de la conversación, sin texto ni adjuntos. Una API anterior rechaza el mensaje vacío. El servidor verifica el vínculo con la cuenta, el chat y la pregunta, al admitir y al tomar el turno. Si cambió la consulta o ya no hay permiso, la elección se rechaza. El turno de elección requiere el motor 7. Ejecuta la lectura original con la empresa elegida y entrega al modelo su resultado sin ofrecerle herramientas para cambiar la selección. Los controles de acceso siguen vigentes hasta entregar la respuesta.

El historial marca estos mensajes con `isChoice`. Un reintento de red conserva la elección y la clave del envío. Para repetir una elección que terminó con error se vuelve a usar la opción, sin convertir la etiqueta en texto libre.

## Lo que no entra en un pedido

Cada pedido al modelo tiene un tope, `AssistantTechnicalLimits.MaxInputTokens`, y de él sale lo que se reserva por consulta. `AssistantTurnContextGuard` lo controla antes de cada llamada. Cuenta un token por byte de lo que viaja, que siempre es más de lo que se cobra. Por eso importa cuánto pesan los datos: `AssistantProviderJson` escribe los acentos tal cual y no manda los campos vacíos de cada fila.

| Qué no entra | Qué pasa |
|---|---|
| La conversación o los adjuntos, por sí solos | la persona lee `Assistant.Provider.ContextTooLarge` y no se llama al modelo |
| Lo que devolvió una herramienta, también si entra pero no deja lugar para que la respuesta siga | la respuesta sigue. A la IA le llega un aviso en su lugar: que lo pida con menos filas, de a una página o con un filtro y, si ya lo hizo, que le diga a la persona que achique la consulta o empiece una conversación nueva. Si va a leerlo en la última de sus `MaxCallsPerTurn` llamadas, le dice que ya no puede volver a pedirlo |
| Una de varias herramientas del mismo paso | el aviso va solo en esa. Cada una tiene guardado el lugar de su respuesta, así que la primera no deja afuera a las demás |
| Lo que la IA escribe para pedir algo más, si aun con ese lugar no alcanza | la persona lee `Assistant.Provider.ContextTooLarge` |
| El registro de la pantalla desde la que se pregunta, si no deja ese lugar | va con `tooLarge` y su identificador, para que la IA pida la parte que le haga falta |

- **El pedido crece solo por el final.** El razonamiento de la IA vuelve en cada llamada del turno y vale solo con la conversación exacta que lo produjo: si cambia algo que ya se le mandó, el proveedor [puede rechazar el pedido](https://platform.claude.com/docs/en/build-with-claude/preserved-thinking/prefix-checks) y la persona se queda sin respuesta. Por eso nunca se achica lo que ya leyó. El lugar para seguir (`RoomToContinue`: lo que puede escribir en el paso siguiente y un aviso por cada herramienta) se guarda antes de darle cada lectura. En la última llamada no hace falta, porque después no sigue nada.
- **Lo que la IA no llegó a leer no queda anotado:** ni el enlace «Ver…», ni la consulta, ni las personas, ni los permisos que se vuelven a mirar mientras contesta. Un reporte que no entró no se guarda, así que puede pedir otro en la misma respuesta. Una propuesta aceptada llega siempre: ocupa menos que el aviso.
- **Descripción de las consultas.** La declaración enviada al modelo usa `.Prompt` cuando el área lo aporta y, en su defecto, `.Description`. El esquema compacto expresa los tamaños de página permitidos como una enumeración y el intervalo de páginas como texto. Se siguen validando los límites al ejecutar. MCP recibe la descripción y el esquema completos.
- **Lo que va en cada pregunta** (las instrucciones, las herramientas y las listas de acciones y de reportes) tiene su propio tope en `AssistantTurnRoomTests`, que arma el pedido con el catálogo real de Empresa y todos los módulos prendidos. Falla si una lectura nueva lo pasa, o si veinte filas de Auditoría, de usuarios o de invitaciones ya no entran a la primera con ese lugar guardado. También compara la cuenta con lo que manda el adaptador de verdad, en el pedido entero y en cada herramienta sola, porque a quien tiene pocos permisos le van pocas.

## Respuesta en vivo (SSE)

El turno responde `200 text/event-stream` después del preflight: un `POST` con bearer, nunca un `EventSource` anónimo. Cada evento lleva `id: <turnId>:<secuencia>` y en `data` solo su JSON; hay un comentario de latido cada `StreamHeartbeatInterval` y `Cache-Control: no-store`. El lector se despierta por señal (memoria y Redis, `RedisAssistantTurnNotifier`) y al reconectarse la suscripción. Con Redis disponible, el latido HTTP no lee la base. Si falta la suscripción remota, el lector activo comprueba el turno en el latido HTTP (15 s por defecto). Al cumplirse `TurnTimeout` más `FinalizationTimeout` desde la apertura hace una lectura única por si faltó el evento final. Si el turno sigue en cola mantiene abierto el canal. Cualquier réplica puede entregar los eventos guardados en PostgreSQL.

El lector autoriza cada lote antes de leerlo y antes de entregarlo. Consulta juntos el turno y su vínculo con la respuesta, con filtros por propietario, tipo de acceso y organización cuando corresponde. Solo trae la respuesta completa al finalizar. Si hay un evento de título, consulta la versión y si hubo una edición manual para respetarla. Al final verifica la privacidad de las personas involucradas y que el turno siga accesible. La conexión se libera entre consultas, sin retenerla mientras se esperan novedades.

| Evento | Datos | Cuándo |
|---|---|---|
| `start` | `turnId`, `userMessageId`, `assistantMessageId`, `conversationVersion` | antes del primer texto |
| `queue` | `waiting`, `ahead` | mientras espera lugar, cuando cambia, y al empezar |
| `delta` | `turnId`, `sequence`, `text` | cada fragmento de la respuesta, nunca argumentos de herramientas |
| `tool` | `turnId`, `toolKey`, `state`, `labelKey` | estado de una lectura («Consultando…»), sin resultados |
| `title` | `conversationId`, `title`, `version` | el título automático |
| `done` | `TurnResult` | resultado durable `Complete` o `Stopped`, con uso y costo |
| `error` | `code`, `traceId`, `retryAfter?` | después del 200 nunca cambia el estado HTTP: el turno queda `Failed` con lo recibido |

## Proveedor y fallas

- **El cliente** (`AnthropicChatClientFactory`, `AnthropicChatClientBuilder`) se arma por pedido con la clave de la clave que paga el turno, sobre el transporte nombrado `Assistant.Anthropic`, sin reintentos del SDK ni de ServiceDefaults, con `ProviderTimeout` y 10 s para conectar (`AssistantProviderConnectHandler`), sin seguir redirecciones y nunca con una transacción abierta.
- **El único reintento:** un 429 que llega antes del primer texto se repite una vez, con `Retry-After` corto, si el turno sigue autorizado.
- **Las fallas** las separa `AssistantProviderFailureClassifier` por estado HTTP o transporte: `CredentialRejected`, `Limited`, `ModelRejected`, `Rejected`, `Uncertain` (el pedido pudo salir) y `Unavailable`. Una clave que no se descifra (`KeyUnreadable`) o un proveedor desconocido (`Assistant.Provider.UnsupportedProvider`) frenan antes de reservar cupo.
- **Quién ve qué** (`AssistantProviderIssuePolicy`): con la clave de Plataforma, la persona y la organización ven `Assistant.Provider.PlatformUnavailable` y lo arregla el operador; con la propia, el Dueño ve la falla concreta en `providerIssue` de su configuración (`AssistantSettingsBuilder`). La última falla vive en `AssistantPlatformProviderIssues` y `AssistantOrganizationProviderIssues`, fuera de la configuración versionada, y se limpia cuando el proveedor responde o se guarda la configuración.
- **Lo que va al proveedor:** la hora del pedido y la zona del perfil al final del último mensaje (`AssistantRequestTimeBuilder`); nunca respuestas, documentos ni mensajes de otras personas. El uso se registra sin caché (el pedido no manda `cache_control`).

---

*Revisado el 28/12/2026.*
