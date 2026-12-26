# Base común de IA · Hacer con un botón

**Estado:** pendiente · parte de la [spec](spec.md).

**Decidido por Ezequiel el 26/12:** lo simple se confirma con un botón en el mismo chat, también por WhatsApp. Lo delicado (quitar a alguien, borrar, cambiar permisos, pagar) abre la pantalla ya completa. La IA nunca guarda sin esa confirmación.

La regla que aplica cada área está en [¿Botón o pantalla?](spec-parte-declaracion.md#una-acción-botón-o-pantalla). Acá está aplicada a lo que ya existe, cómo se ve y cómo se guarda.

## Las acciones de hoy

Son 26 en `main` ([contrato](../../../../contracts/assistant-actions.json)). El número es el motivo de la regla.

| Acción | Se confirma con | Motivo o condición |
|---|---|---|
| `users.invite@1` · Invitar a una persona | **botón** | sube a pantalla si algún rol propuesto administra personas, roles, empresas, integraciones, la configuración o la IA (2) |
| `users.edit@1` · Cambiar los roles de una persona | pantalla | cambia permisos (2) |
| `users.remove@1` · Quitar a una persona | pantalla | quita (1) |
| `roles.create@1` · Crear un rol | pantalla | da permisos (2) |
| `roles.edit@1` · Editar un rol | pantalla | cambia permisos (2) |
| `roles.remove@1` · Quitar un rol | pantalla | quita (1) |
| `formpersondata.create@1` · Crear un dato de las personas | **botón** | |
| `formpersondata.edit@1` · Editar un dato de las personas | **botón** | sube a pantalla si lo da de baja (1) |
| `formpersondata.values.edit@1` · Cambiar los datos de una persona | **botón** | sube a pantalla si borra un valor cargado (1) o son más de ocho (5) |
| `catalogoptions.edit@1` · Cambiar opciones de un catálogo | **botón** | sube a pantalla si quita una opción (1) o toca más de cinco (5) |
| `formcatalogs.discard@1` · Descartar un catálogo propuesto | pantalla | descarta (1) |
| `forms.settings.edit@1` y `@2` · Configuración de Formularios | **botón** | sube a pantalla si acorta una conservación, porque borra antes (1) |
| `forms.deactivate@1` · Dar de baja un formulario | pantalla | da de baja y cambia lo que ven los clientes (1 y 4) |
| `forms.remove@1` · Borrar un formulario | pantalla | borra (1) |
| `formrecords.void@1` · Anular una respuesta | pantalla | anula (1) |
| `formdocuments.record@1` · Pasar un documento al formulario | pantalla | hay que revisar el documento leído (5) |
| `formdocuments.reopen@1` · Volver a abrir un documento | **botón** | |
| `formdocuments.discard@1` · Descartar un documento | pantalla | descarta (1) |
| `missingforms.dismiss@1` · Descartar un tema de formularios que faltan | pantalla | descarta (1) |
| `assistants.create@1` · Crear un asistente de WhatsApp | **botón** | nace sin equipo: ningún cliente lo ve |
| `assistants.remove@1` · Dar de baja un asistente | pantalla | da de baja (1) |
| `assistant.agent.edit@2` · Cambiar qué contesta un asistente | pantalla | cambia lo que reciben los clientes y no entra en la tarjeta (4 y 5) |
| `whatsappteams.assistant.edit@1` · Elegir el asistente de un equipo | pantalla | cambia quién les contesta a los clientes (4) |
| `whatsappattention.edit@1` · Cambiar la atención de las bandejas | pantalla | lo mismo, para toda la organización (4) |
| `unansweredtopics.dismiss@1` · Descartar una pregunta sin respuesta | pantalla | descarta (1) |

Quedan **nueve con botón y 17 con pantalla.** Carpetas suma siete: crear, renombrar, mover y las tres de asignar van con botón, porque una carpeta ordena y no da permisos. Borrar una carpeta va con pantalla.

**Cualquier propuesta con un dato dudoso** («Revisá») pierde el botón: en la app abre la pantalla y por WhatsApp pregunta cuál es.

## La tarjeta

Muestra, siempre con textos del servidor y nunca del modelo:

1. qué va a hacer y sobre qué («Invitar a una persona · ana@ejemplo.com»);
2. **todo** lo que se guarda. Al editar, el antes y el después («Tamaño máximo: 8 MB → 12 MB»). Al crear, también lo que queda vacío y conviene saber («Sin roles»);
3. el efecto afuera, si lo hay («Le llega un correo con el enlace.»);
4. el botón con su verbo («Invitar»), «Cambiar algo» y «Abrir en la pantalla».

Con `Screen`, el botón es «Revisar en Usuarios» y abre la pantalla completa, como hoy.

**Solo el botón confirma.** Un «sí», un «dale» o un audio no guardan: se contesta «Tocá Invitar para confirmarlo». Así no se guarda nada por una frase ambigua, un mensaje reenviado o un texto dentro de un archivo.

| Estado | Qué se ve | Qué se puede hacer |
|---|---|---|
| Nueva | los datos y el botón | confirmar, cambiar o abrir la pantalla |
| Guardando | el botón espera | nada: un segundo toque no repite |
| Guardada | «Invité a ana@ejemplo.com.» y «Ver» | abrirla |
| No se pudo | el motivo de la ruta, en su dato | corregirlo hablando o en la pantalla |
| Cambió | «Cambió desde que te lo mostré. No guardé nada.» | pedirla de nuevo |
| Ya no podés | «Ya no tenés permiso para invitar personas. No guardé nada.» | — |
| Reemplazada | «Hay una más nueva abajo.» | usar la nueva |
| Venció, a las 24 horas | «Esta propuesta venció.» | pedirla de nuevo |
| Sin confirmar | «No pude comprobar si quedó.» y «Fijate en Usuarios» | mirar el listado ([0066](../../../../decisions/0066-lo-que-no-se-sabe-si-salio.md)) |

## Quién guarda

**En la app, la ruta de siempre.** El botón pide la clave del intento (`attempts`), llama a la misma función de API que usa la pantalla, avisa `applied` y refresca lo que se ve atrás. Es lo que ya hace `useAssistantProposal`: solo se suma `save` al adaptador. El permiso, la validación, la versión y la auditoría son los de la ruta, a nombre de la persona.

**Por WhatsApp guarda el servidor, en nombre del empleado vinculado.** ¿Alcanza con `IAssistantActionSaveSource` y los escritores que ya usa MCP? **Sí para decidir y guardar, y hay que mover tres piezas.** No hay un camino nuevo para escribir.

| Pieza | Hoy | Qué cambia |
|---|---|---|
| La fuente (`IAssistantActionSaveSource`) | resuelve, valida y arma el pedido con la versión esperada | nada |
| El escritor (`IMcpActionWriter`) | en la Api, adapta el pedido al servicio del controller | la interfaz pasa a Application como `IAssistantActionWriter`. `RoleMcpWriter` y `OrganizationUserMcpWriter` salen del módulo Integraciones, para que quitarlo no deje a WhatsApp sin invitar. **De las nueve con botón, cuatro no tienen:** las tres de datos de las personas y volver a abrir un documento. Se escriben en E3 y siguen sin salir por MCP |
| El que coordina (`McpActionInvoker`) | autoriza, prepara, autoriza, guarda y autoriza, atado a una credencial | se separa lo común en `ActionSaveInvoker`, que recibe quién pide (`ICapabilityCaller`) y de quién es la clave. MCP y WhatsApp lo usan igual |
| El recibo (`BindIntegration`) | solo lo deja si guarda una credencial | pasa a `BindReceipt`: también si guarda el servidor por una persona |
| La transacción | el botón de Formularios crea **dentro** de la transacción que recibe el mensaje | acá no se puede: el servicio abre la suya y no se anidan. El botón sella la decisión y encola; un consumidor guarda después |

El paso a paso por WhatsApp está en [su parte](spec-parte-whatsapp.md#confirmar-con-el-botón).

**Por MCP** sigue igual: la credencial guarda directo, con su versión y su clave.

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
| Primera tanda: las tres de Usuarios y cinco generales | 20 | USD 1,5 | USD 4,6 |
| Las 26 y los 20 generales | 150 | USD 11 | USD 33 |
| Con las siete de Carpetas | 185 | USD 14 | USD 41 |
| Lo mismo con Haiku 5.5, si se ofrece | 185 | USD 0,7 | USD 2 |

- **Se corre tres veces** porque el modelo no contesta siempre igual. Los que fallan se corrigen y se repiten: conviene sumar un 30 %.
- **Tope propuesto:** USD 5 para la primera tanda. Se mide y, si el costo por caso se parece, USD 50 para todas.
- **Se puede bajar a la mitad** con la caché de instrucciones del proveedor dentro del mismo turno: de USD 0,073 a USD 0,038 por caso. Vale también para el uso diario, y hoy la app no la pide. Es una tarea optativa del plan.
- Es una estimación: el margen lo da la entrada medida, que estuvo entre 5.200 y 6.900 tokens por llamada.

## Qué verificar

- Cada acción muestra en la tarjeta todo lo que después recibe la ruta. Una prueba compara el pedido de `save` y el de la fuente con lo que devuelve la propuesta.
- El mismo pedido confirmado en la app, por WhatsApp y por MCP deja el mismo registro y la misma auditoría, salvo quién figura.
- Dos toques, dos pestañas y la app y el teléfono a la vez guardan una sola vez.
- Una acción con botón que sale por WhatsApp y no tiene escritor falla en `CapabilityDeclarationTests`.
- Las nueve con botón que suben a pantalla lo hacen en cada condición de la tabla.
