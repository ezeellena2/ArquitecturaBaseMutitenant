---
title: "WhatsApp"
sidebarTitle: "Por WhatsApp"
icon: "message-circle"
description: "Cómo contesta un agente dentro de un chat."
---

<Tip>¿Querés usar o probar esta función? [Ver el manual](/manual/asistente/index) · [Recorridos de QA](/manual/pruebas/index)</Tip>

El asistente que contesta los chats de WhatsApp en modo Asistente: el puerto de canal, los casos, cómo arma cada respuesta y los asistentes por equipo. Lo común del módulo (accesos, rutas y errores) está en el [resumen](/features/asistente).

## Canal de WhatsApp

El mismo módulo contesta los chats de WhatsApp en modo Asistente; la atención, los equipos y los envíos son de [WhatsApp](/features/whatsapp), y las sugerencias de formularios, de [Formularios](/features/formularios).

- **Los resultados del puerto de canal** que WhatsApp traduce a sus motivos públicos son `Conversation.Agent.Unavailable` (el asistente no puede contestar), `Conversation.Agent.MonthlyLimitReached` (se llegó al tope del mes), `Conversation.Agent.Retryable` (el turno sigue en curso), `Conversation.Agent.Uncertain` (el pedido pudo llegar al proveedor sin respuesta usable) y `Conversation.Agent.ProviderFailed` (no se pudo preparar la respuesta), en `ConversationAgentErrors`.

## Casos de WhatsApp

- Con `whatsapp.manage`, la organización configura el perfil, el conocimiento confirmado, los casos y los límites por bandeja. Los rangos y valores de entrada están en `AssistantAgentLimits` y `ConversationAgentContractLimits`; Plataforma fija el máximo de cada límite (`AssistantModuleLimitContributor`, [módulos habilitados](/rules/modulos-habilitados)) y el valor de la organización se valida contra él.
- El conocimiento y el horario los valida `AssistantAgentPolicy.ValidateKnowledge` y `AssistantAgentHoursPolicy`.
- «Probar» usa lo guardado, acepta pocos mensajes y gasta el cupo diario y el presupuesto de la persona en la organización. Con `formrecords.read` muestra además el porqué y los datos propuestos.
- El turno automático usa el modelo de «Conversaciones de WhatsApp» en Funcionamiento de Plataforma; sin uno propio, el de la organización o el de Plataforma. La herencia funciona también antes del primer guardado de Funcionamiento; si existe un modelo de arranque específico se conserva como excepción hasta guardar ([configuración](/features/asistente-configuracion)). Usa el presupuesto de la organización, en un alcance de lectura de su organización, sin cuenta de persona. «Armar desde un texto» prepara un borrador de regla con el mismo modelo, que la persona revisa y guarda.
- Errores: 400 `Assistant.Agent.Invalid` y `Assistant.Knowledge.Invalid` (en su campo); 503 `Assistant.Agent.Unavailable` (tope de IA del mes agotado o sin modelo habilitado); 409 `WhatsApp.Chat.NotAssistantMode`.

## Cómo responde

Un turno de WhatsApp sigue los pasos de la [ADR 0070](/decisions/0070-motor-que-contesta-whatsapp); el pedido lo arma `AssistantChannelTurnBuilder`.

**Cómo contesta un chat y cuándo lo pasa a una persona:**

```mermaid
%%{init: {'theme':'base','themeVariables':{'primaryColor':'#EEF2FF','primaryBorderColor':'#4F46E5','primaryTextColor':'#312E81','lineColor':'#4F46E5','edgeLabelBackground':'#EEF2FF','fontSize':'15px'},'flowchart':{'nodeSpacing':24,'rankSpacing':34,'padding':9,'wrappingWidth':150}}}%%
flowchart TD
  A["Llegan mensajes a un chat en modo Asistente"] --> B["Se juntan hasta que la persona deja de escribir"]
  B --> C["La IA propone qué contestar"]
  B -->|"Se apagó WhatsApp o el Asistente"| X["No se contesta ni se deriva"]
  C -->|"Falla o tope de IA del mes"| G["El canal ofrece opciones sin inferencia adicional"]
  C -->|"Propuesta lista"| E["Se comprueban la propuesta y los topes del día"]
  E -->|"No valida o llegó al tope"| G
  E -->|"Pedido o regla expresa"| D["Atención humana"]
  E -->|"Todo en orden"| F["Sale la respuesta por el chat"]
```

