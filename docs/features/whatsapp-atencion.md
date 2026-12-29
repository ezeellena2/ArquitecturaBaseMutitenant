# Atención

**Revisado:** 2026-12-28

Cubre el bot, los equipos y la atención de las bandejas, el modo de atención con asistentes y los archivos del chat. Lo común del módulo (rutas, permisos y puertos) está en el [resumen](whatsapp.md).

## Bot

**La vida de una conversación:**

```mermaid
flowchart TD
  A["La otra parte escribe: responde el bot o el Asistente"] -->|"Pasa a un equipo"| B["«Sin tomar» en el equipo"]
  B -->|"Alguien la toma o responde"| C["Tomada por una persona"]
  C -->|"«Marcar como resuelta»"| D["Resuelta (con el módulo Asistente)"]
  D -->|"Vuelve a escribir"| C
  C -->|"Escribe tras 24 horas"| E["Vuelve a empezar; con el Asistente configurado, sigue tomada"]
```

- Hay uno por número (`tenant.WhatsAppBots`, auditado) y uno de Plataforma (`platform.PlatformWhatsAppBots`). Sin configurar responde con los valores iniciales (textos en la cultura de la organización, de lunes a viernes de 9 a 18 en su zona, sin menú); el primer cambio lo guarda.
- El bot no se apaga, y «Bienvenida» y «Fuera de horario» se editan pero no se apagan. Nunca responde pasadas las 24 horas ni desde un número desconectado.
- Una conversación empieza cuando la ventana de 24 horas estaba cerrada y vuelve a pasar por el bot, sin equipo ni quien la tome; no hay botón para cerrarla. Excepción: si en las 24 horas anteriores un operador mandó una plantilla en ese chat y sigue tomado o en un equipo, la respuesta sigue ahí, sin bot; una difusión no cuenta.
- Un teléfono verificado de un miembro activo (`IActiveMemberPhoneReader`) va directo al equipo de Internos elegido, sin menú; si dejó de ser miembro, a Clientes.
- Los clientes reciben la bienvenida o «Fuera de horario» con el menú como lista interactiva (filas `bot.option.<id>`, hasta `WhatsAppFeature.MaxMenuOptions`). Cada opción pasa a un equipo de Clientes o contesta un texto; ahí termina el bot.
- **Despliegue compatible de la lista para adjuntos** ([ADR 0060](../decisions/0060-dos-versiones-conviven.md)). La primera versión recibe elecciones y puede entregar respuestas pendientes, con la emisión de listas nuevas apagada. Solo después de actualizar todas las copias que leen la cola, la entrega y las elecciones se habilita la emisión en un segundo despliegue. Para volver atrás, se restablece la versión lectora. Mantiene los controles y procesa una sola vez las elecciones pendientes. No se debe retroceder a una copia anterior a ese lector mientras haya listas vigentes.
- En un chat ya iniciado en modo Asistente, una foto o un PDF [sin formulario de destino](formularios-documentos.md#documentos-recibidos) recibe una sola explicación y, si hay opciones para esa bandeja, **Ver opciones**. Se conserva el equipo y no se repite la bienvenida. El pedido explícito de una persona o un caso de derivación configurado prevalecen. Sin opciones, se explica cómo pedir ayuda.
- El pie puede incluir contexto previo al pedido de una persona. Solo se reconoce una frase de solicitud independiente. Las negaciones, citas y el contenido del archivo no piden un pase. Si la opción contesta con texto, el lector comprueba la conexión y el cupo antes de marcarla. La marca y el mensaje salen de la misma transacción. Si no se pudo preparar el envío, se puede volver a elegir dentro de la ventana mientras la opción siga vigente.
- `WhatsAppDocumentMenuWriter` usa el mensaje de origen como turno. La acción conserva en sus datos cifrados las referencias del adjunto y las opciones que se ofrecieron. La entrega vuelve a verificar remitente, número, organización, empresa, equipo, atención y ventana. Una toma humana, el vencimiento o una opción retirada impiden la salida pendiente. Al elegir, se relee la opción vigente y se admite una sola elección. Lo verifica `WhatsAppDocumentMenuTests`. Ver [Asistentes](../manual/whatsapp/asistentes.mdx).
- «Preguntar por promociones» pregunta una sola vez por contacto (`bot.promotions.yes|no`, origen `Bot`). Una respuesta escrita antes de una baja procesada primero no la pisa (`WhatsAppCustomer.AnswerPromotions`).
- Lo que dice el bot queda en la conversación sin autor y no cuenta como respuesta de una persona. Pasado el cupo gratis sin medio de pago, no manda nada y no da por hecha una pregunta que no salió.
- **Bot de Plataforma:** cuenta común recibe el botón «Entrar a mi cuenta» hacia `/login`, sin enlace secreto, y su nombre solo si el número sigue siendo suyo y la cuenta está activa; un operador recibe solo la frase neutra «Para entrar, usá la web.».
- **Desconocido en el bot de Plataforma:** un desconocido recibe «Crear mi cuenta» hacia `/registro?channel=whatsapp` (sin teléfono en la URL) o, con el registro cerrado o su país fuera de la lista, los botones `bot.sign-in` y `bot.recover`. Con las consultas prendidas, el menú empieza por «Entrar a mi cuenta», que ocupa un lugar de los diez. Los textos usan el nombre de la app que guarda Plataforma (`PlatformSettings.AppName`). Detalle del ingreso: [Identidad](identidad.md#sin-enlaces-de-ingreso).
- El bot decide con la cuenta y el método originales de la entrada (`OriginalUserId`, `OriginalMethodId`), tomados bajo lock; nunca se apropia de historia de otro dueño del número.

## Equipos y atención

**Qué pasa si dos personas toman el mismo chat a la vez:**

```mermaid
flowchart TD
  A["Dos personas toman el mismo chat"] --> B["Se atiende un pedido por vez"]
  B -->|"El que llega primero"| C["Queda tomado por esa persona"]
  B -->|"El que llega después"| D["Ve quién lo tomó y su mensaje no sale"]
```

**Cómo se pasa un chat a un equipo o a otra persona:**

```mermaid
flowchart TD
  A["Se toca «Pasar»"] --> B{"¿A quién?"}
  B -->|"A un equipo"| C["Queda «Sin tomar» en ese equipo"]
  B -->|"A una persona"| D{"¿Está activa y puede atender la bandeja?"}
  D -->|"Sí"| E["Queda tomado por esa persona"]
  D -->|"No"| F["400: el chat no cambia"]
```

**Cómo sale el aviso de chats esperando:**

```mermaid
flowchart TD
  A["Un chat espera a una persona en un equipo con plazo"] --> B["Corre el plazo del chat que hace más espera"]
  B -->|"Se atienden todos antes"| C["No sale aviso"]
  B -->|"Se cumple el plazo"| D["Un correo a cada integrante activo del equipo"]
  D --> E["No se repite mientras quede alguien esperando"]
  E -->|"No queda ninguno"| F["El próximo chat empieza otro período"]
```

- Un equipo de organización (`tenant.WhatsAppTeams`) atiende una bandeja, Clientes o Internos, y sus integrantes son miembros activos (hasta `WhatsAppFeature.MaxTeamMembers`); uno de Plataforma (`PlatformWhatsAppTeams`), operadores activos, mostrados con su correo si no tienen nombre (`IPlatformOperatorDisplayReader`). El nombre es único sin distinguir mayúsculas (`WhatsApp.Team.NameTaken`). Borrar un equipo lo saca del bot y deja sus chats sin equipo.
- Quien tiene el permiso de una bandeja la ve entera; los equipos ordenan a quién le llega y filtran. Los conteos son de la bandeja entera.
- **Tomar** usa el lock de la fila: el segundo recibe `TakenByOther` con el nombre de quien la tomó, y su mensaje no sale. Responder sin tomar toma.
- **Responder** pasada la ventana da `WindowClosed`; con el número desconectado, `ReadOnly`; sin medio de pago y con el cupo gastado, `PaymentRequired`. Las notas nunca salen.
- **Pasar** a un equipo deja el chat sin tomar ahí; a una persona, tomado por ella, solo si su cuenta está activa y puede atender esa bandeja (`WhatsAppAttendancePolicy`, que lee estados y permisos efectivos sin caché). Si no, 400 en `memberId`. En una organización, si lo atendía el Asistente, pasarlo a una persona o a un equipo lo cambia a atención manual, registra el cambio de modo con quien lo pasó, frena cualquier respuesta del Asistente en camino y, al pasarlo a un equipo, empieza la espera de una persona desde ese momento (en Plataforma no hay Asistente y no cambia nada).
- **Pérdida de acceso:** `IMemberAccessObserver` avisa en la misma transacción cuando a alguien lo suspenden, lo quitan o le cambian los roles, y `WhatsAppMemberAccessObserver` devuelve a «Sin tomar» los chats de la bandeja que ya no puede atender. En Plataforma lo hace `IPlatformOperatorAccessObserver`. Una suspensión de la cuenta en toda la plataforma suelta sus chats en cada organización después del commit (`IAccountSuspensionObserver`), una organización por vez; una que falla queda en el log.
- **Plantillas en el chat:** se puede mandar una aprobada en la cuenta del número del chat en cualquier momento; Marketing solo a un contacto que acepta promociones (en Internos y en Plataforma, solo Utility), y siempre con medio de pago. Queda en el chat con sus valores. El consentimiento se mira otra vez justo antes de llamar a Meta (`WhatsAppCloudClient.Promotions.cs`): si la persona se dio de baja con la promoción en la cola, no sale y queda «No se pudo enviar» con ese motivo.
- **«Chats esperando»:** cuando el chat que hace más espera a una persona en un equipo pasa el plazo elegido, sale un correo por cada integrante que hoy puede atender esa bandeja, a su correo principal y en su cultura, armado con el renderizador común de avisos (`WhatsAppWaitingEmailRenderer`). «No avisar» deja al equipo afuera y una organización suspendida no recibe ninguno. En Plataforma es «Consultas esperando».
  - **Quién espera:** un chat del equipo sin tomar y sin responder. Uno que atiende el Asistente no cuenta hasta que lo deriva: su espera empieza ahí y sigue si lo pasan a otro equipo. Deja de esperar cuando alguien lo toma, le contesta desde el celular o lo marca como resuelto. Resuelto, pasarlo o soltarlo no lo hace esperar: espera de nuevo cuando la otra parte escribe. Con el módulo Asistente apagado cuenta como los demás. La cantidad y «hace cuánto espera» salen del mismo criterio (`WhatsAppChatBase.WaitsForPersonSince`). La recuperación al arrancar mira de más: toda organización con un chat sin tomar en un equipo con plazo, con un aviso ya mandado o con el Asistente por vencer. «Sin tomar» y «Necesita una persona» de la bandeja usan otros.
  - **Quién lo recibe.** Decide `WhatsAppAttendancePolicy`, la misma regla que para pasar un chat: una cuenta activa con el permiso de la bandeja o, en Plataforma, un operador que atiende. Se mira al armarlo y otra vez justo antes de cada envío (`WhatsAppWaitingDeliveryPolicy`), porque el correo puede esperar un día en la cola. Si en el medio se suspendió la organización, se apagó WhatsApp o esa persona perdió el acceso, ese correo no sale. Tampoco se repone: el equipo vuelve a avisar en el período siguiente.
  - **Un aviso por período:** `WhatsAppTeamNotices` marca que el equipo ya avisó y se guarda junto con los correos; sin nadie que lo pueda recibir no hay marca. El período termina cuando no queda ningún chat esperando o el equipo pasa a «No avisar», en la misma transacción (`WhatsAppWaitingNoticeWriter`). El que entra después empieza otro, aunque entre enseguida.
  - **Señales.** El plazo de cada equipo se comprueba al entrar un chat, al soltarlo y al editar el equipo. También se revisa si cambia o vence el Asistente, si vuelve WhatsApp, la organización, la cuenta o el integrante, si alguien recibe un rol, si un rol o un operador suma permisos, y al verificar un correo o hacerlo principal, que es a donde va el aviso. Al iniciar una copia y una hora después se recuperan las esperas anteriores, incluso las que todavía no vencieron, y la fecha del Asistente. El cambio de una cuenta o de un permiso mira solo lo vencido, porque lo demás conserva su señal. La marca y los correos se guardan juntos para que una señal repetida no mande dos avisos.
- **Coexistencia:** cada eco de `smb_message_echoes` queda como saliente del chat, cifrado, sin autor, una vez por id de Meta y con `SentFromPhone` («Enviado desde el celular»). Cuenta como respuesta: frena «Chats esperando» y quita «Necesita una persona», sin disparar el bot, abrir la ventana ni cambiar quién lo tiene. Un mensaje del cliente anterior a un eco que llegó primero no deja el chat esperando ni hace saludar al bot.

## Modo de atención y asistentes

**Consultas de organización desde la aplicación y MCP.** Con WhatsApp habilitado, `whatsapp.manage` permite consultar equipos y `settings.read` permite revisar los plazos de conservación y de los flujos. Para consultar asistentes, atención por bandeja o temas sin respuesta se requieren `whatsapp.manage` y los dos módulos, WhatsApp y Asistente. Listar asistentes no crea el principal. El modelo recibe cantidades de integrantes y datos de configuración sin mensajes ni instrucciones privadas de los asistentes.

El [cliente MCP](mcp.md#org_whatsapp_assistants_v1) puede leer los identificadores y las versiones antes de solicitar un cambio con los permisos de la integración. La ficha distingue la versión de edición, que considera el conocimiento compartido, de la versión para dar de baja.

**Referencia visual aprobada el 17/12/2026.** [V4C](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/f65db7a9b1bdab752dec1bfaa4ec012a49741143/docs/design/estudio/V4C-Carga/README.md) cubre toma manual, turno pendiente, sugerencias y audio en C13–C15. C16–C21 reúnen la configuración y el ensayo. En C20 las sugerencias acompañan la atención manual. C22–C24 distinguen autoría, selección de asistente y archivo autorizado. La aprobación visual conserva los permisos y la regla de retorno. La carga conversacional de [317](../plans/traspasos/22/spec.md) sigue planificada.

Requiere el módulo Asistente; la configuración de los casos, los topes y los asistentes está en [Asistente](asistente.md).

**Cómo cambia un chat entre atención manual y Asistente:**

```mermaid
flowchart TD
  S["Un chat nuevo toma el modo de su bandeja"] --> A["Modo Asistente"]
  S --> B["«Atención manual»"]
  A -->|"El Asistente lo deriva"| C["Queda marcado «Necesita una persona»"]
  A -->|"Alguien lo toma"| B
  C --> B
  B -->|"A mano, o por retorno"| A
```

- Cada bandeja de organización tiene su modo inicial y su regla de retorno (`WhatsAppInboxAttention`; «por inactividad», de 5 a 1440 minutos). Una conversación fijada conserva su modo.
- Tomar, responder o pasar (a una persona o a un equipo) pasa el chat a atención manual e invalida el turno y cualquier respuesta del Asistente en camino; tomar, responder o pasar a una persona quita además «Necesita una persona», y pasar a un equipo empieza la espera de una persona desde ese momento. Pasar a Asistente pide `whatsapp.manage` además del permiso de la bandeja. El menú del bot se usa en Clientes en atención manual.
- Los mensajes entrantes agrupan la ráfaga; el turno es el mensaje durable `RunWhatsAppAssistantTurn`, que comprueba ventana, módulo, modo y la entrada que abrió la ráfaga. Si una persona tomó o pasó el chat mientras tanto, la respuesta del Asistente no sale (si quedó en atención manual con borrador sugerido, solo queda como borrador).
- **Saludo y formulario.** En «Hola, quiero cargar gastos» o «Quiero cargar gastos, gracias», la cortesía no requiere otra respuesta. Se ofrece una vez el formulario habilitado para esa persona. Una pregunta conserva su sentido y pedir atención humana tiene prioridad. Ver [Asistentes](../manual/whatsapp/asistentes.mdx) y [Formularios por WhatsApp](../manual/formularios/por-whatsapp.mdx).
- Si el modelo combina una oferta con otra acción, se descarta todo el conjunto. En una ráfaga automática, el puerto devuelve `Conversation.Agent.NoAction` y el chat la termina bajo bloqueo, sin envío, pase ni segunda llamada al modelo. Aunque se retire el formulario o se deshabilite `Ignore` entre la llamada y el guardado, el chat sigue en atención automática. Una propuesta real siempre se revalida con el contexto y los permisos vigentes.
- Al liquidar una mezcla se guardan juntos dos recibos cifrados sin el contenido de la respuesta. El lector anterior conserva el `Ignore` ligado al contexto original. El actual reconoce además el descarte por organización, canal, conversación, mensaje y vencimiento de la ráfaga. Los dos vencen a las 24 horas y los elimina la limpieza habitual. La garantía exige retirar las réplicas anteriores y conservar una imagen con el arreglo para volver atrás. Una copia vieja todavía puede derivar al cambiar el contexto. Lo verifican `AssistantChannelProposalTests`, `AssistantConversationAgentTests`, `WhatsAppAssistantTurnTests` y `WhatsAppMixedOfferTests`.
- Los topes de respuestas y ofrecimientos se cuentan por chat y día en la zona de la organización; el de IA, por organización y mes. Cada derivación muestra su motivo. Los audios se transcriben antes de evaluar el caso (`ISpeechTranscriber`) y el texto vence con el chat.
- El historial de cambios de modo guarda fecha, motivo y cuenta cuando intervino una persona; la baja de cuenta borra esa atribución.
- «Preguntas sin respuesta» agrupa temas sin nombres ni mensajes; quien tiene `whatsapp.manage` los revisa o descarta con su versión, y una consulta posterior puede reabrir uno descartado.
- **Asistente por equipo:** cada equipo usa uno de la organización o el principal. En Clientes, con varios activos, el menú elige equipo; si la persona escribe en vez de elegir, el bot reenvía el menú una vez y después contesta el principal. Al pasarlo a otro equipo queda en atención manual; si luego vuelve a modo Asistente (a mano o por retorno), conserva ese equipo y la ráfaga siguiente usa el asistente del destino. Dar de baja un secundario pasa sus equipos al principal, y una respuesta suya en curso se descarta.

## Archivos del chat

- Cada adjunto que llega queda pendiente en `WhatsAppChatFiles` y la organización recibe un turno `DownloadChatMedia` en la cola `whatsapp` que baja de a pocos y vuelve al final si queda trabajo ([ADR 0080](../decisions/0080-turno-por-organizacion-en-las-colas.md)). Al arrancar el transporte, `WhatsAppChatMediaRescueJob` recupera los turnos perdidos. Se verifica contenido y hash antes de asociarlo.
- Tipos y topes: `WhatsAppChatMediaPolicy` (en MB decimales, como Meta). Lo que no entra queda `Skipped`, sin bajarse. Una reacción no entra como mensaje.
- Salida: `POST …/conversations/{id}/attachments` con idempotencia, en las tres bandejas. El archivo sube primero a `/media` (si falla, no salió nada y se reintenta) y después va a `/messages`. Las descargas comprueban permiso y vínculo al abrir.
- El texto de un audio se anota como otro mensaje del chat, con el mismo autor y su propio envío.
