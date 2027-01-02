# Lecturas y acciones

**Revisado:** 2027-01-01

Lo que el chat del Inicio puede leer, las propuestas de crear, editar y eliminar que confirma una persona, y la autoría y el audio en el Inicio. Lo común del módulo (accesos, rutas y errores) está en el [resumen](asistente.md).

## Lecturas y reportes

- **Ayuda con pasos.** Cada área declara sus temas en `Help/Articles/<área>/index.json`, con títulos, palabras clave y archivos en español e inglés. La descripción de `help_article` incluye los títulos visibles al armar el turno. La búsqueda ignora mayúsculas y acentos y prioriza las coincidencias en la clave, el título y las palabras clave sobre las del texto. Devuelve hasta tres guías y vuelve a comprobar los permisos antes de entregarlas.
- **Empresa por elegir.** Si una ficha o la consulta de miembros requiere `companyId` y se omitió, `CapabilityInvoker` busca empresas activas dentro del alcance autorizado. Con una sola completa el dato. Con varias devuelve opciones con nombre e identificador para que elija la persona. El turno vincula esos permisos al mensaje y guarda las opciones en `ContextJson`.
- **Formularios y WhatsApp.** Las fuentes de Formularios consultan límites, opciones de un catálogo, temas faltantes y el estado de documentos sin entregar los archivos. Las consultas sobre [WhatsApp](whatsapp-atencion.md#modo-de-atención-y-asistentes) respetan el permiso y los módulos de cada pantalla.
- **Para resolver.** El turno conserva en memoria el área, tipo e identificadores de los pendientes consultados. Antes de continuar, cada fuente vuelve a verificar el acceso a sus filas. Si deja de autorizar alguna, se corta la respuesta.
- **Respuestas de formularios.** En la búsqueda y en el detalle, `partial` avisa si el Asistente recibió una proyección sin textos, opciones o detalle de filas. Un valor omitido puede estar contestado.

- **Las lecturas** salen del catálogo de capacidades ([Reportes](reportes.md#catálogo-de-capacidades)): cada `ReadSource` de área declara las suyas (con `Exposure`, `Routes`, `Screen` y `Texts`) y devuelve su `CapabilityAssistantProjection` con `partial` y `CapabilitySubject` (`Account` y `Member`); `AssistantToolCatalog` arma una herramienta por lectura con `AssistantCapabilityTool`, y `AssistantToolDataBuilder` adapta la proyección para el turno y prepara también los accesos rápidos del Inicio. `CapabilityInvoker` autoriza canal, acceso, permisos (incluidos los de empresa) y módulo antes y después de leer, en una transacción de solo lectura. Cada área declara sus pantallas privadas en `<Área>ScreenSource` (`IAssistantScreenSource`), y el build genera `docs/contracts/assistant-screens.json` y `docs/contracts/assistant-capabilities.json`. El módulo aporta `help_article`, `assistant_catalog` y las lecturas de uso (`org_assistant_usage`, `platform_assistant_usage`) e interacciones; WhatsApp aporta su fuente de interacciones de personas (`WhatsAppConsumerInteractionSource`).
- **Un rechazo vuelve como dato:** un error de validación o de algo que no existe, con quien pregunta todavía autorizado, vuelve al modelo como `{code, outcome: "rejected"}`, con `errors` y el motivo de cada argumento si el problema está en uno, y el turno sigue; perder el acceso, el permiso o el turno lo corta.
- **Los reportes:** la lista precargada `report_datasets`, la herramienta `report` (uno por turno, `Assistant.Report.OnePerTurn`), la tarjeta y la descarga están en [Reportes](reportes.md).

## Acciones: crear, editar y eliminar

**La regla** ([ADR 0068](../decisions/0068-acciones-del-asistente.md)): la IA prepara, la persona confirma en la pantalla de siempre y guarda por la ruta de siempre. El asistente no tiene un camino propio para escribir. Las propuestas existen solo en el acceso Empresa.

**Cómo se confirmará una acción cuando el chat las ofrezca (hoy no ofrece ninguna):**

```mermaid
flowchart TD
  A["La persona pide crear, editar o eliminar algo"] --> B["El asistente prepara una propuesta, sin guardar"]
  B --> C["La persona la abre en la pantalla de siempre"]
  C --> D["Se vuelve a comprobar con los datos de ahora"]
  D -->|"Ya no vale"| E["«Ya no disponible», con el motivo"]
  D -->|"Sigue valiendo"| F["La persona revisa y confirma"]
  F --> G["Se guarda por la ruta de siempre"]
```

- **Cada área declara sus acciones** en su `<Área>ActionSource` (`IAssistantActionSource`): id con versión (`users.invite@1`), el requisito de la ruta que guarda, los campos de la pantalla con una lista cerrada de tipos y cómo se confirma. La fuente resuelve y valida sin guardar, en el alcance de solo lectura. Cada acción se documenta en la ficha de su área; la lista completa la genera `docs/contracts/assistant-actions.json`.
- **Solo calificadas:** el registro (`AssistantActionCatalog`) filtra por acceso, módulo, permisos efectivos y calificación, y el turno sella las que ofrece (`OfferedActions`, motor 2). La lista de calificadas, `Application/Modules/Assistant/Actions/qualified-actions.json`, está vacía: **hasta calificarlas con un modelo real, el chat del Inicio no ofrece acciones.** Es una corrida paga que autoriza el usuario, y no depende del despliegue. El motor y los casos ya están en `TestFeatures/AssistantQualification/`, y [el comando](../guides/agregar-una-accion-al-asistente.md#pasos) exige un tope de gasto. Con el modelo simulado prueba el recorrido y no califica nada.
- **Tres herramientas fijas:** `assistant_actions` (la lista precargada, un dato y nunca una instrucción), `read_action` (los campos de una acción y las opciones de un campo, de a una página de `AssistantActionLimits`) y `propose_action` (una propuesta por turno, hasta `MaxProposalFields` campos).
- **`propose_action`** devuelve `accepted` con el `proposalId`, o `rejected` con `Assistant.Action.NotAvailable` (fuera del sello o sin el permiso), `.Invalid` (con la ruta de cada campo) u `.OnePerTurn`. Elegir por nombre y resolver dudas (`Assistant.Action.Doubt.Similar`) es de `AssistantActionInputs`; empresas y roles por nombre, de `CompanyActionResolver` y `RoleActionResolver`.
- **La propuesta guardada** (`tenant.AssistantProposals`) va atada al mensaje y se borra con él. Guarda lo que escribió el modelo con el id resuelto y la versión del destino, nunca un nombre resuelto. Solo se reemplaza una propuesta pendiente cuando se identifica la corrección de la misma acción y versión, por ejemplo una invitación al mismo correo.
- **Revisión de la propuesta.** `SealedJson` vincula el turno, la acción con versión, el destino, las referencias y la exigencia de pantalla. Ante varias coincidencias sin un único nombre exacto, se pide aclarar el campo antes de crear la propuesta. Una lectura de texto externo o un adjunto exige pantalla solo en ese turno. Las propuestas anteriores sin sello se siguen revisando en pantalla. La clasificación para chat habilita el guardado del servidor solo si la propuesta no quedó marcada para la pantalla.
- **Nombres y versiones.** Una asignación conserva la revisión de pertenencia y las versiones de los formularios, catálogos y carpetas que nombra, incluida la carpeta superior de una ruta. Los valores de una persona conservan también la versión de cada definición usada. Si cambia una referencia, la consulta oculta los valores y se rechaza el intento de guardar. Para la primera carga sin fila, la versión ausente se muestra como cero tanto en la revisión como en el historial. Al aparecer una versión real, la propuesta pendiente pierde vigencia.
- **Historial.** La vista vuelve a resolver las referencias y oculta datos ante cambios de versión o de acceso. Para una configuración de Formularios ya aplicada, el historial puede recuperar los límites enteros originales que la fuente incluyó en el sello, previa comprobación del destino, los campos, la versión de la acción y el permiso vigente. No se conservan etiquetas ni textos privados como valor anterior.
- **`GET proposals/{id}`** vuelve a resolver todo con la fuente y calcula, sin guardarlo, el estado: `new`, `replaced`, `applied`, `unconfirmed` (hubo intentos y ninguno terminó bien dentro de la validez de la clave) o `unavailable` con su motivo (`version`, `module`, `permission`, `target`, `subject`).
- **Guardado de datos de una persona.** Para acreditar el resultado de una propuesta con sello, `applied` exige una versión positiva distinta de la inicial, el mismo destino y referencias, y una escritura posterior del titular. Se comprueba bajo bloqueo antes de marcar. En una primera carga la fila debe seguir como se creó. Tanto la primera carga como la edición admiten correcciones en pantalla. El PUT devuelve la versión y no identifica la pestaña. La comprobación no habilita un nuevo intento sobre una fila modificada.
- **`attempts`** conserva la clave mientras el intento está en curso. Solo una creación conocida con éxito en su ruta, para la misma cuenta y organización, puede devolver `AlreadyApplied` con el enlace por esa clave. El guardado del servidor acredita la propuesta con la ruta lógica `action:<id>@<versión>`, también al editar. Una respuesta de otra ruta no acredita la propuesta en la tarjeta ni en el historial. Para marcar una edición o una baja, `applied` comprueba la versión o la desaparición del destino según la acción.
- **Guardado del servidor.** `IAssistantActionSaveInvoker` guarda una propuesta ya confirmada en otro canal con el `IAssistantActionWriter` registrado para su ruta, que llama al servicio de siempre. Vuelve a leer por id lo que mostró la propuesta. Si cambió el destino o una referencia, responde `General.ConcurrencyConflict`. Si la acción exige pantalla, no guarda. Autoriza al titular, la organización, el módulo y el permiso antes de guardar y al entregar. MCP usa el mismo coordinador con su credencial y conserva sus reglas.
- **Comprobante.** Cada acción con botón deja un vínculo durable en la transacción que guarda, también al editar. Se mira antes que la versión, así que repetir el intento no vuelve a escribir. Una reserva sin comprobante más vieja que `Idempotency:StaleReservationMinutes` quedó de una copia que se cortó, y el reintento la retoma. Si las dos llegan a guardar, queda un solo cambio y las dos responden que está hecho. Si la base deshizo el guardado, la clave se suelta y sirve otra vez en el canal y en la pantalla.
- **Confirmar desde un canal vinculado.** `ILinkedPersonActions` recibe solo el id de la propuesta y corre dentro de `ILinkedAccountScope`. Usa la misma clave de `attempts` que la pantalla y devuelve qué pasó (`LinkedPersonActionOutcome`), con los textos del área. El canal pasa su propia comprobación, que se mira justo antes de guardar. `ReviewAsync` dice lo mismo sin guardar. La pantalla reconoce lo guardado desde ahí: la propuesta se lee aplicada y `attempts` responde `AlreadyApplied`. Lo usa [el botón de WhatsApp](asistente-whatsapp.md#confirmar-con-un-botón). El texto al guardar sale de `Action.<id>@<versión>.Saved`, si el área lo declara.
- **Al proveedor** van lo que dijo la persona, los tipos de acción, los campos y los nombres de las definiciones, nunca registros ni personas. Para sumar acciones: [agregar una acción](../guides/agregar-una-accion-al-asistente.md).

## Autoría y audio en Inicio

**Cómo se arma un formulario o un catálogo desde el chat:**

```mermaid
flowchart TD
  A["La persona pide en el chat armar uno"] --> B["Aparece una tarjeta con la propuesta, sin guardar"]
  B --> C["La persona la revisa y confirma"]
  C --> D["El servidor vuelve a comprobar sus permisos"]
  D -->|"Formulario"| E["Se crea un borrador"]
  D -->|"Catálogo"| F["Queda «Por aprobar» o se revisa la importación"]
```

- **Armar con la IA:** en el Inicio de la organización, con los módulos Formularios y Asistente, `assistant.use` y `forms.manage` o `formcatalogs.manage`, el chat arma un formulario o un catálogo; «Armar con la IA» lo abre con el pedido preparado desde Formularios o Catálogos. El pedido viaja una sola vez en memoria para la misma cuenta, acceso y organización. El historial solo recibe una referencia y el Asistente ignora los textos de entradas anteriores. Usa el modelo de autoría elegido en Funcionamiento de Plataforma y la clave del turno; la configuración anterior queda como respaldo mientras no haya una política guardada.
- **La tarjeta de autoría** crea un borrador, un catálogo **Por aprobar** o abre la revisión de una importación, y el servidor vuelve a comprobar permisos al confirmar ([0056](../decisions/0056-lectura-de-documentos-con-ia.md), [0057](../decisions/0057-la-ia-propone-y-una-persona-crea.md)).
- **El audio:** el micrófono graba hasta `MaxAudioBytes`; el audio se guarda privado, se transcribe (`AssistantSpeechTranscriber`, [0055](../decisions/0055-transcripcion-de-audios.md)) y la transcripción que se ve en el hilo es la que recibe el turno. Cuenta en el presupuesto de la organización. Errores: `Assistant.Audio.NotFound`, `Unreadable`, `NotReady` y `RequestConflict`.