- **La ráfaga:** los textos y audios transcriptos de un chat en modo Asistente, con la ventana de 24 horas abierta, esperan 4 s sin mensajes nuevos, con un tope de 15 s desde el primero, y se procesan juntos. Un audio espera su transcripción.
- **Fotos y PDF sin formulario disponible.** El primer despliegue permite procesar una elección pendiente una sola vez y deja el envío apagado. El segundo habilita el envío cuando todas las copias, incluidas las de reversión, ya pueden leer la elección. Si se vuelve al primero, se siguen atendiendo las elecciones pendientes. Con el envío activo, cuando el Asistente recibe en el chat un archivo sin formulario de destino, se avisa una sola vez y se ofrecen las opciones vigentes de la bandeja. Si no hay opciones, se explica cómo pedir ayuda. El archivo sigue como adjunto del chat. No se confirma una carga ni se pasa a una persona por falta de formulario. El pase requiere que lo pidan o que la organización lo haya configurado. Una toma humana o el cierre de la ventana de 24 horas impiden el envío automático. Ver [Atención](/features/whatsapp-atencion) y [Documentos recibidos](/features/formularios-documentos#documentos-recibidos).
- **La historia** (`WhatsAppAssistantTurnReader`): hasta 10 mensajes de las últimas 24 horas que entraron o salieron de verdad, y hasta 10 acciones ya aplicadas.
- **Recuperación de una respuesta ya cobrada.** Al liquidar una ráfaga se guarda la propuesta validada y cifrada en la misma transacción. La copia privada vence a las 24 horas y usa el circuito de limpieza de resultados del asistente. Si se interrumpe la escritura en el chat, al recibir de nuevo la misma ráfaga se puede recuperar sin otra llamada al modelo. La recuperación exige la misma organización, canal, conversación, entrada, fecha de la ráfaga, modalidad y contexto del asistente. Se vuelve a validar la propuesta y el chat antes de aplicarla. Un borrador manual solo se recupera como borrador. Si la llamada pudo ocurrir y falta una copia válida, el turno queda con resultado incierto sin repetir el gasto.
- **Los candidatos:** hasta `StructuredFormOfferCandidate.MaxPerTurn` formularios, ordenados por nombre antes de cortar; los rechazados no vuelven hasta que pasa «Volver a ofrecer».
- **Las acciones** (`AssistantChannelProposalPolicy`): de 1 a 3, en el orden en que se pidieron, y un formulario va solo. La bandeja debe permitir la acción. Si hay un caso, se comprueba que esté activo, corresponda a la audiencia y la entrada y coincida con la acción. Los textos fijos salen del caso vigente.
- **Sin caso.** La bandeja puede ofrecer responder con el conocimiento confirmado. El motor separa los temas pendientes, pide aclarar las consultas ambiguas y contrasta las cifras con las fuentes del turno. Si falta el dato, descarta el silencio genérico, un pase injustificado o una cifra sin respaldo y propone una aclaración que se puede seguir por texto. No presupone que haya botones habilitados. Conserva el tema sin datos personales si recibió uno válido. La descripción del tema no es una fuente. La hora local sale del reloj del pedido.
- **Precio y gratuidad.** Para proponer o recuperar una respuesta de conocimiento, `AssistantChannelPricePolicy` exige que el dato corresponda al servicio consultado y conserve el importe, la moneda y las condiciones de una fuente autorizada vigente. Se comprueba la cita completa de productos o políticas, o la respuesta de la pregunta frecuente correspondiente. Una cifra de la dirección o de otro servicio no acredita un precio. Aunque el modelo omita el faltante, al proponer se aclara la falta del dato y al recuperar se rechaza un recibo sin respaldo. Lo cubren `AssistantChannelResolutionTests` y `AssistantConversationAgentTests`.
- **Pase.** Fuera de una regla activa de pase, se comprueba el pedido directo en el último mensaje entrante con `ConversationCasePolicy.RequestsPerson`, también al recuperar. Una cita, una negación, un pedido anterior y el motivo que escribió el modelo no dan permiso. El canal comprueba nuevamente las condiciones antes de actuar.
- **Saludo y formulario.** Ante «Hola, quiero cargar gastos», el saludo de la persona no requiere una acción propia. Si hay un formulario autorizado para ese pedido, se ofrece una sola vez. Si la propuesta mezcla la oferta y otra acción, se rechaza el conjunto, también al recuperar el turno. No se deduce del texto libre que una de las dos sea un saludo. El descarte no envía nada ni repite la inferencia. Si la persona pide un formulario y también hablar con alguien, el canal da prioridad al pedido humano tras revalidarlo. Ninguna parte de la propuesta mixta motiva ese pase. Ver [Atención](/features/whatsapp-atencion).
- **Dos respuestas.** Si hay un horario confirmado y una segunda pregunta sin fuente, se conservan en orden el horario y la aclaración. El canal debe revalidar cada salida antes del despacho, aun sin botones, y ofrecer el menú una sola vez al final cuando esté habilitado.
- **Horario de hoy.** En la simulación, la propuesta y la recuperación se toma la fecha local del último mensaje entrante en la zona de la organización. Si hay una fecha especial, rige antes que el horario semanal y las preguntas frecuentes. Se contrasta el tramo completo o el cierre del día. Si falta fecha o evidencia del horario, se pide aclaración y se rechaza cualquier recibo que afirme ese dato sin respaldo. Lo comprueban `AssistantChannelResolutionTests` y `AssistantConversationAgentTests`.
- **Los topes** se cuentan por chat y día civil de la organización (`WhatsAppAssistantCounterGuard`), con los del asistente que contesta.
- **Falla y tope.** El canal distingue un rechazo de una propuesta, una falla y un límite. La entrega de Menú de Traspaso 23 agrega las opciones compatibles para estos casos, sin otra consulta al modelo ni revelar importes. Tampoco autorizan un pase un audio sin transcripción, un documento cuya oferta falló o una segunda duda al crear un formulario. El lector de Menú interpreta el indicador anterior de autoría (`Handoff` con `ClarificationActionId`) como aclaración agotada. El pedido expreso de atención humana se resuelve antes de la autoría. Si una persona tomó el chat, venció la ventana o se apagó el módulo, se detiene la respuesta automática.

## Un empleado le pregunta a su Asistente

Un integrante le escribe al WhatsApp interno de su organización y la respuesta la da **su** Asistente, con sus permisos de ese momento. Nace apagado: lo habilita `Assistant:Channel:PersonQuestionsEnabled` en toda la instalación, «WhatsApp de los empleados» en la configuración del Asistente de la organización y, por último, cada persona ([contrato](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/docs/plans/inteligencia-artificial/etapas/ia-base-comun/spec-parte-whatsapp.md)).

- **El permiso.** Lo da cada persona con su sesión y vale para un teléfono suyo. Quien tiene espacio Personal lo guarda en el vínculo de ese chat y quien entró por una invitación, en `WhatsAppMemberAssistantAccesses`. Dejar la organización, sacar el teléfono o un aviso de IA nuevo lo dejan sin efecto. Quien tiene `users.manage` puede ver y cortar el de otra persona, no darlo. Cortarlo alcanza a todos los números de la organización a los que le escribe desde ese teléfono.
- **Apagado también se corta.** Sin la función, sin `assistant.use` o sin el módulo Asistente, `GET /api/me/whatsapp/assistant` responde `enabled: false` con solo los teléfonos que esa persona ya había permitido en esa organización. Puede cortarlos, no permitir otros. Si no los corta, el permiso vuelve a valer al prender la función. Mi cuenta muestra la caja si la función está prendida o si hay algún teléfono permitido.
- **La versión del aviso.** `noticeVersion` tiene que ser la del texto que muestra la pantalla. Si el servidor ya tiene otra, no se puede permitir y se pide recargar. Al cambiar el texto del aviso se sube la versión en el front y en el back, juntos.
- **Qué va a su Asistente.** Un dato, un reporte, cómo se hace algo, un cambio o algo que no le anda. Lo decide una llamada corta que paga la organización (`AssistantPersonIntentRequester`). Un saludo o pedir una persona siguen como siempre. Lo que no se entiende solo va a su Asistente si lo último que recibió fue de él, hace menos de una hora. Ante una falla no se adivina: sigue con quien atiende.
- **Una ráfaga se contesta junta.** Lo que escribió o dijo de corrido, con la pausa y el tope de toda ráfaga (`WhatsAppPersonBurstPolicy`), se clasifica y llega en un solo texto. La fila de la pregunta guarda los identificadores. Si además había un aviso o un pedido para una persona, su Asistente dice que no lo hizo y el chat sigue esperando. Si pidió hablar con una persona y a Internos lo atiende el asistente, el pase va después de la respuesta (`WhatsAppPersonHandoffWriter`).
- **Un audio que llega tarde a texto.** Si se transcribe cuando ya había otro mensaje después, no abre una ráfaga: deja su propia señal. Espera a que se atienda la ráfaga pendiente, que puede llevárselo, y después se clasifica y se contesta aparte. No se contesta si en el medio respondió una persona (`WhatsAppPersonContextResolver.ReadLateAsync`).
- **Cuándo deja de esperar.** Cuando todo lo recibido desde que el chat espera, de cualquier tipo, está contestado o era un saludo. Una foto, un pedido viejo o más de 50 mensajes lo dejan esperando.
- **Las que esperan.** Cada cierre despierta a la siguiente, también el de una que no se admitió. Borrar la conversación mientras se contesta también lo hace, y el chat pasa a la persona que se había pedido (`ILinkedPersonChannel.QuestionRemovedAsync`). La que espera vuelve además sola, al minuto y cada vez más tarde, hasta que se cierra la ventana de 24 horas, por si ese aviso se pierde.
- **Antes de permitirlo.** Le contesta quien contesta hoy y además recibe un enlace fijo. Con Internos atendido por personas su mensaje no se lee con IA y el enlace llega una vez por versión del aviso o de los términos y por período en la organización. Con el asistente de Internos, hasta una vez por día y solo si era una consulta. Permitirlo cierra ese aviso, así que si después lo corta recibe otro. Al permitirlo se contesta lo último que escribió, si tiene menos de una hora y no se lo contestó el asistente ni una persona.
- **Términos nuevos.** Si le falta aceptar alguno, su Asistente no contesta aunque ya lo haya permitido. Recibe «Antes tenés que aceptar los términos nuevos» con el enlace, con la misma frecuencia que el permiso.
- **Los enlaces** están en `ReturnUrls`: `/org/asistente/whatsapp?tenant=…` permite desde Empresa, `/mensajes/asistente?chat=…` desde Personal y `/org/asistente?tenant=…&conversation=…` abre la respuesta.
- **Las pantallas** están en `src/modules/whatsapp/consent` del front. Permitir muestra el aviso de IA y manda la versión que se leyó. Si el servidor pide otra, se pide recargar. Desde Empresa se elige el teléfono con la pregunta más nueva esperando. Mi cuenta y Personal dejan cortar lo ya permitido aunque se haya apagado. La pestaña de la ficha (`userDetailTabs`, con `availability`) aparece solo si esa persona permitió algún teléfono. La conversación del enlace se abre una vez y sale de la dirección.
- **Qué herramientas ve.** La misma selección corta del Inicio, entre las que esa persona puede usar por WhatsApp, más la guía. Las demás las busca en `assistant_catalog` y las usa en el paso siguiente.
- **La respuesta es privada.** El texto va solo en el envío cifrado. El chat, «Mensajes», la búsqueda y los avisos dicen «El Asistente le respondió en privado». La conversación queda en su Asistente, una por día y por chat, con el mismo cupo y el mismo presupuesto.
- **Qué se vuelve a mirar.** El chat, la cuenta, el teléfono, el permiso, el módulo y quién atiende se comprueban al recibir, antes y después de cada consulta y justo antes de mandar. También lo que usó la respuesta, con su empresa. Si cambió el permiso de un dato sale «Ya no puedo mostrarte eso.». Si conserva el permiso y cambió lo consultado, «Eso cambió desde que lo consulté…». Si cortó el permiso o alguien tomó el chat, no sale nada.
- **Número que también está en un celular.** Solo sale «Te contesté en la app» con el enlace, porque el texto quedaría en ese celular.
- **Lo que se puede cambiar** son las acciones simples, con [un botón](#confirmar-con-un-botón) y con su propio interruptor. Para lo demás, el Asistente explica en qué pantalla se hace.
- **Dos versiones.** El turno lleva su canal y el motor 8 (`AssistantTurnWork.PersonChannelEngineVersion`), que una copia anterior no toma. El interruptor se prende un despliegue después.
- **Cola.** `whatsapp.ask-person-question`, `whatsapp.deliver-person-answer` y `whatsapp.resume-person-question` ([trabajos de fondo](/architecture/trabajos-de-fondo)). Repetir un mensaje no repite el turno ni la respuesta.

## Confirmar con un botón

El mismo empleado puede pedirle un cambio a su Asistente y confirmarlo en el chat, por ejemplo mandar un pedido a Soporte. Vale para toda acción que se confirma en el chat de la app, sale por WhatsApp y tiene su `IAssistantActionWriter` ([contrato](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/docs/plans/inteligencia-artificial/etapas/ia-base-comun/spec-parte-whatsapp.md#confirmar-con-el-botón)).

**Cuándo se ofrece.** Hacen falta cinco cosas: `Assistant:Channel:PersonActionsEnabled` en toda la instalación, haber permitido el chat desde `PersonActionsAllowedSinceUtc`, todo lo que pide [preguntar](#un-empleado-le-pregunta-a-su-asistente), la acción calificada con el modelo del turno (`qualified-actions.json`, hoy vacía) y el permiso de la persona. Sin alguna, el Asistente explica cómo se hace.

```mermaid
%%{init: {'theme':'base','themeVariables':{'primaryColor':'#EEF2FF','primaryBorderColor':'#4F46E5','primaryTextColor':'#312E81','lineColor':'#4F46E5','edgeLabelBackground':'#EEF2FF','fontSize':'15px'},'flowchart':{'nodeSpacing':24,'rankSpacing':34,'padding':9,'wrappingWidth':150}}}%%
flowchart TD
  A["La persona pide un cambio"] --> B["Su Asistente prepara la propuesta, sin guardar"]
  B -->|"Simple y entra en un mensaje"| C["Tarjeta con dos botones"]
  B -->|"Con enlace"| D["Resumen con el enlace a la app"]
  C --> E["Toca el botón: la entrada lo sella y lo encola"]
  E --> F["La cola entra como esa persona y vuelve a comprobar todo"]
  F -->|"Sigue valiendo"| G["Guarda por el servicio de siempre y contesta"]
  F -->|"Algo cambió"| H["No guarda y dice por qué"]
```

- **La tarjeta** muestra todo lo que se va a guardar, con los nombres y los textos del servidor (`LinkedPersonProposalPolicy` y `WhatsAppPersonTextBuilder.Actions.cs`). Un dato que no se puede nombrar entero la manda a la app. WhatsApp admite veinte letras por botón: con un nombre más largo dice «Confirmar».
- **Lo que va con enlace** es lo delicado, lo privado, lo que lleva adjuntos y lo largo: sin botón, con el enlace a la conversación, donde está la misma propuesta. Va resumido, salvo el privado (`AssistantActionReview.IsPrivate`): manda solo el aviso de que lo escrito en el chat lo puede leer quien atiende el número, sin ningún valor ni lo que redactó el modelo.
- **Solo guarda el botón.** Un «sí» o un audio que dice «dale» reciben «Tocá «Enviar a soporte» para confirmarlo», sin consultar a la IA (`WhatsAppGuidancePolicy.IsAffirmation`). «Cambiar algo» manda a su Asistente lo próximo que escriba.
- **Cómo se guarda.** La entrada anota el botón en `WhatsAppAssistantActions` (`PersonConfirm`) y encola `whatsapp.save-assistant-action`. `WhatsAppPersonActionService` entra como esa persona (`ILinkedAccountScope`) y llama a [`ILinkedPersonActions`](/features/asistente-acciones#acciones-crear-editar-y-eliminar), con la clave que usaría la app. El permiso del chat se mira otra vez justo antes de guardar. La auditoría dice «por WhatsApp».
- **Una sola vez.** Dos toques, la cola repetida, dos copias o la app a la vez dejan un guardado y un comprobante. El que llega segundo recibe «Eso ya está hecho». Si otro lo está guardando, espera cinco segundos y vuelve a mirar.
- **El permiso que vale** es el que tenía el chat cuando se mostró la tarjeta. Si lo cortó y volvió a darlo, ese botón ya no sirve.

| Si al tocarlo… | Contesta |
|---|---|
| la corrigió después | «Esa propuesta ya cambió. Usá la última.» |
| pasaron 24 horas o borró la conversación | «Esta propuesta venció…» |
| la cola se atrasó más de diez minutos | «Tardé más de lo normal y no guardé nada. ¿Lo hago ahora?», con el botón |
| perdió el permiso de la acción | «Ya no tenés permiso para «…». No guardé nada.» |
| cambió lo que nombra | «Cambió desde que te lo mostré. No guardé nada…» y pregunta si lo muestra de nuevo |
| ahora exige la pantalla | el enlace, sin guardar |
| cortó el permiso del chat o dejó la organización | «Desde este chat ya no puedo hacer cambios…» y que se fije en la app si ya había quedado |
| alguien tomó el chat | «Ahora no puedo hacer cambios desde este chat: lo está atendiendo una persona…», con el enlace |
| se apagó el módulo, el Asistente o la función | «Esa función ya no está prendida. Fijate en la app si ya había quedado.» |
| la regla del área no lo deja | el motivo de siempre y «No guardé nada.» |
| no se sabe si quedó | «No pude confirmar si quedó…», con el enlace |
| el número está también en un celular | no guarda y va solo «Te contesté en la app», con el enlace |

Las respuestas que se deciden antes de mirar el comprobante (permiso del chat, quién atiende o función apagada) nunca dicen que no se guardó: pudo quedar con un toque anterior. Si se guardó y no se pudo marcar la propuesta, contesta igual que se guardó.

- **Quien atiende Internos** ve el título del botón que tocó la persona y «El Asistente le respondió en privado». Nunca la tarjeta ni el resultado.
- **Prenderlo.** El mensaje de cola es nuevo, así que `PersonActionsEnabled` se prende un despliegue después de que todas las copias lo atienden ([ADR 0060](/decisions/0060-dos-versiones-conviven)), y después de `PersonQuestionsEnabled`. Junto va `PersonActionsAllowedSinceUtc`, la hora UTC en que terminó de publicarse el front con el aviso de los cambios; sin ella la API no arranca. Quien permitió antes sigue consultando sin botones y los recibe si lo corta y lo vuelve a permitir. Nadie tiene que reaceptar el aviso de IA. Para volver atrás, primero se apaga. Los botones que ya salieron contestan que la función no está prendida.
- Lo comprueban `WhatsAppActionButtonTests` y `WhatsAppPersonQuestionRouteMigrationTests`.

## Asistentes por equipo

- En **WhatsApp › Asistentes**, con `whatsapp.manage`, se dan de alta, prueban, editan, dan de baja y reactivan asistentes secundarios. El alta copia el perfil, los casos y los límites del principal; el conocimiento es de la organización.
- El principal siempre existe y siempre está activo: si falta, abrir la lista lo crea con el nombre de la organización. El nombre de un asistente es único en la organización, sin distinguir mayúsculas, acentos ni espacios.
- El equipo guarda su asistente (`WhatsAppTeams.AssistantId`) como un id opaco: el asistente no conoce a los equipos. Los límites son los del asistente que contesta; el contador y los rechazos, del chat.
- Errores: 404 `Assistant.Agent.NotFound`; 400 `Assistant.Agent.NameDuplicate` (en `profile.name`); 409 `Assistant.Agent.PrimaryRequired` (dar de baja el principal); 400 `WhatsApp.Team.AssistantUnavailable`.
- Las acciones las declara `WhatsAppAgentActionSource`; reactivar no es una acción.

---

*Revisado el 02/01/2027.*
