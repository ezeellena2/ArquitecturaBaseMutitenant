# Base común de IA · WhatsApp del empleado

**Estado:** pendiente · parte de la [spec](spec.md). Preguntar es la entrega E2; confirmar con un botón, la E3.

**La idea: WhatsApp es otra ventana a la conversación que esa persona ya tiene con su Asistente.** La pregunta entra por Internos, corre en el mismo motor que el Inicio, con la cuenta y los permisos de quien escribe, y la respuesta vuelve por WhatsApp. No hay otro motor, otro presupuesto ni otra copia de los datos, y se puede seguir en la app donde se dejó.

## Quién puede preguntar

El número identifica el chat. Quien da los permisos es la cuenta que la persona **vinculó** a ese chat con un código. Tiene que pasar todo esto:

| Condición | Si falta |
|---|---|
| Número de la organización, con WhatsApp y el Asistente prendidos | sigue como hoy |
| Teléfono verificado de un miembro activo | es un cliente: va a Clientes, como hoy |
| Chat vinculado a su cuenta antes de ese mensaje | contesta el asistente de Internos y, una vez por día, «Para contestarte con datos de la organización, vinculá este chat a tu cuenta», con el enlace |
| Internos en modo Asistente y sin tomar | contesta la persona que atiende |
| Permiso `assistant.use` | contesta el asistente de Internos |
| Aviso del Asistente aceptado | se le muestra ([abajo](#el-aviso-del-asistente)) |
| Sin documentos legales por aceptar | «Antes tenés que aceptar los términos nuevos», con el enlace a la app |

Se mira al recibir, antes y después de cada herramienta y otra vez justo antes de mandar.

## Qué pasa con cada mensaje

1. **Se clasifica,** con la clasificación que ya existe. Suma «consulta» y deja de pedir permiso para crear formularios.

   | Pide | Contesta |
   |---|---|
   | crear un formulario o un catálogo | el camino de hoy, con su borrador y su botón |
   | un dato, un reporte, cómo se hace algo o un cambio | su Asistente |
   | lo demás: un saludo, algo que la organización cargó para Internos, hablar con alguien, o si no está claro | el asistente de Internos, como hoy |

2. **La pregunta entra en su conversación.** Una por ventana de 24 horas, así «¿y en Norte?» se entiende. En la app aparece en su lista como «Por WhatsApp». Si la anterior todavía se está contestando, la nueva espera.
3. **Corre igual que en el Inicio,** con el mismo modelo y el mismo catálogo. Lo que un área excluyó de WhatsApp no se ofrece.
4. **Vuelve en texto corto:** hasta cinco filas y el total («Te muestro 5 de 34»), y el enlace a esa misma conversación, donde están la tabla, la planilla y las fuentes. Un reporte manda el resumen. Un audio usa la transcripción que ya se hace.
5. **Justo antes de mandar** se vuelve a mirar la cuenta, el vínculo, la membresía, el módulo y el permiso de lo que se consultó. Si algo se quitó, no sale: «Ya no puedo mostrarte eso.»

## Quién paga y con qué tope

- **La organización,** con el presupuesto mensual del Asistente que ya tiene. Una consulta cuesta lo mismo que en el Inicio: unos USD 0,035, medidos el 21/12, más menos de un centavo para clasificar.
- **El cupo diario es uno solo por persona,** sumando Inicio, ícono y WhatsApp. Otro canal no da más consultas.
- **No gasta** el tope de respuestas del asistente de Internos ni usa plantillas: siempre contesta dentro de la ventana de 24 horas.
- Sin lugar, contesta un texto fijo, sin IA: «Llegaste a tus consultas de hoy. Mañana podés seguir.» o «La organización llegó al tope del Asistente de este mes.»

## El aviso del Asistente

La primera vez, antes de consultar, va el mismo aviso que en la app: «Tus consultas las procesa un proveedor de IA; no subas datos sensibles», con el enlace a privacidad y el botón «Entendido». La pregunta queda esperando y se contesta al tocarlo. Vale para los dos lados: quien ya lo aceptó en la app no lo ve. Hoy, a quien no lo aceptó nadie se lo dice.

## Si ve varias empresas

La **organización** la fija el número: quien trabaja en dos le escribe al de cada una. La **empresa:**

- si puede ver una sola, se usa esa y se la nombra;
- si la pregunta la nombra, esa;
- si hay varias y no dijo cuál, pregunta una vez: «¿De cuál? Norte o Sur». Vale para el resto de la conversación.

No depende del modelo: sin `companyId`, la consulta devuelve «falta la empresa» con las que puede ver. Es la misma regla en la app.

## Qué ve quien atiende Internos

**Recomendado: solo quien preguntó.** En el chat queda la pregunta, como hoy, y en lugar de la respuesta «El Asistente le respondió en privado», con su estado de envío. La respuesta salió con los permisos de Ana, y quien atiende puede no tenerlos.

El texto **no se guarda** en el chat. Por eso no aparece en la lista, la búsqueda, los avisos en vivo, la exportación ni el historial del asistente de Internos, tampoco en una copia vieja de la app. A sus «Mensajes» personales va ese mismo texto fijo: un dato de la organización no sale de ella.

## Confirmar con el botón

**Lo simple** muestra todo lo que se va a guardar y dos botones: «Invitar» y «Cambiar algo». **Lo delicado o dudoso,** y lo que no entre en 1.024 caracteres, manda el resumen y el enlace que abre la pantalla completa.

Al tocar «Invitar»:

1. La entrada de WhatsApp sella el botón y encola. No guarda ahí: el servicio abre su propia transacción y no se anidan.
2. El consumidor vuelve a mirar cuenta, vínculo, miembro, módulo y chat, y entra como esa persona.
3. Pide la clave del intento de la propuesta, **la misma que usaría la app.**
4. `ActionSaveInvoker` autoriza, vuelve a resolver y validar con la versión que se mostró, autoriza de nuevo y llama al escritor del área.
5. Marca la propuesta como guardada y contesta «Invité a ana@ejemplo.com», con «Ver».

| Si… | Pasa |
|---|---|
| lo toca dos veces, o en el teléfono y en la app | hay una sola clave: se guarda una vez y al otro se le dice «Eso ya está hecho» |
| el botón es de una propuesta vieja | «Esa propuesta ya cambió. Usá los botones de la última.» |
| pasaron 24 horas | «Esta propuesta venció. Si todavía querés hacerlo, pedímelo de nuevo.» Tocar un botón abre la ventana, así que se puede contestar |
| perdió el permiso | «Ya no tenés permiso para invitar personas. No guardé nada.» |
| lo que iba a cambiar ya es otro | «Cambió desde que te lo mostré. No guardé nada.» |
| desvinculó el teléfono o dejó de ser miembro | «No guardé nada: este chat ya no está vinculado a tu cuenta.» |
| alguien tomó el chat | «No guardé nada: este chat lo está atendiendo una persona», con el enlace para hacerlo en la app |
| se apagó el módulo o el Asistente | «Esa función ya no está prendida. No guardé nada.» |
| la regla de la ruta lo rechaza | el motivo de siempre: «Esa persona ya es parte de la organización.» |
| se cortó en el medio | la cola repite con la misma clave. Si no se puede comprobar: «No pude confirmar si quedó. Fijate en Usuarios.» |
| escribe «sí» | no guarda: «Tocá Invitar para confirmarlo.» |

**Un teléfono prestado o robado** puede consultar y confirmar lo simple mientras siga vinculado. Lo limita que lo delicado pide entrar en la app, que el vínculo se corta desde Mi cuenta en el momento y que cada cambio queda en la auditoría a nombre de la persona.

## Datos de WhatsApp

**No suma tablas ni columnas.**

| Dato | Dónde queda |
|---|---|
| La pregunta y la respuesta | `AssistantMessages`, en la conversación privada de la persona, con su plazo. `ContextJson` dice que vino de WhatsApp y a qué chat se contesta |
| La propuesta y su intento | `AssistantProposals`, como en la app |
| Qué chat, qué propuesta y qué botón | `WhatsAppAssistantActions`, con tipos nuevos y sin el contenido |
| El texto por mandar | el envío pendiente, cifrado, que se vacía al terminar |

- **Datos personales:** la exportación, la baja de la cuenta y el borrado son los del Asistente. Borrar la conversación en la app no borra lo que ya llegó al teléfono, y se avisa ahí.
- **Dos versiones:** `Assistant:Channel:PersonQuestionsEnabled` se prende un despliegue después. Hasta entonces nadie clasifica como consulta.
- **Volumen:** un mensaje de cola por pregunta, otro por respuesta y otro por botón, con el cupo de la persona como tope. Nada consulta cada tanto.
- **Ubicación (H01):** todo es de la organización. Los teléfonos, los vínculos y la aceptación del aviso siguen donde están.

## Las dos piezas nuevas

- **`ILinkedAccountScope`:** entra como la cuenta vinculada después de revalidarla, para escribir. Es la hermana de `RunForLinkedAccountAsync`, que sigue para lo que solo lee: clasificar y controlar la entrega.
- **`ILinkedPersonAssistant`:** el puerto con el que WhatsApp pregunta, lee la respuesta, acepta el aviso y confirma. Lo implementa el módulo Asistente. Si se retira, no hay consultas y Internos sigue como hoy.

## Qué verificar

- Las [diez preguntas](spec-parte-canales.md#diez-preguntas) dan los mismos datos que en el Inicio, y sin el permiso no dan ninguno.
- Dos empleados del mismo chat de Internos no ven la respuesta del otro: ni por la API, la búsqueda, los avisos en vivo, la exportación o el modelo.
- Quitar el permiso, el vínculo o el módulo entre preguntar y mandar deja la respuesta sin salir.
- Cada fila de la tabla del botón, con dos copias de la Api y con el mensaje repetido por la cola.
- Un empleado sin vincular, uno sin permiso y un cliente reciben exactamente lo de hoy.
- Con el módulo Asistente retirado, WhatsApp compila y contesta. Con WhatsApp retirado, el Asistente también.
