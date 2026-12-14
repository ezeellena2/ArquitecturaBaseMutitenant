# Asistente

**Revisado:** 2026-12-13

Módulo quitable `assistant`: un chat con IA en el Inicio de cada acceso (persona, organización y Plataforma) que lee con los permisos de quien pregunta, prepara cambios que la persona confirma en la pantalla de siempre y arma reportes. También contesta los chats de WhatsApp en modo Asistente. Cómo lo usa una persona: [manual del Asistente](../manual/asistente/index.mdx).

Decisiones: [0048](../decisions/0048-asistente.md), [0049](../decisions/0049-precisiones-whatsapp-y-asistente.md), [0064](../decisions/0064-reglas-de-toda-la-ia.md) (reglas de toda la IA), [0068](../decisions/0068-acciones-del-asistente.md) y [0074](../decisions/0074-ia-integral-reportes-y-mcp.md).

## Accesos y permisos

| Acceso | Chat | Gestión | Se prende con |
|---|---|---|---|
| Persona (`/api/me/assistant`) | implícito, sin roles | — | `personalEnabled` de Plataforma (apagado de entrada) |
| Empresa (`/api/organization/assistant`) | `assistant.use` | `assistant.configure` (configuración y uso) | el módulo `assistant` de la organización (`[FeatureGate]`) |
| Plataforma (`/api/platform/assistant`) | `platform.assistant.use` | `platform.assistant.configure` (configuración y modelos), `platform.assistant.read` (uso) | la instalación del módulo |

- `assistant.use` está en todos los roles de sistema, también Administrador de empresa (`SystemRoles.CreateCompanyAdmin`); `assistant.configure`, solo en Dueño. Una asignación de empresa activa proyecta `assistant.use` a la organización (`Permissions.OrganizationProjectedFromCompany`), sin elevar nada más.
- La política por organización (`AssistantOrganizationPolicy`, solo `AllowOwnKey`) se lee con `platform.tenants.read` y se cambia con `platform.tenants.manage`, con motivo y `SecurityEvent`.
- Apagado o retirado, el módulo responde 404 `Http.NotFound`, sin nombrarse. Un recurso de otra persona u organización también es 404, aunque quien pide sea Dueño u operador con todos los permisos.
- Conversaciones, mensajes, adjuntos, turnos, propuestas, reportes, configuración de la organización y uso viven en `tenant`, con RLS forzado; el historial de los operadores, el catálogo de modelos, la configuración global y la aceptación del aviso, en `platform`. Los declara el contribuidor del módulo, así que sin él no existen esas tablas.

## Rutas

El OpenAPI generado es la fuente de cuerpos, ejemplos y errores por campo. Toda entrada HTTP está en `Api/Modules/Assistant/Contracts`.

Las rutas del chat se repiten igual en los tres lados: `/api/organization/assistant`, `/api/me/assistant` y `/api/platform/assistant`; la tabla las muestra con el de Organización.

