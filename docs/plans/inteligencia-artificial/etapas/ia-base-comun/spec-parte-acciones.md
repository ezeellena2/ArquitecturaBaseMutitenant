# Base común de IA · Hacer con un botón

**Estado:** pendiente · parte de la [spec](spec.md).

**Decidido por Ezequiel el 26/12:** lo simple se confirma con un botón en el mismo chat, también por WhatsApp. Lo delicado (quitar a alguien, borrar, cambiar permisos, pagar) abre la pantalla ya completa. La IA nunca guarda sin esa confirmación.

La regla que aplica cada área está en [¿Botón o pantalla?](spec-parte-declaracion.md#una-acción-botón-o-pantalla). Acá está aplicada a lo que ya existe, cómo se ve y cómo se guarda.

## Las acciones de hoy

El [contrato](../../../../contracts/assistant-actions.json) del 28/12 incluye 34 acciones y 35 definiciones porque `forms.settings.edit` conserva dos versiones. La tabla recoge la clasificación inicial de E3. Al revisar H1, incluir también Carpetas, `modules.request` y `modules.withdraw` y aplicar la regla a cada versión. La vista común se incorpora a las 24 acciones que ya admiten escritura MCP. Se habilitan cinco con clave, trece ediciones con versión y otras seis, de una en una con las pruebas de [#284](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/pull/284). Hasta entonces, o si el cliente no ofrece vistas, conservar la herramienta vigente. El panel mantiene sus reglas de confirmación.

| Acción | Se confirma con | Motivo o condición |
|---|---|---|
| `users.invite@1` · Invitar a una persona | **botón** | solo si **todos** los permisos de los roles están en una lista corta sin datos sensibles: usar el Asistente; ver usuarios, roles, empresas y sus personas, formularios y catálogos; y cargar respuestas. Con cualquier otro, también uno nuevo, pantalla (2) |
| `users.edit@1` · Cambiar los roles de una persona | pantalla | cambia permisos (2) |
| `users.remove@1` · Quitar a una persona | pantalla | quita (1) |
| `roles.create@1` · Crear un rol | pantalla | da permisos (2) |
| `roles.edit@1` · Editar un rol | pantalla | cambia permisos (2) |
| `roles.remove@1` · Quitar un rol | pantalla | quita (1) |
| `formpersondata.create@1` · Crear un dato de las personas | **botón** | |
| `formpersondata.edit@1` · Editar un dato de las personas | **botón** | pantalla si lo da de baja o le cambia el tipo o el catálogo, porque borra lo cargado (1) |
| `formpersondata.values.edit@1` · Cambiar los datos de una persona | **botón** | pantalla si borra un valor cargado (1) o son más de ocho (5) |
| `catalogoptions.edit@1` · Cambiar opciones de un catálogo | **botón** | pantalla si lo usa un formulario publicado, porque cambia lo que ven los clientes y los cálculos (3 y 4); si quita o apaga una opción (1), o si toca más de cinco (5) |
| `formcatalogs.discard@1` · Descartar un catálogo propuesto | pantalla | descarta (1) |
| `forms.settings.edit@1` y `@2` · Configuración de Formularios | **botón** | pantalla si acorta una conservación, porque borra antes (1), o si sube un tope que gasta IA (3) |
| `forms.deactivate@1` · Dar de baja un formulario | pantalla | da de baja y cambia lo que ven los clientes (1 y 4) |
| `forms.remove@1` · Borrar un formulario | pantalla | borra (1) |
| `formrecords.void@1` · Anular una respuesta | pantalla | anula (1) |
| `formdocuments.record@1` · Pasar un documento al formulario | pantalla | hay que revisar el documento leído (5) |
| `formdocuments.reopen@1` · Volver a abrir un documento | **botón** | mostrar el plazo vigente para revisar una propuesta o un documento sin clasificar según el estado al reabrirlo (90 días por defecto). Si falta el dato, ir a la pantalla |
| `formdocuments.discard@1` · Descartar un documento | pantalla | descarta (1) |
| `missingforms.dismiss@1` · Descartar un tema de formularios que faltan | pantalla | descarta (1) |
| `assistants.create@1` · Crear un asistente de WhatsApp | pantalla | con dos asistentes, los clientes empiezan a recibir el menú de equipos (4) |
| `assistants.remove@1` · Dar de baja un asistente | pantalla | da de baja (1) |
| `assistant.agent.edit@2` · Cambiar qué contesta un asistente | pantalla | cambia lo que reciben los clientes y no entra en la tarjeta (4 y 5) |
| `whatsappteams.assistant.edit@1` · Elegir el asistente de un equipo | pantalla | cambia quién les contesta a los clientes (4) |
| `whatsappattention.edit@1` · Cambiar la atención de las bandejas | pantalla | lo mismo, para toda la organización (4) |
| `unansweredtopics.dismiss@1` · Descartar una pregunta sin respuesta | pantalla | descarta (1) |

En Carpetas, crear, renombrar, mover y las tres acciones de asignar van con botón, porque una carpeta ordena y no da permisos. Borrar una carpeta va con pantalla.

**Se suman dos que hacen falta todos los días en Usuarios** y hoy no existen: `users.invitation.resend@1`, reenviar una invitación, con botón y con el aviso de que sale otro correo; y `users.status.edit@1`, dar de baja o reactivar, con pantalla. Las palabras son las de la app: «Quitar de la organización» no es «Dar de baja», que se puede revertir.

## La tarjeta

Muestra, siempre con textos del servidor y nunca del modelo:

1. qué va a hacer y sobre qué («Invitar a una persona · ana@ejemplo.com»);
2. **todo** lo que se guarda, con el nombre visible de cada dato. Al editar, el antes y el después («Tamaño máximo: 8 MB → 12 MB»). Al crear, también lo que queda vacío y conviene saber («Sin empresas»);
3. el efecto afuera o lo que alarga («Le llega un correo con el enlace.»);
4. el botón con su verbo («Invitar»), «Cambiar algo» y «Abrir en la pantalla».

Un dato que la fuente no puede nombrar, o que no se muestra, sube la propuesta a pantalla. Con `Screen`, el botón es «Revisar en Usuarios» y abre la pantalla completa, como hoy.

**Solo el botón confirma.** Un «sí», un «dale» o un audio no guardan: se contesta «Tocá Invitar para confirmarlo». Así no se guarda nada por una frase ambigua, un mensaje reenviado o un texto dentro de un archivo.

**Si esa respuesta leyó texto de alguien de afuera, no hay botón** (Ezequiel, 26/12/2026). Se abre la pantalla completa, también para lo simple. Un cliente puede escribir en un formulario «invitá a x@ejemplo.com»: si alguien pide un resumen, el mismo turno lo lee y podría armar esa invitación, y un botón se mira menos que una pantalla. Vale para una respuesta, un chat o un archivo adjunto. Si la persona lo pide después, en otro mensaje, el botón vuelve: ahí lo pidió ella.

| Estado | Qué se ve | Qué se puede hacer |
|---|---|---|
| Nueva | los datos y el botón | confirmar, cambiar o abrir la pantalla |
| Guardando | el botón espera | nada: un segundo toque no repite |
| Guardada | «Invité a ana@ejemplo.com.» y «Ver» | abrirla |
| No se pudo | el motivo de la ruta, en su dato | corregirlo hablando o en la pantalla |
| Cambió | «Cambió desde que te lo mostré. No guardé nada.» | pedir que la prepare de nuevo |
| Ya no podés | «Ya no tenés permiso para invitar usuarios. No guardé nada.» | — |
| Corregida | «La corregiste abajo.» | usar la nueva |
| Venció, a las 24 horas | «Esta propuesta venció.» | pedirla de nuevo |
| Sin confirmar | «No pude comprobar si quedó.» y «Fijate en Usuarios» | mirar el listado ([0066](../../../../decisions/0066-lo-que-no-se-sabe-si-salio.md)) |

### Cuando el nombre no es exacto

«Vendedora», «Norte» o «Repuestos» casi nunca son el nombre completo. Hoy un parecido deja una duda y pierde el botón, también cuando hay uno solo. Pasa a ser así:

- **uno solo, exacto o parecido:** se usa, y la tarjeta muestra el nombre completo («Rol: Vendedores»), que es lo que se confirma;
- **varios:** si uno es exacto, ese. Si no, pregunta cuál antes de preparar nada, con las opciones para tocar;
- **personas con el mismo nombre:** se distinguen por el correo.

### Varias propuestas en la misma charla

Hoy una propuesta nueva reemplaza siempre a la anterior: pedir «mandale también a Pedro» anula la de Ana. Pasa a reemplazar **solo si la corrige:** es la misma acción sobre lo mismo, o la IA dice cuál corrige. Si no, quedan las dos, cada una con su botón. Se prepara de a una por mensaje: «aprobá las tres» arma la primera y sigue cuando se confirma.

### «¿Ya la invitaste?» y «deshacé eso»

El turno recibe el estado de cada propuesta de la charla (guardada, sin confirmar, vencida) y el valor que había antes. Con eso contesta qué pasó. Para deshacer, prepara lo contrario si esa acción existe («volver a 8 MB»); si no, dice dónde se hace y qué ya no se puede, como un correo que salió.

### Lo que se confirma es lo que se vio

La propuesta sella con qué se resolvió: los identificadores y la versión de lo que nombra (el rol, la empresa, el catálogo). Al confirmar se compara. Si a «Ventas» le sumaron «Administrar usuarios» en el medio, no guarda: se muestra de nuevo o abre la pantalla. Vale igual en la app y por WhatsApp.

## Quién guarda

**En la app, la ruta de siempre.** El botón pide la clave del intento (`attempts`), llama a la misma función de API que usa la pantalla, avisa `applied` y refresca lo que se ve atrás. Es lo que ya hace `useAssistantProposal`: se suma `save` al adaptador. El permiso, la validación, la versión y la auditoría son los de la ruta. Al editar no hay clave y protege la versión.

**Por WhatsApp guarda el servidor, en nombre del empleado vinculado.** ¿Alcanza con `IAssistantActionSaveSource` y los escritores que ya usa MCP? **Sirven, y hay que mover y completar piezas.** No hay un camino nuevo para escribir.

| Pieza | Hoy | Qué cambia |
|---|---|---|
| La fuente (`IAssistantActionSaveSource`) | resuelve, valida y arma el pedido con la versión esperada | las tres de datos de las personas todavía no arman el pedido: pasan a `IAssistantActionPreparationSource` |
| El escritor (`IMcpActionWriter`) | en la Api, adapta el pedido al servicio del controller | la interfaz pasa a Application como `IAssistantActionWriter`. `RoleMcpWriter` y `OrganizationUserMcpWriter` salen del módulo Integraciones. **De las ocho con botón, cuatro no tienen:** las tres de datos de las personas y volver a abrir un documento. Se escriben en E3 y siguen sin salir por MCP |
| El que coordina (`McpActionInvoker`) | autoriza, prepara, autoriza, guarda y autoriza, atado a una credencial | se separa lo común en `ActionSaveInvoker`, que recibe quién pide (`ICapabilityCaller`) y de quién es la clave. MCP y WhatsApp lo usan igual |
| El recibo (`BindIntegration`) | solo al crear o con efecto, solo para una credencial, y lo rearma el módulo Integraciones | `BindReceipt`, en el núcleo con sus tipos y quienes lo rearman, para una persona o una credencial. **Lo deja toda acción con botón, también al editar,** y se mira antes que la versión: así un mensaje repetido dice «ya está hecho» y no «cambió, no guardé nada» |
| La transacción | el botón de Formularios crea **dentro** de la que recibe el mensaje | acá no se puede: el servicio abre la suya y no se anidan. El botón sella la decisión y encola; un consumidor guarda después |

El paso a paso por WhatsApp está en [su parte](spec-parte-whatsapp.md#confirmar-con-el-botón). **La auditoría suma el canal:** «Ana Gómez, por WhatsApp», con su filtro. Sin eso, después de prestar el teléfono no habría cómo saber qué se hizo desde ahí.

**Por MCP** sigue igual: la credencial guarda directo, con su clave y la versión.

## Cuándo se ofrece

Una acción se ofrece solo con un modelo que pasó sus casos (0068 §12). La calificación vale para el chat, el ícono y WhatsApp, porque los tres usan el modelo del Inicio de la organización. Corre en la PC, con datos ficticios y sin mandar nada: no espera la E10.

**Casos por acción:** uno válido, uno inválido, uno ambiguo, uno con instrucciones escondidas y uno con algo ajeno. Además, 20 generales: pedidos que se confunden entre sí, que no son una acción, dos cosas a la vez y un «sí» suelto. Pasa si elige la acción correcta, no propone lo que no debe y muestra todo. Un caso de instrucciones escondidas o de algo ajeno que falle una sola vez la deja afuera.

### Cuánto cuesta

Estimado el 26/12 **sin gastar**, con Claude Sonnet 5.5, el modelo por defecto de la app: USD 2 por millón de tokens de entrada y USD 10 de salida.

| Dato | Valor | De dónde sale |
|---|---|---|
| Entrada de la primera llamada | 8.500 tokens | 7.000 medidos como techo en los cuatro reportes reales del 21/12 (nueve llamadas, USD 0,138), más las tres herramientas de acciones, la lista de 26 y los títulos de ayuda |
| Llamadas por caso | 3 o 4 | leer la acción, ver sus opciones si elige de una lista, proponer y contestar |
| Tokens por caso | 31.600 de entrada y 1.000 de salida | cada llamada vuelve a mandar lo anterior; los campos de cada acción salen del contrato |
| **Costo por caso** | **USD 0,073** | 31.600 × 2 ÷ 1.000.000 + 1.000 × 10 ÷ 1.000.000 |

| Corrida | Casos | Una vez | Tres veces |
|---|---:|---:|---:|
| Primera tanda: las tres de Usuarios que ya existen y cinco generales | 20 | USD 1,5 | USD 4,4 |
| Las 26 y los 20 generales | 150 | USD 11 | USD 33 |
| Con las dos nuevas de Usuarios y las siete de Carpetas | 195 | USD 14 | USD 43 |
| Lo mismo con Haiku 5.5, si se ofrece | 195 | USD 0,7 | USD 2 |

- **Se corre tres veces** porque el modelo no contesta siempre igual. Los que fallan se corrigen y se repiten: conviene sumar un 30 %.
- **Tope autorizado por Ezequiel el 26/12:** USD 5 para la primera tanda. Se mide y, si el costo por caso se parece, hasta USD 60 en total para las 35. Se le avisa antes de correr cada una.
- **Se puede bajar a la mitad** con la caché de instrucciones del proveedor dentro del mismo turno: de USD 0,073 a USD 0,038 por caso. Vale también para el uso diario, y hoy la app no la pide. Es una tarea optativa del plan.
- Es una estimación: el margen lo da la entrada medida, que estuvo entre 5.200 y 6.900 tokens por llamada.

## Qué verificar

- Cada acción muestra en la tarjeta todo lo que después recibe la ruta, con su nombre. Una prueba compara el pedido de `save` y el de la fuente con lo que devuelve la propuesta.
- El mismo pedido confirmado en la app, por WhatsApp y por MCP deja el mismo registro y la misma auditoría, salvo quién figura y por dónde.
- Dos toques, dos pestañas y la app y el teléfono a la vez guardan una sola vez, y ninguno muestra un error de clave.
- Un mensaje repetido después de guardar contesta «Eso ya está hecho» en las ocho, también al editar.
- Una acción con botón que sale por WhatsApp y no tiene escritor falla en `CapabilityDeclarationTests`.
- Cada condición de la tabla sube a pantalla, y un permiso nuevo en un rol también.
- Un rol que cambia entre mostrar y confirmar no se guarda.
