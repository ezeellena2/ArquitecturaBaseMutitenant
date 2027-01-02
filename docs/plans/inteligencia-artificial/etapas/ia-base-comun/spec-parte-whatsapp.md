# Base común de IA · WhatsApp del empleado

**Estado:** pendiente · parte de la [spec](spec.md). Preguntar es la entrega E2; confirmar con un botón, la E3.

**La idea: WhatsApp es otra ventana al Asistente que esa persona ya tiene.** La pregunta entra por el chat de la organización, corre en el mismo motor que el Inicio, con la cuenta y los permisos de quien escribe, y la respuesta vuelve por WhatsApp. No hay otro motor, otro presupuesto ni otra copia de los datos.

## Quién puede preguntar

El número identifica el chat. Los permisos son de la cuenta. Tiene que pasar todo esto:

| Condición | Si falta |
|---|---|
| La organización lo prendió en Configuración › Asistente. **Viene apagado** (Ezequiel, 26/12) | sigue como hoy |
| Número de la organización, con WhatsApp y el Asistente prendidos | sigue como hoy |
| Teléfono verificado de un miembro activo | es un cliente: va a Clientes, como hoy |
| La persona [lo permitió desde su cuenta](#la-primera-vez) para ese chat | contesta quien contesta hoy, y le llega [el enlace para permitirlo](#la-primera-vez) |
| Permiso `assistant.use` | contesta quien contesta hoy |
| Nadie tomó el chat ni está esperando a una persona que pidió | «Este chat lo está atendiendo una persona. Para consultarle a tu Asistente, entrá a la app», una vez y con el enlace |
| Sin documentos legales por aceptar | «Antes tenés que aceptar los términos nuevos», con el enlace |

**Anda también cuando a Internos lo atienden personas,** que es como viene de fábrica. La consulta la contesta su Asistente; lo demás va a quien atiende, como hoy. Si el chat ya esperaba por otra cosa, sigue esperando: contestar una consulta no lo da por atendido.

Se mira al recibir, antes y después de cada herramienta y otra vez justo antes de mandar.

### La primera vez

Permitirlo es un paso en la app, con su sesión, en Personal › Mensajes › «Tu Asistente por WhatsApp» o en Mi cuenta, desde Empresa. Ahí ve qué va a poder hacer, el riesgo («quien tenga ese teléfono desbloqueado puede preguntar en tu nombre») y el aviso de la IA de siempre, y toca «Permitir». Si el chat no estaba vinculado, se vincula ahí con el código de hoy. La pregunta que hizo espera una hora y se contesta sola.

**Quien entró por una invitación lo permite desde Empresa** (Ezequiel, 26/12/2026). Es el caso común de un empleado, y su cuenta no tiene espacio Personal. El enlace que recibe lleva a cada uno a la pantalla que puede usar, y no le crea un espacio que no pidió. Alcanza con su teléfono verificado; si no lo tiene, lo agrega ahí mismo.

Mi cuenta suma una caja, según el tablero `IA-CtxCuenta`: dice si está permitido, para qué teléfono y desde cuándo. «Permitir» abre la misma pantalla que en Personal y «Cortar» corta en el momento, sin preguntar. **El permiso es de cada teléfono:** con dos en la cuenta va un renglón por cada uno, y si lo cambia, la caja dice para cuál era y se permite de nuevo. No aparece si la organización no lo prendió, si la persona no puede usar el Asistente o si falta alguno de los dos módulos.

**El permiso está en un solo lugar por persona.** Con espacio Personal, en el vínculo del chat, que lo exige (`ConsumerTenantId`). Sin él, del lado de la organización. Si más adelante crea su espacio, el permiso pasa al vínculo cuando este nace. Así, cortarlo en cualquiera de las dos pantallas lo corta.

**Qué se hace con cada mensaje** depende de quién atiende Internos. A quien no lo permitió no se le lee con IA nada que hoy no se lea:

| A Internos lo atiende | Quien no lo permitió | Quien lo permitió |
|---|---|---|
| el asistente | se clasifica, como hoy. Le contesta el asistente y, si es una consulta, además le llega el enlace, hasta una vez por día | se clasifica. La consulta va a su Asistente |
| una persona | no se clasifica. Lo ve quien atiende y además le llega el enlace, una vez, con un texto fijo | se clasifica. La consulta va a su Asistente; lo demás, a quien atiende |

**WhatsApp contesta siempre.** El enlace es otro mensaje y nunca reemplaza la respuesta de quien contesta hoy. «Una vez» es por versión del aviso o de los términos y por período en la organización. Si lo permitió y después lo cortó, la próxima consulta vuelve a traer el enlace.

**La pregunta que espera no suma dónde guardar.** Es el último mensaje del chat, si tiene menos de una hora y nadie lo contestó: se clasifica al permitirlo. Con la respuesta del asistente o de una persona ya no espera, y el enlace dice que vuelva a preguntar. Cada aviso (el enlace, o que lo atiende una persona) deja su fila en `WhatsAppAssistantActions`, sin contenido, y antes de mandar otro se mira la última.

**No alcanza con el vínculo de hoy.** Se puede hacer con un botón en el mismo chat, y muchos se hicieron solo para ver «Mensajes». Los que ya existen no ganan nada hasta que la persona lo permita. Por eso tampoco se acepta el aviso con un botón de WhatsApp: podría tocarlo otra persona.

Se corta desde cualquiera de las dos pantallas. Si le roban el teléfono, lo corta también quien tiene `users.manage`, desde la ficha del usuario y sin darlo de baja. Se corta solo al desvincular el chat, al cambiar de teléfono y al dejar la organización: quien vuelve lo permite de nuevo.

### Un número que también está en un celular

Si la organización usa el mismo número en la app WhatsApp Business de un celular (`Coexistence`), quien tiene ese celular lee todos los chats. Entonces por WhatsApp va solo «Te contesté en la app», con el enlace: ni datos, ni tarjetas, ni resultados. Se mira al mandar, porque puede cambiar al volver a conectar el número.

## Qué pasa con cada mensaje

1. **Se clasifica,** según [quién atiende y si lo permitió](#la-primera-vez). Hoy eso depende de tener prendido Formularios y un modelo apto para armarlos: se separa. La paga la organización, con el modelo de «Conversaciones de WhatsApp».

   | Pide | Contesta |
   |---|---|
   | crear un formulario o un catálogo | el camino de hoy, con su borrador y su botón |
   | un dato, un reporte, cómo se hace algo, un cambio, o algo que no le anda («no me anda la planilla», «avisale a soporte que…») | su Asistente |
   | lo demás, o si no está claro | quien contesta hoy |

   **Si lo último que recibió fue de su Asistente, hace menos de una hora,** lo que no está claro va a su Asistente: «Norte», «1», «dale» o lo que sigue a «Cambiar algo».
2. **La pregunta entra en su conversación,** una por día y solo con lo que se habló por WhatsApp. En la app aparece como «Por WhatsApp · 26/12/2026». Si la sigue en la app o se llena, por WhatsApp empieza otra. Si la anterior todavía se está contestando, la nueva espera y la despierta el cierre de la otra, también si no se pudo admitir. Si ese cierre no llega porque borró la conversación, vuelve sola al minuto y después cada vez más tarde, dentro de las 24 horas.
3. **Corre igual que en el Inicio,** con el mismo modelo y el mismo catálogo. Lo que un área excluyó de WhatsApp no se ofrece ni se ejecuta: el canal viaja sellado con el turno hasta cada herramienta.
4. **Vuelve en texto corto:** hasta cinco filas y el total («Te muestro 5 de 34»), y el enlace a esa conversación en la app, donde están la tabla, la planilla y las fuentes. Si hay que elegir, van botones, hasta tres, o una lista, hasta diez. Un audio usa la transcripción que ya se hace.
5. **Justo antes de mandar** se vuelve a autorizar cada consulta que se usó, con su empresa. Si algo se quitó, no sale: «Ya no puedo mostrarte eso». Si conserva el permiso y cambió el dato: «Eso cambió desde que lo consulté».

**Una foto, un documento o una planilla** siguen el camino de hoy: cargar documentos o armar un formulario. Su Asistente no los lee por WhatsApp en esta entrega. **Si pide varias cosas juntas,** contesta la consulta y dice qué quedó sin hacer. Lo que escribe de corrido, también en un audio, se clasifica y se contesta junto. El chat deja de esperar solo cuando todo lo que llegó desde que espera está contestado. Si entre esos mensajes pidió hablar con una persona y a Internos lo atiende el asistente, el chat pasa a una persona después de la respuesta.

## Quién paga y con qué tope

- **La organización,** con el presupuesto mensual del Asistente que ya tiene. Una consulta cuesta lo mismo que en el Inicio: unos USD 0,035, medidos el 21/12, más menos de un centavo para clasificar.
- **El cupo diario es el de siempre,** por persona y organización, sumando Inicio, ícono y WhatsApp. Otro canal no da más consultas.
- **No gasta** el tope de respuestas del asistente de Internos ni usa plantillas: siempre contesta dentro de la ventana de 24 horas.
- Si se agota el cupo, no volver a invocar IA. Para el empleado autenticado, explicar el límite que puede ver. Para el cliente, no exponer el gasto ni el cupo de la organización. Ofrecer el menú sin pase automático según el [motor](spec-parte-casos.md#motor-de-respuestas). Presentación por confirmar.

## Si ve varias empresas

La **organización** la fija el número. La **empresa:**

- si puede ver una sola, se usa esa y se la nombra;
- si la pregunta la nombra, esa. En la app, si está parada en la ficha de una empresa, esa;
- si hay varias y no se sabe, pregunta una vez, con botones: «¿De cuál?». Vale hasta que nombre otra o cambie de pantalla.

La respuesta siempre dice de qué empresa habla. No depende del modelo: sin `companyId`, la consulta devuelve «falta la empresa» con las que puede ver. Es la misma regla en la app.

## Qué ve quien atiende Internos

**La respuesta la lee solo quien preguntó.** Lo decidió Ezequiel el 26/12. En el chat queda la pregunta, como hoy, y en lugar de la respuesta «El Asistente le respondió en privado», con su estado de envío. La respuesta salió con los permisos de Ana, y quien atiende puede no tenerlos.

**Todo lo que le manda su Asistente** deja ese texto fijo y pasa el mismo control al mandar: la respuesta, una repregunta, la tarjeta, el resultado y un error. El contenido **no se guarda** en el chat, así que no aparece en la lista, la búsqueda, los avisos en vivo, la exportación ni el historial del asistente de Internos, tampoco en una copia vieja de la app. A sus «Mensajes» personales va el mismo texto fijo: un dato de la organización no sale de ella.

## Confirmar con el botón

**Lo simple** muestra todo lo que se va a guardar y dos botones: «Invitar» y «Cambiar algo». **Lo delicado o dudoso,** y lo que no entre en 1.024 caracteres, manda el resumen y el enlace que abre la pantalla completa.

Al tocar «Invitar»:

1. La entrada de WhatsApp sella el botón y encola. No guarda ahí: el servicio abre su propia transacción y no se anidan.
2. El consumidor vuelve a mirar cuenta, permiso del chat, miembro, módulo y chat, y entra como esa persona.
3. Pide la clave del intento de la propuesta, **la misma que usaría la app,** y mira si ese intento ya dejó su recibo.
4. Compara lo que se nombra con lo sellado en la propuesta y con la versión que se mostró. `ActionSaveInvoker` autoriza, valida, autoriza de nuevo y llama al escritor del área.
5. Marca la propuesta como guardada y contesta «Invité a ana@ejemplo.com», con «Ver».

| Si… | Pasa |
|---|---|
| lo toca dos veces, o la cola repite el mensaje | el recibo del intento dice que ya está: «Eso ya está hecho» |
| confirma en el teléfono y en la app a la vez | el segundo espera, relee la propuesta y dice «Eso ya está hecho». Nunca muestra un error de clave |
| el botón es de una propuesta que se corrigió | «Esa propuesta ya cambió. Usá la última.» |
| pasaron 24 horas | «Esta propuesta venció. Si todavía querés hacerlo, pedímelo de nuevo.» Tocar un botón abre la ventana, así que se puede contestar |
| la cola se atrasó más de diez minutos | no guarda: «Tardé más de lo normal y no guardé nada. ¿Lo hago ahora?», con el botón |
| perdió el permiso | «Ya no tenés permiso para invitar usuarios. No guardé nada.» |
| lo que se iba a cambiar, o un rol que se nombró, ya es otro | «Cambió desde que te lo mostré. No guardé nada», y se muestra de nuevo |
| ahora pide la pantalla (al rol le sumaron un permiso) | manda el enlace. No guarda |
| lo cortó, desvinculó el teléfono o dejó de ser miembro | «Desde este chat ya no puedo hacer cambios: no está permitido en tu cuenta. Fijate en la app si ya había quedado.» |
| alguien tomó el chat | «Ahora no puedo hacer cambios desde este chat: lo está atendiendo una persona», con el enlace a la app |
| se apagó el módulo, el Asistente o el permiso de la organización | «Esa función ya no está prendida. Fijate en la app si ya había quedado.» |
| la regla de la ruta lo rechaza | el motivo de siempre: «Esa persona ya es parte de la organización.» |
| no se puede comprobar si quedó | «No pude confirmar si quedó. Fijate en Usuarios.» |
| escribe «sí» | no guarda: «Tocá Invitar para confirmarlo.» |

**Un teléfono prestado** puede consultar y confirmar lo simple mientras esté permitido. Lo limita que lo delicado pide entrar en la app, que invitar con botón es solo a [roles sin acceso a datos sensibles](spec-parte-acciones.md#las-acciones-de-hoy), que se corta en el momento desde dos lugares y que la auditoría dice que el cambio fue **por WhatsApp**.

## Datos de WhatsApp

**Suma una tabla,** para quien no tiene espacio Personal, dos columnas y la ruta de cada mensaje de cola.

| Dato | Dónde queda | Entrega |
|---|---|---|
| Que la persona lo permitió, y cuándo | `AssistantAllowedAtUtc` en `engagement.WhatsAppConversationLinks`. Nula en los vínculos de hoy. Sin espacio Personal, [`WhatsAppMemberAssistantAccesses`](spec.md#datos-) | E2 |
| Que la organización lo prendió | `EmployeeWhatsAppEnabled` en `tenant.AssistantOrganizationSettings`, apagado | E2 |
| La pregunta y la respuesta | `AssistantMessages`, en la conversación privada de la persona, con su plazo. `ContextJson` dice que vino de WhatsApp, a qué chat se contesta y qué consultas se usaron, con su empresa | E1 |
| La propuesta y su intento | `AssistantProposals`, como en la app | — |
| Qué chat, qué propuesta y qué botón | `WhatsAppAssistantActions`, con tipos nuevos y sin el contenido | — |
| El texto por mandar | el envío pendiente, cifrado, que se vacía al terminar | — |

- **La cola.** `messaging.route_message` tiene la lista cerrada de mensajes: cada uno nuevo lleva su migración. **Cada mensaje lo declara el módulo que lo consume,** WhatsApp, en `WhatsAppQueuedMessageContributor`, con su función y sus textos. Asistente y WhatsApp no se conocen: en el núcleo queda solo el tipo neutral que comparten, en `Application/Models/Conversations/`. Si se quita WhatsApp, sus declaraciones se van con él y no queda ninguna sin quien la reciba. Van uno por pregunta, uno por respuesta y uno por botón, con el cupo de la persona como tope.
- **Datos personales:** la exportación, la baja de la cuenta y el borrado son los del Asistente. Al dejar la organización, las conversaciones se borran: lo trae el [período de membresía](../../../notificaciones/etapas/n00-cimientos/spec.md) de Notificaciones, que va antes. Borrar la conversación en la app no borra lo que ya llegó al teléfono, y se avisa ahí.
- **Dos versiones:** `Assistant:Channel:PersonQuestionsEnabled` se prende un despliegue después. Hasta entonces la configuración no muestra la opción y nadie clasifica como consulta, así que una copia vieja nunca recibe un botón que no conoce.
- **Ubicación (H01):** la organización guarda sus conversaciones. El vínculo, los teléfonos y la aceptación del aviso siguen donde están.

## Las piezas nuevas

- **`ILinkedAccountScope`:** entra como la cuenta vinculada después de revalidarla, para escribir. Es la hermana de `RunForLinkedAccountAsync`, que sigue para lo que solo lee.
- **`ILinkedPersonAssistant`:** el puerto con el que WhatsApp pregunta, lee la respuesta y confirma. Lo implementa el módulo Asistente. Si se retira, Internos sigue como hoy.
- **El canal en `ExecutionActor`:** se sella en el turno y llega a cada herramienta, que corre en un alcance propio.

## Qué verificar

- Las [diez preguntas](spec-parte-canales.md#diez-preguntas) dan los mismos datos que en el Inicio, y sin el permiso no dan ninguno.
- Otro empleado no ve nada de lo que mandó el Asistente: ni por la API, la búsqueda, los avisos en vivo, la exportación o el modelo. Con el número también en un celular, no sale ningún dato.
- Un vínculo de antes no consulta nada hasta que la persona lo permite. Con Internos atendido por personas, su mensaje no se clasifica.
- Quitar el permiso, la empresa, el vínculo o el módulo entre preguntar y mandar deja la respuesta sin salir.
- «Norte», «1» y «dale» llegan a su Asistente después de una pregunta suya, y a quien atiende si no.
- Cada fila de la tabla del botón, con dos copias de la Api y con el mensaje repetido por la cola.
- Un empleado sin permitirlo, uno sin permiso y un cliente reciben exactamente lo de hoy.
- Con el módulo Asistente retirado, WhatsApp compila y contesta. Con WhatsApp o Integraciones retirados, el Asistente también.