| Método y ruta | Permiso además del uso del lado | Qué hace |
|---|---|---|
| `GET /api/organization/assistant` | — | El estado (`AssistantStateResponse`): configurado, modelos, consultas rápidas, cupo del día y su corte, tope del mes, aviso, retención, topes de adjuntos y, en Empresa, `audioRecording`. |
| `POST /api/organization/assistant/notice` | — | Acepta el aviso de IA de esa versión («Entendido»), después de los documentos legales vigentes. |
| `GET`, `POST /api/organization/assistant/conversations` | — | Lista con cursor (20 por defecto, 100 como mucho, filtro `saved`) y crea una conversación vacía, sin llamar a la IA. |
| `GET`, `PUT`, `DELETE /api/organization/assistant/conversations/{id}` | — | Lee con los mensajes en orden (50 por página), renombra o guarda con `version`, y borra con sus archivos. |
| `POST …/conversations/{id}/messages` | — | Admite un turno y responde el stream SSE; la repetición de un turno terminado devuelve su `TurnResult` en JSON. |
| `POST …/conversations/{id}/turns/{turnId}/stop` | — | Detiene el turno; el resultado queda `Stopped`. |
| `POST /api/organization/assistant/quick/{key}` | los de la lectura | Consulta rápida: corre una lectura fija sin proveedor, sin cuota ni costo, y crea la conversación si falta. |
| `PUT …/messages/{messageId}/feedback` | — | «Me sirvió» o «No me sirvió» sobre una respuesta propia. |
| `POST`, `GET`, `DELETE …/conversations/{id}/attachments[/{attachmentId}]` | — | Sube un archivo (multipart, uno por pedido), lo descarga privado (`no-store`, `nosniff`) o borra uno pendiente. |
| `GET …/conversations/{id}/export?format=markdown\|pdf` | — | Descarga la conversación propia. |
| `POST /api/organization/assistant/audio`, `GET …/audio/{requestId}[/file]` | — | Sube un audio para transcribir (202), consulta su estado (`Pending`, `Ready`, `Failed`) y lo descarga. Solo Empresa. |
| `GET …/proposals/{id}`, `POST …/proposals/{id}/attempts`, `POST …/proposals/{id}/applied` | — | Propuestas de acciones: [abajo](#acciones-crear-editar-y-eliminar). Solo Empresa. |
| `GET …/reports/{id}`, `POST …/reports/{id}/export` | el del dataset | Reportes: [Reportes](reportes.md). Solo Empresa. |
| `GET`, `PUT /api/organization/assistant/settings` | `assistant.configure` | Configuración de la organización. |
| `GET /api/organization/assistant/usage` | `assistant.configure` | Uso del mes por día o por persona. |
| `GET`, `PUT /api/platform/assistant/settings` | `platform.assistant.configure` | Configuración global. |
| `GET /api/platform/assistant/usage` | `platform.assistant.read` | Uso del mes por organización, más Personas y Operadores. |
| `GET`, `POST /api/platform/assistant/models`, `PUT /api/platform/assistant/models/{id}` | `platform.assistant.configure` | Catálogo de modelos y precios. |
| `GET`, `PUT /api/platform/tenants/{tenantId}/assistant/policy` | `platform.tenants.read` / `.manage` | `allowOwnKey` de una organización. |

- El módulo se prende y apaga con el contrato de Módulos (`/api/platform/tenants/{id}/features/{featureKey}` con la clave `assistant`): ver [Módulos habilitados](../rules/modulos-habilitados.md).
- No hay ruta para borrar un modelo (se da de baja), ni URL pública de un adjunto, ni herramientas que guarden datos del negocio: el asistente lee, propone y arma reportes.
- Los `POST` que crean llevan `Idempotency-Key` ([idempotencia](../rules/idempotencia.md)); las escrituras con `version` responden 409 `General.ConcurrencyConflict` si otro cambió antes.

## Estado y configuración

- **`configured`** exige clave, un modelo activo compatible con el esfuerzo y, con la clave propia, la política y un Dueño con correo verificado. Sin eso, el chat responde `Assistant.Settings.NotConfigured` y las consultas rápidas siguen andando. `canConfigure` mide su propio permiso. Leer el estado no acepta el aviso ni crea períodos.
- **Dos claves por organización** (`mode`): `PlatformKey` paga Plataforma con sus topes; `OwnKey` usa la clave de Anthropic de la organización, si su política lo permite (`Assistant.Settings.OwnKeyNotAllowed`), y entonces la organización fija sus topes. Con la de Plataforma, tocar los topes da `Assistant.Settings.PlatformLimitsReadOnly`. Guardar `OwnKey` exige un Dueño activo con correo verificado (`Assistant.Settings.AlertRecipientRequired`), porque a él van los avisos del tope.
- **La clave** es de solo escritura: entra con `keyAction: replace` y las respuestas dan solo `hasKey` y `maskedKeySuffix` (los últimos 4). Se guarda cifrada con el anillo de claves de IA (`AiKeyRingControl`, [ADR 0065](../decisions/0065-contenido-del-chat-cifrado.md)); los pedidos con secretos o texto tienen el `ToString` redactado.
- **Plataforma** fija el modelo por defecto, los modelos que pueden elegir las organizaciones, el esfuerzo, el cupo diario por persona, el tope mensual por organización y el de todas las personas (solo USD), si las personas pueden usarlo, la retención, las consultas a la vez y los máximos del asistente de WhatsApp. Los valores de entrada están en `AssistantFeature`, `AssistantTurnPlaces` y `AssistantAgentLimits`.
- **El catálogo de modelos** (`AssistantModelPrice` con `ModelTechnical`) se edita en la base, sin reinicio: precios por millón, capacidades, esfuerzos, límites de tokens y tarifas de caché. Se ofrece para el chat un modelo Anthropic activo con texto, herramientas y pensamiento adaptativo que entre en los límites técnicos del turno (`AssistantTechnicalLimits`); el resto se guarda sin ofrecerse. Cada turno sella su modelo y sus precios: editarlos no recalcula lo consumido ([ADR 0051](../decisions/0051-precision-tecnica-de-costos-ia.md)).

## Cupos, topes y uso

- **El cupo diario** es por persona y organización, también con la clave de Plataforma: una persona en dos organizaciones tiene dos cupos. Corta a la medianoche de la zona de la organización o, fuera de una, de la zona del perfil (`AssistantQuotaDayResolver`). Al agotarse: 429 `Assistant.Limit.DailyReached` con `dailyLimit`, `dailyResetAtUtc` y `Retry-After`. El estado da `remainingMessages` solo cuando quedan 10 o menos.
- **El tope mensual** es de la organización y de la clave que paga, por su mes lógico (`AssistantBudgetMonth`): 429 `Assistant.Limit.MonthlyReached`. El tope de Personas es uno solo para el espacio personal de todas las cuentas, por mes UTC, contado bajo un lock global: 429 `Assistant.Limit.PersonalMonthlyReached`, sin montos.
- **Qué cuenta:** lo intentado cuenta aunque termine incierto; el cupo vuelve solo si el turno venció sin reservar un paso con el proveedor. Antes de leer el cuerpo de una subida se miran el cupo y el tope.
- **El progreso del mes** (`monthlyBudgetProgress`) sale del costo confirmado y del presupuesto de la misma clave en una sola lectura; la persona no ve los montos globales (`monthlyUsedCost` es `null` en el acceso personal).
- **Avisos del tope** (`AssistantBudgetAlerts`, por outbox): al 80 % y al 100 %, una vez por organización, clave y mes. Con la clave propia van a los Dueños con correo verificado; con la de Plataforma y el de Personas, al correo de soporte. Son seis correos con el armado común de avisos (`AssistantBudgetAlertNoticeBuilder`), con montos y fechas de `DisplayFormatter` y un botón a «Ver el uso» o «Revisar configuración».
- **Uso** (`IAssistantUsageService`) lee el registro técnico de operaciones completadas: una consulta por operación, con sus llamadas y su título, y conserva el costo después de borrar el contenido. Empresa agrupa por día o por persona; Plataforma, por organización y clave, más un renglón para Personas y otro para Operadores, sin nombres globales ni contenido. No exige `assistant.use`, aviso, clave ni modelo, y no escribe.

## Turnos

- **La admisión** captura el actor del servidor, relee autorización, aviso, versión y adjuntos, reserva cupo y costo, y guarda los dos mensajes, el turno y su trabajo técnico (`AssistantTurnWorks`, sin textos ni claves) en un commit. Hay un solo turno pendiente o en curso por conversación: otro da 409 `Assistant.Turn.InProgress`.
- **La cola:** el mismo commit encola `ExecuteAssistantTurn` en la cola `assistant` de Wolverine ([ADR 0076](../decisions/0076-mensajeria-y-trabajos-programados.md)). Cada copia corre hasta `AssistantTechnicalLimits.TurnsPerCopy` turnos; el consumidor reserva su turno con `FOR UPDATE SKIP LOCKED` y un lease corto que el claim extiende. Dos copias nunca toman el mismo.
- **Consultas a la vez** (`AssistantTurnPlaces`, [0064 §12](../decisions/0064-reglas-de-toda-la-ia.md)): un tope por organización y otro entre todas las que usan la clave de Plataforma, que se cambian en la configuración de Plataforma. La que no tiene lugar queda en espera sin ocupar el oyente; la despierta la que termina. El plazo del turno corre desde que empieza, y detener una en espera la cierra enseguida. Los turnos del canal de WhatsApp no ocupan estos lugares.
- **El turno** (`AssistantTurnRunner`): el proveedor corre fuera de toda transacción; cada fase que escribe (claim, llamada, checkpoint, herramienta, cierre, recuperación) tiene su propia transacción. Hasta `MaxCallsPerTurn` llamadas, título incluido, y `MaxToolCallsPerStep` herramientas por paso, dentro de `MaxInputTokens` y `MaxOutputTokens`. Los datos de una herramienta nunca son instrucciones.
- **El lease** dura `LeaseDuration` y se renueva con un latido mientras espera al proveedor; el plazo técnico es `TurnTimeout` (`AssistantOptions`). Un monitor revisa Detener, permisos, cuenta, aviso y habilitación. Un trabajo recuperado que ya llamó al proveedor cierra `Failed` sin repetir la llamada y conserva el costo estimado.
- **La red de seguridad** (`AssistantTurnSafetyNetParticipant`) vuelve a encolar al arrancar y cada 15 minutos los turnos pendientes o con lease vencido.
- **Cerrar la pestaña** o cambiar de conversación corta solo la lectura: el turno sigue y se guarda. Reabrir la conversación recupera el parcial o el final. Reintentar es un turno nuevo con otra clave.
- **El título** lo genera, tras la primera respuesta, el modelo elegible más barato; si falla queda uno determinista, y nunca pisa un nombre que puso la persona.
- **Versiones del motor** (`AssistantTurnWork.EngineVersion`, [0064 §6](../decisions/0064-reglas-de-toda-la-ia.md)): una copia toma solo las que conoce; lo vencido se cierra y devuelve el cupo.

| Versión | Turno |
|---|---|
| 1 | Inicio sin acciones |
| 2 | Inicio con acciones selladas |
| 3 | canal de WhatsApp |
| 4 | Inicio con audio o autoría, o canal con autoría |
| 5 | Inicio que puede derivar un pedido a la autoría; se escribe solo con `Assistant:Authoring:HomeHandoffWritesEnabled` |

- **Una conversación ilegible** (un rol o estado que esta versión no conoce) sale `available: false`; leerla, exportarla o escribirle da 409 `Assistant.Conversation.Unavailable`, y se puede borrar.
- **El apagado** deja de tomar turnos y lo no reservado vuelve a pendiente. **Planeado (E10):** el estado `Interrupted` para el turno que no termina antes del apagado; hoy no existe.

## Respuesta en vivo (SSE)

El turno responde `200 text/event-stream` después del preflight: un `POST` con bearer, nunca un `EventSource` anónimo. Cada evento lleva `id: <turnId>:<secuencia>` y en `data` solo su JSON; hay un comentario de latido cada `StreamHeartbeatInterval` y `Cache-Control: no-store`. El lector se despierta por señal (memoria y Redis, `RedisAssistantTurnNotifier`) y, sin Redis, mira cada `StreamPollInterval`. Cada frame se lee de PostgreSQL, así otra copia puede servirlo, y se reautoriza.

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

## Adjuntos y exportación

- **Subir** verifica la firma (PNG, JPEG, WebP, PDF; en Empresa, además DOCX, XLSX y CSV para armar) y el tamaño real, hasta `MaxAttachmentBytes` y `MaxAttachments` por mensaje (`AssistantTechnicalLimits`). El archivo va al almacén del núcleo ([archivos](../rules/archivos.md)), privado y sin URL pública.
- **El lugar de subida** (`[AssistantUploadSlot]`, `AssistantUploadOptions`) no gasta la cuota de conversación: un lugar por persona y una cola corta por copia en la que una organización ocupa pocos lugares, con plazo para el cuerpo. Da `Assistant.Attachment.UploadBusy`, `UploadQueueFull` o `UploadTimedOut`.
- **Pendientes:** una conversación acepta hasta `MaxUnboundAttachmentsPerConversation` adjuntos sin mensaje subidos en la ventana `UnboundAttachmentWindow` (`Assistant.Attachment.TooManyPending`); los que quedan sin mensaje pasado `UnboundAttachmentLifetime` los borra la retención.
- **El contexto** (`AssistantTurnContextGuard`) mide el pedido entero antes de cada llamada que se cobra: las imágenes por sus dimensiones reales y los PDF por páginas y flujos, leídos de sus bytes sin abrirlos con una librería; un PDF cifrado o con filtros que no se pueden medir no entra. Si no entra: `Assistant.Provider.ContextTooLarge`, sin llamar al proveedor.
- **Exportar** arma Markdown UTF-8 o un PDF A4 con el generador común, solo con los mensajes de la persona y del asistente: sin herramientas, claves ni bytes de adjuntos. Corre local, fuera de la cuota del modelo.

## Conversaciones, retención y bajas

- **La retención** (`AssistantRetentionJob`) borra las conversaciones sin actividad pasado el plazo global, también con el módulo apagado, salvo las guardadas. Toma el lock de la conversación y relee si se guardó; leer no renueva la actividad. La limpieza física de archivos va después del commit, con reintentos.
- **Borrar** una conversación cancela su turno y purga en la misma operación mensajes, adjuntos, audios y lecturas.
- **El título automático y la actividad** van en una fila aparte, así completar un turno no le da un 409 a quien está renombrando.
- **La repetición de un pedido** (idempotencia) guarda el original 24 horas desde su creación (`AssistantSnapshotRetentionJob`); después queda solo el vínculo técnico, sin contenido, para que la misma clave no repita el efecto.
- **Una cuenta borrada** citada en una conversación (`AssistantConversationPolicy.InspectDeletedSubjectsAsync`): sin guardar, la conversación desaparece y responde 404 `Assistant.Conversation.NotFound`; guardada, queda legible y exportable con `hasDeletedAccount`, de solo lectura, y la exportación reemplaza su nombre por «[Cuenta borrada]».
- **Los enlaces** de un mensaje (`AssistantLink`) son de una lista cerrada de pantallas; el historial descarta, al leer, los que la persona ya no puede abrir, sin dejar de mostrar la conversación.
- **La baja de la cuenta** borra también las guardadas y conserva solo la contabilidad agregada, desvinculada de la persona.

## Privacidad del contexto histórico

- Cada mensaje del asistente guarda, en una tabla privada, las cuentas que citan sus lecturas (`SubjectUserIds`) y si se conocen (`PrivacySubjectsKnown`). Las registra la consulta rápida, el turno, la propuesta o el reporte; nunca se deducen buscando nombres en el texto.
- Antes de reservar y al tomar el turno se revalidan esas cuentas sobre los mensajes admitidos (`ContextMessageIds`). Una cuenta con la baja empezada, ausente o sin origen verificable rechaza el envío con `Assistant.Conversation.NotFound`, sin llamar al proveedor ni cobrar.
- Un mensaje viejo sin sujetos conocidos no puede alimentar al modelo.

## Lecturas y reportes

- **Las lecturas** salen del catálogo de capacidades ([Reportes](reportes.md#catálogo-de-capacidades)): cada `ReadSource` de área declara las suyas y `AssistantToolCatalog` arma una herramienta por lectura, todas con la misma clase adaptadora (`AssistantCapabilityTool`). `CapabilityInvoker` autoriza antes y después de leer, en una transacción de solo lectura. El módulo aporta `help_article` y las lecturas de uso e interacciones; WhatsApp aporta su fuente de interacciones de personas (`WhatsAppConsumerInteractionSource`).
- **Un rechazo vuelve como dato:** un error de validación o de algo que no existe, con quien pregunta todavía autorizado, vuelve al modelo como `{code, outcome: "rejected"}` y el turno sigue; perder el acceso, el permiso o el turno lo corta.
- **Los reportes:** la lista precargada `report_datasets`, la herramienta `report` (uno por turno, `Assistant.Report.OnePerTurn`), la tarjeta y la descarga están en [Reportes](reportes.md).

## Acciones: crear, editar y eliminar

**La regla** ([ADR 0068](../decisions/0068-acciones-del-asistente.md)): la IA prepara, la persona confirma en la pantalla de siempre y guarda por la ruta de siempre. El asistente no tiene un camino propio para escribir. Las propuestas existen solo en el acceso Empresa.

- **Cada área declara sus acciones** en su `<Área>ActionSource` (`IAssistantActionSource`): id con versión (`users.invite@1`), el requisito de la ruta que guarda, los campos de la pantalla con una lista cerrada de tipos y cómo se confirma. La fuente resuelve y valida sin guardar, en el alcance de solo lectura. Cada acción se documenta en la ficha de su área; la lista completa la genera `docs/contracts/assistant-actions.json`.
- **Solo calificadas:** el registro (`AssistantActionCatalog`) filtra por acceso, módulo, permisos efectivos y calificación, y el turno sella las que ofrece (`OfferedActions`, motor 2). La lista de calificadas, `Application/Modules/Assistant/Actions/qualified-actions.json`, está vacía: **hasta la calificación con un modelo real (E10), el chat del Inicio no ofrece acciones** y solo lee.
- **Tres herramientas fijas:** `assistant_actions` (la lista precargada, un dato y nunca una instrucción), `read_action` (los campos de una acción y las opciones de un campo, de a una página de `AssistantActionLimits`) y `propose_action` (una propuesta por turno, hasta `MaxProposalFields` campos).
- **`propose_action`** devuelve `accepted` con el `proposalId`, o `rejected` con `Assistant.Action.NotAvailable` (fuera del sello o sin el permiso), `.Invalid` (con la ruta de cada campo) u `.OnePerTurn`. Elegir por nombre y resolver dudas (`Assistant.Action.Doubt.Similar`) es de `AssistantActionInputs`; empresas y roles por nombre, de `CompanyActionResolver` y `RoleActionResolver`.
- **La propuesta guardada** (`tenant.AssistantProposals`) va atada al mensaje y se borra con él. Guarda lo que escribió el modelo con el id resuelto y la versión del destino, nunca un nombre resuelto. Una nueva reemplaza a la anterior de su clase si esa no se aplicó.
- **`GET proposals/{id}`** vuelve a resolver todo con la fuente y calcula, sin guardarlo, el estado: `new`, `replaced`, `applied`, `unconfirmed` (hubo intentos y ninguno terminó bien dentro de la validez de la clave) o `unavailable` con su motivo (`version`, `module`, `permission`, `target`, `subject`).
- **`attempts`** da la clave de idempotencia del intento de guardar (la misma mientras no termine, otra después de un 4xx) y `AlreadyApplied` con `location` si una ya guardó. **`applied`** lo comprueba el servidor: al crear, una clave terminada bien; al quitar, que el destino ya no exista; al editar, que la versión de ahora sea la del cuerpo.
- **Al proveedor** van lo que dijo la persona, los tipos de acción, los campos y los nombres de las definiciones, nunca registros ni personas. Para sumar acciones: [agregar una acción](../guides/agregar-una-accion-al-asistente.md).

## Canal de WhatsApp

El mismo módulo contesta los chats de WhatsApp en modo Asistente; la atención, los equipos y los envíos son de [WhatsApp](whatsapp.md), y las sugerencias de formularios, de [Formularios](formularios.md).

- **Los resultados del puerto de canal** que WhatsApp traduce a sus motivos públicos son `Conversation.Agent.Unavailable` (el asistente no puede contestar), `Conversation.Agent.MonthlyLimitReached` (se llegó al tope del mes), `Conversation.Agent.Retryable` (el turno sigue en curso), `Conversation.Agent.Uncertain` (el pedido pudo llegar al proveedor sin respuesta usable) y `Conversation.Agent.ProviderFailed` (no se pudo preparar la respuesta), en `ConversationAgentErrors`.

## Casos de WhatsApp

- Con `whatsapp.manage`, la organización configura el perfil, el conocimiento confirmado, los casos y los límites por bandeja. Los rangos y valores de entrada están en `AssistantAgentLimits` y `ConversationAgentContractLimits`; Plataforma fija el máximo de cada límite (`AssistantModuleLimitContributor`, [módulos habilitados](../rules/modulos-habilitados.md)) y el valor de la organización se valida contra él.
- El conocimiento y el horario los valida `AssistantAgentPolicy.ValidateKnowledge` y `AssistantAgentHoursPolicy`.
- «Probar» usa lo guardado, acepta pocos mensajes y gasta el cupo diario y el presupuesto de la persona en la organización. Con `formrecords.read` muestra además el porqué y los datos propuestos.
- El turno automático usa el modelo calificado de `Assistant:Channel:ProviderModelId` y el presupuesto de la organización, en un alcance de lectura de su organización, sin cuenta de persona. «Armar desde un texto» prepara un borrador de regla con el mismo modelo, que la persona revisa y guarda.
- Errores: 400 `Assistant.Agent.Invalid` y `Assistant.Knowledge.Invalid` (en su campo); 503 `Assistant.Agent.Unavailable` (tope de IA del mes agotado o sin modelo habilitado); 409 `WhatsApp.Chat.NotAssistantMode`.

## Cómo responde

Un turno de WhatsApp sigue los pasos de la [ADR 0070](../decisions/0070-motor-que-contesta-whatsapp.md); el pedido lo arma `AssistantChannelTurnBuilder`.

- **La ráfaga:** los textos y audios transcriptos de un chat en modo Asistente, con la ventana de 24 horas abierta, esperan 4 s sin mensajes nuevos, con un tope de 15 s desde el primero, y se procesan juntos. Un audio espera su transcripción.
- **La historia** (`WhatsAppAssistantTurnReader`): hasta 10 mensajes de las últimas 24 horas que entraron o salieron de verdad, y hasta 10 acciones ya aplicadas.
- **Los candidatos:** hasta `StructuredFormOfferCandidate.MaxPerTurn` formularios, ordenados por nombre antes de cortar; los rechazados no vuelven hasta que pasa «Volver a ofrecer».
- **Las acciones** (`AssistantChannelProposalPolicy`): de 1 a 3, en el orden en que se pidieron, y un formulario va solo. Cada una se valida contra un caso activo de la bandeja; un texto fijo sale con el texto actual del caso.
- **Los topes** se cuentan por chat y día civil de la organización (`WhatsAppAssistantCounterGuard`), con los del asistente que contesta.
- **Nunca queda sin respuesta:** lo que no se puede contestar deriva con un mensaje fijo, atención manual y «Necesita una persona» con su motivo (`WhatsAppNeedsPersonReason`): la IA falló o una acción no validó, el tope de respuestas o de ofrecimientos del día, el tope de IA del mes, un caso que deriva o un audio que no se pudo transcribir. No deriva lo que todavía se puede reintentar ni un chat que ya tomó una persona.

## Asistentes por equipo

- En **WhatsApp › Asistentes**, con `whatsapp.manage`, se dan de alta, prueban, editan, dan de baja y reactivan asistentes secundarios. El alta copia el perfil, los casos y los límites del principal; el conocimiento es de la organización.
- El principal siempre existe y siempre está activo: si falta, abrir la lista lo crea con el nombre de la organización. El nombre de un asistente es único en la organización, sin distinguir mayúsculas, acentos ni espacios.
- El equipo guarda su asistente (`WhatsAppTeams.AssistantId`) como un id opaco: el asistente no conoce a los equipos. Los límites son los del asistente que contesta; el contador y los rechazos, del chat.
- Errores: 404 `Assistant.Agent.NotFound`; 400 `Assistant.Agent.NameDuplicate` (en `profile.name`); 409 `Assistant.Agent.PrimaryRequired` (dar de baja el principal); 400 `WhatsApp.Team.AssistantUnavailable`.
- Las acciones las declara `WhatsAppAgentActionSource`; reactivar no es una acción.

## Autoría y audio en Inicio

- **Armar con la IA:** en el Inicio de la organización, con los módulos Formularios y Asistente, `assistant.use` y `forms.manage` o `formcatalogs.manage`, el chat arma un formulario o un catálogo; «Armar con la IA» lo abre con el pedido preparado desde Formularios o Catálogos. Usa el modelo de `Assistant:Authoring:ProviderModelId` y la clave del turno.
- **La tarjeta de autoría** crea un borrador, un catálogo **Por aprobar** o abre la revisión de una importación, y el servidor vuelve a comprobar permisos al confirmar ([0056](../decisions/0056-lectura-de-documentos-con-ia.md), [0057](../decisions/0057-la-ia-propone-y-una-persona-crea.md)).
- **El audio:** el micrófono graba hasta `MaxAudioBytes`; el audio se guarda privado, se transcribe (`AssistantSpeechTranscriber`, [0055](../decisions/0055-transcripcion-de-audios.md)) y la transcripción que se ve en el hilo es la que recibe el turno. Cuenta en el presupuesto de la organización. Errores: `Assistant.Audio.NotFound`, `Unreadable`, `NotReady` y `RequestConflict`.

## Errores

Antes del stream son ProblemDetails con `code` y `traceId`; después, el evento `error`. Los textos en es y en están en `AssistantTexts.resx`; los 429 y 503 publican `Retry-After`.

| HTTP | Código | Texto |
|---|---|---|
| 404 | `Assistant.Conversation.NotFound`, `Attachment.NotFound`, `Turn.NotFound`, `Model.NotFound`, `Proposal.NotFound`, `Report.NotFound`, `Audio.NotFound` | «No encontramos esa conversación.» y sus pares |
| 409 | `Assistant.Conversation.Unavailable` | «Esta conversación no está disponible. Podés borrarla.» |
| 400 | `Assistant.Settings.NotConfigured` | «El asistente todavía no está configurado.» |
| 400 | `Assistant.Settings.KeyRejected` | «La clave no es válida.» |
| 403 | `Assistant.Settings.OwnKeyNotAllowed` | «La plataforma no habilitó tu propia clave.» |
| 400 | `Assistant.Settings.AlertRecipientRequired` | «Para usar la clave de tu organización, algún Dueño tiene que tener un correo verificado.» |
| 400 | `Assistant.Settings.PlatformLimitsReadOnly` | «Estos topes los fija la plataforma.» |
| 400 / 409 | `Assistant.Model.NotAllowed` / `Model.AlreadyExists` | «Elegí un modelo habilitado.» / «Ese modelo ya está en el catálogo.» |
| 400 | `Assistant.Notice.AcceptanceRequired` | «Leé el aviso antes de tu primera consulta.» |
| 429 | `Assistant.Limit.DailyReached`, `MonthlyReached`, `PersonalMonthlyReached` | «Usaste tus consultas de hoy.», «La organización llegó al tope del mes del asistente.», «El asistente llegó al cupo de uso de este mes.» |
| 409 | `Assistant.Turn.InProgress` | «Esperá o detené la respuesta actual.» |
| 400 / 413 | `Assistant.Attachment.UnsupportedType`, `TooLarge`, `TooMany`, `TooManyPending` | «Adjuntá una imagen o un PDF.», «El archivo pesa más de 10 MB.», … |
| 409 | `Assistant.Attachment.AlreadyUsed` | «Ese adjunto ya es de un mensaje.» |
| 429 / 400 | `Assistant.Attachment.UploadBusy`, `UploadQueueFull` / `UploadTimedOut` | «Ya estás subiendo un archivo. Esperá a que termine.», … |
| 400 | `Assistant.QuickQuery.NotAvailable` | «Esa consulta no está disponible.» |
| 503 y otros | `Assistant.Provider.Unavailable`, `CredentialRejected`, `Limited`, `ModelRejected`, `Rejected`, `Uncertain`, `KeyUnreadable`, `Assistant.Provider.UnsupportedProvider`, `PlatformUnavailable` | «El asistente no responde ahora.» y uno por falla |
| 400 | `Assistant.Provider.ContextTooLarge` | «La conversación o los adjuntos son demasiado grandes. Empezá una nueva.» |
| 500 | `Assistant.Export.Failed` | «No pudimos exportar la conversación.» |
| 409 | `Assistant.Proposal.Unavailable`, `AlreadyApplied`, `NotApplied` | «Esta propuesta ya no está disponible.», «Esta propuesta ya se guardó.», «No pudimos confirmar que se guardó.» |
| como dato | `Assistant.Action.NotAvailable`, `Invalid`, `OnePerTurn` | vuelven al modelo, no a la pantalla |
| 409 / 400 | `Assistant.Report.Unavailable`, `TooManyRows`, `OnePerTurn` | ver [Reportes](reportes.md#errores) |

## Carpetas

| Carpeta | Responsabilidad |
|---|---|
| `src/ArquitecturaBaseMultitenant.Domain/Assistant` | entidades, estados, límites del canal y errores |
| `src/ArquitecturaBaseMultitenant.Application/Modules/Assistant` | servicios, herramientas, acciones, lecturas propias, validación y textos |
| `src/ArquitecturaBaseMultitenant.Application/Modules/Assistant/Actions` | registro de acciones y lista de calificadas |
| `src/ArquitecturaBaseMultitenant.Infrastructure/Modules/Assistant` | proveedor, transcripción, worker de turnos, persistencia, correos, exportación y retención |
| `src/ArquitecturaBaseMultitenant.Api/Modules/Assistant` | controllers, contratos y transporte SSE |
| `tests/ArquitecturaBaseMultitenant.Domain.UnitTests/Assistant` | reglas puras |
| `tests/ArquitecturaBaseMultitenant.Application.UnitTests/Modules/Assistant` | casos de uso |
| `tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Modules/Assistant` | HTTP, aislamiento y turnos durables |
| `tests/ArquitecturaBaseMultitenant.ArchitectureTests/Modules/Assistant` | guardas del módulo |

## Lo verifica

- Domain: `AssistantStateTests`, `AssistantConversationActivityTests`, `AssistantSnapshotRetentionTests`, `AssistantSystemRoleTests` y `AssistantTurnOfferedActionsTests`: estados, actividad, plazo de repetición, permisos de los roles de sistema y el sello de acciones.
- Application: `ReadCapabilityCatalogTests` (una herramienta por lectura), `AssistantActionCatalogTests` (el registro y las tres herramientas), `AssistantCostTests`, `AssistantSnapshotPrivacyTests`, `AssistantSettingsTests` y `AssistantBudgetEmailRendererTests` (los seis correos del tope).
- API (Docker), aislamiento y permisos: `AssistantConversationIsolationTests` y `AssistantDurableAuthorizationTests` frenan leer o seguir lo ajeno; `AssistantAuthorizationTests` y `AssistantUsageAuthorizationTests`, los permisos; `AssistantHistoryLinkTests`, los enlaces vencidos; `AssistantDeletedSubjectSavedConversationTests`, las cuentas borradas.
- API, cupos y turnos: `AssistantStateFinanceReaderTests`, `AssistantStateBudgetTests`, `AssistantUsageFinanceTests` y `AssistantPersonalMonthlyBudgetTests` (cupos y topes); `AssistantBudgetOutboxTests` (avisos); `AssistantTurnPlacesTests` y `AssistantStreamQueueTests` (consultas a la vez y el evento `queue`); `AssistantActionTurnTests` (el sello y lo que va al proveedor).
- API, proveedor y archivos: `AssistantAnthropicTransportTests`, `AssistantProviderAdapterTests` y `AssistantProviderFailureTests`; `AssistantUploadSlotTests`, `AssistantRetentionTests` y `AssistantExportTests`; `AssistantChannelProposalTests` (acciones del canal); `AssistantAudioTests`, `AssistantAuthoringModelPolicyTests` y `FormDocumentEvaluationTests` (audio y autoría con proveedores simulados).
- Arquitectura: `AssistantApprovedContractTests`, `AssistantQualityContractTests`, `InstalledAssistantPersistenceModelTests`, `CapabilityArchitectureTests` (las fuentes del catálogo), `AssistantActionDeclarationTests` y `AssistantActionContractTests` (cada acción declarada, con una teoría por acción).
