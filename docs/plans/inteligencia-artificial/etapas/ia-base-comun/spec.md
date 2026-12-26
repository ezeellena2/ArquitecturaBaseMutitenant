# Base común de IA · Especificación

**Estado:** pendiente · diseño del 26/12/2026, sin programar. [Plan](plan.md) · clave `ia-base-comun`.

Lo que se hace una sola vez para que cualquier desarrollo ande igual desde la pantalla, el Asistente, WhatsApp y MCP.

| Parte | Qué contiene |
|---|---|
| Esta página | el ícono en cada pantalla, «Qué podés pedirme», «Conectar por MCP», Plataforma, el control automático, datos y pasos |
| [Cómo declara un área lo suyo](spec-parte-declaracion.md) | el contrato que usan los demás desarrollos |
| [Hacer con un botón](spec-parte-acciones.md) | qué se confirma en el chat y qué en la pantalla, las acciones de hoy clasificadas y cuánto cuesta probarlas |
| [WhatsApp del empleado](spec-parte-whatsapp.md) | quién puede preguntar, quién paga, el aviso, la empresa, qué se ve en Internos y el botón |
| [Canales](spec-parte-canales.md) | la matriz por operación, qué se contesta cuando no se puede y las diez preguntas |

## Qué leer ✓

1. **Decisiones:** [0068](../../../../decisions/0068-acciones-del-asistente.md) con su enmienda del 26/12, [0074](../../../../decisions/0074-ia-integral-reportes-y-mcp.md), [0064](../../../../decisions/0064-reglas-de-toda-la-ia.md), [0070](../../../../decisions/0070-motor-que-contesta-whatsapp.md) y [0060](../../../../decisions/0060-dos-versiones-conviven.md).
2. **Fichas:** [Asistente](../../../../features/asistente.md) y sus cinco partes, [reportes](../../../../features/reportes.md), [MCP](../../../../features/mcp.md), [WhatsApp](../../../../features/whatsapp-atencion.md) y [segundo factor](../../../../features/plataforma-segundo-factor.md).
3. **Reglas:** [capas](../../../../rules/capas-y-flujo.md), [permisos](../../../../rules/permisos.md), [multitenancy](../../../../rules/multitenancy.md), [datos personales](../../../../rules/datos-personales.md), [trabajos de fondo](../../../../rules/trabajos-de-fondo.md) e [idempotencia](../../../../rules/idempotencia.md).
4. **Código para copiar:** `CapabilityInvoker`, `FormReadSource`, `McpActionInvoker`, `AssistantChannelAuthoringRequester`, `WhatsAppAuthoringButtonWriter`, `AssistantActionTools` y, en el front, `useAssistantProposal`, `AssistantThread` y `PrivateLayoutFrame`.

## Qué se construye

**Decidido por Ezequiel el 26/12:**

- Todo desarrollo funciona desde la pantalla, el Asistente, WhatsApp y MCP.
- Un ícono de IA donde esté parado: explica, contesta y hace.
- Lo simple se confirma con un botón en el chat, también por WhatsApp. Lo delicado abre la pantalla completa. La IA nunca guarda sola.
- Una pantalla con todo lo que se puede preguntar y hacer, y otra con la dirección para conectar por MCP y su lista.
- Un sistema externo con credencial guarda directo por MCP, como hoy.

**Qué falta hoy,** comprobado en el código del 26/12: no hay ícono; la lista de acciones calificadas está vacía, así que el chat no ofrece ninguna; un empleado no puede consultar datos por WhatsApp; Plataforma lee seis cosas y no tiene reportes ni propuestas; y sumar una lectura obliga a tocar hasta ocho archivos compartidos.

**Qué se toma de P1, P4 y P5 y qué les queda:**

| Etapa | Se hace acá | Le queda |
|---|---|---|
| [P1](../ia-p1-capacidades/spec.md) | catálogo sin archivos compartidos, referencia de pantalla con tipo e identificador, empresa por WhatsApp y calificación | filtros y filas elegidas como contexto, búsqueda entre cientos de herramientas, límites del motor y «Aplicaciones conectadas» en Mi cuenta |
| [P4](../ia-p4-gestiones/spec.md) | nada | identidad del cliente, sus trámites, gestiones guiadas y edición asistida de un borrador |
| [P5](../ia-p5-mcp/spec.md) | «Conectar por MCP» con la credencial que ya existe, y que lo personal nunca salga por ella | MCP personal con consentimiento, conexiones salientes y puente local |

## El ícono en cada pantalla

**Dónde está.** En la compu, en la barra de arriba, antes de la campana, con su nombre. En el teléfono, en la barra de la pantalla, a la derecha. Abre un panel: al costado desde 1280 px, encima del contenido por debajo de ese ancho y a pantalla completa en el teléfono. Al costado, el segundo menú se pliega y, por debajo de 1440, también el primero: las pantallas se acomodan por el ancho de la ventana y no por el que les queda, así que nunca reciben menos de 800 px. Al cerrar, los menús vuelven como estaban. La pantalla de atrás queda como estaba, con lo escrito y el desplazamiento. `Esc` y «Volver» lo cierran y el foco vuelve al ícono.

**Qué muestra al abrir.** «Estás en Roles · Vendedores», con una ✕ para quitar la referencia; hasta tres preguntas sugeridas de esa pantalla; «Qué podés pedirme»; y la caja de escribir, con audio donde ya hay. Abrirlo no gasta. Es la misma conversación del Inicio: se puede seguir allá.

**Qué viaja.** Con cada mensaje va `context`: la clave de la pantalla y, si es la ficha de algo, el tipo y el identificador. **Nunca** viajan el nombre, lo que se ve, lo escrito sin guardar, los filtros, el HTML ni una captura.

**Cómo lo relee el servidor.** Al empezar el turno:

1. Busca la pantalla en el catálogo. Tiene que ser del acceso de quien pregunta, con su permiso y su módulo prendido.
2. Si hay registro, corre la lectura que esa pantalla declaró, con `CapabilityInvoker`, en solo lectura y con los permisos de ese momento.
3. Le pasa al modelo el resultado, los títulos de ayuda de esa pantalla y los nombres de las áreas que esa persona no puede usar, como dato y nunca como instrucción.

| Si… | Pasa |
|---|---|
| el registro no existe, es de otra organización o ya no tiene permiso | el turno sigue sin él y se contesta «Ya no puedo ver eso». No se dice cuál de las tres fue |
| la clave de la pantalla es de una versión más nueva o más vieja | se contesta sin referencia, y el mensaje no la muestra |
| el tipo no es el de la pantalla, o la pantalla es de otro acceso | 400 `Assistant.Context.Invalid` |
| la persona cambia de pantalla con el panel abierto | la conversación sigue, y el mensaje siguiente lleva la pantalla nueva |
| hay cambios sin guardar | contesta sobre lo guardado y lo aclara si le preguntan |

**De dónde salió la respuesta.** Debajo va hasta tres «Ver…» a las pantallas de las lecturas que se usaron. Los arma el servidor.

**En qué pantallas va.** En todas las privadas de Organización, Personal y Plataforma. **No va** en:

| Pantalla | Motivo |
|---|---|
| Ingreso, registro, invitación, recuperación, legales y página pública | no hay sesión, y el Asistente exige una cuenta |
| Aceptar términos y cuenta en baja | el Asistente pide los documentos aceptados y una cuenta activa |
| Inicio y la sección Asistente del teléfono | el chat ya está ahí. En el Inicio el ícono lleva a la caja |
| Páginas de error e impresión | no hay una pantalla de la que hablar |

En las pantallas con claves (credenciales, métodos de ingreso, configuración de la IA) va sin registro: explica, y ninguna lectura devuelve un secreto. Con un diálogo abierto, el ícono queda atrás.

**Fichas que ya se pueden releer:** rol, formulario y respuesta. Para que ande en las demás se suman lecturas por identificador: `org_user@1`, `org_company@1`, `platform_organization@1` y `platform_account@1`. Con las que le [faltan a MCP para guardar](#lo-que-le-falta-a-mcp-para-guardar) entran también catálogos, asistentes y equipos de WhatsApp. Donde falte la lectura, el ícono sabe la pantalla y no el registro. Difusiones, números y plantillas no tienen ninguna: van en una tarea propia, después del trabajo 12.

## «Qué podés pedirme»

Una pantalla con todo lo que se puede preguntar y hacer, agrupado por pantalla, con un ejemplo por renglón, por dónde anda (app, WhatsApp, MCP) y si se confirma con botón o en la pantalla. Tocar un ejemplo lo deja escrito en la caja, sin mandarlo. Tiene buscador.

- **Cada persona** ve lo que puede usar ahora, con sus permisos y los módulos prendidos.
- **Quien configura el Asistente** (`assistant.configure`) puede además ver todo lo de su organización, con el permiso que pide y lo que está apagado.
- **Plataforma** (`platform.assistant.read`) ve el catálogo completo de los tres accesos. Sale de lo declarado en el código: no entra a ninguna organización.

Se llega desde el panel, desde el Asistente del Inicio y desde Asistente › Catálogo en Plataforma. No llama a la IA.

## «Conectar por MCP»

En Configuración › Integraciones, con `integrations.manage`:

- **La dirección,** con «Copiar». La da el servidor (`IPublicOrigin`), terminada en `/mcp`.
- **Tres pasos:** crear la credencial, pegar la dirección y el secreto en el programa, y probar. Con el detalle para Claude, Codex y otros, del [manual](../../../../manual/organizacion/conectar-un-cliente-mcp.mdx).
- **Qué hace:** cada herramienta con su nombre, qué hace, si consulta o cambia, el permiso que pide y un ejemplo. Al elegir una credencial, marca cuáles ve esa hoy.

El secreto no aparece nunca ahí: se muestra una vez al crear o rotar, como ahora.

### Lo que le falta a MCP para guardar

De las 17 herramientas que guardan, **siete andan solas y diez no**: piden el identificador y la versión de lo que van a cambiar, y ninguna consulta de MCP los da. Hoy hay que copiarlos de la pantalla. Se suman siete lecturas, con el permiso de su pantalla y para todos los canales:

| Lectura | Le sirve a |
|---|---|
| `org_form_settings@1` | `forms.settings.edit` 1 y 2. El identificador es el de la organización: lo da ella |
| `org_form_catalog@1`, con sus opciones | `catalogoptions.edit` y `formcatalogs.discard` |
| `org_form_missing_topics@1` | `missingforms.dismiss` |
| `org_whatsapp_assistants@1` | `assistant.agent.edit` y `assistants.remove` |
| `org_whatsapp_teams@1` | `whatsappteams.assistant.edit` |
| `org_whatsapp_attention@1` | `whatsappattention.edit` |
| `org_whatsapp_unanswered_topics@1` | `unansweredtopics.dismiss` |

De paso, el Asistente contesta «¿qué preguntas quedaron sin respuesta?» o «¿cuánto puede pesar un archivo?».

## Plataforma

- **Consultas:** las seis de hoy, la ayuda y las que traiga cada panel. Mismo catálogo, con el permiso individual del operador.
- **Reportes:** el motor ya corre sin organización. Se suman las rutas, el reporte guardado y la zona horaria del operador en vez de UTC. El primero es `organizations@1`: «¿cuántas organizaciones se dieron de alta por mes?».
- **Cambios preparados:** la IA prepara y **siempre** abre la pantalla. El operador escribe el motivo, que llega vacío, y pone su segundo factor. El código nunca pasa por el chat. La primera es `tenants.approve@1`: «aprobá Grupo Río».
- **Nunca entra a una organización.** Contesta «Eso es de la organización: lo ve su gente» y ofrece la ficha.
- **Por WhatsApp y por MCP, los operadores no** en esta base. Es una decisión abierta: si es que sí, será solo para consultar ([Canales](spec-parte-canales.md#lo-que-queda-afuera-y-por-qué)).

## El control automático

Hoy se controla que cada escritura de Empresa tenga escritor de MCP o un motivo. Se suma:

1. **No compila** una lectura, un reporte o una acción sin sus canales. Una acción, tampoco sin cómo se confirma.
2. **`CapabilityDeclarationTests`:** lo personal no declara MCP; una lectura pide al menos los permisos de las rutas que copia; los nombres llevan su prefijo; cada pantalla declarada tiene ayuda, y cada texto está en es y en.
3. **`CapabilityCoverageTests`, también lecturas y Plataforma:** cada ruta nueva está en el catálogo o en el archivo de exclusiones del área con su motivo. Lo que falta hoy queda en una lista de partida que solo baja.
4. **Una acción que edita o quita** tiene una lectura, por sus mismos canales, que devuelve el `id` y la `version` de lo que cambia.
5. **Una función inventada** en el proyecto de pruebas aparece en los canales que declara, desaparece al apagar su módulo y nunca exige tocar el motor. Con una personal, `tools/list` no la muestra y `tools/call` la rechaza.
6. **La batería de preguntas:** cada área carga las suyas y se hacen por los tres canales con el modelo simulado, y otra vez sin el permiso.
7. **En el front,** una ruta privada que no es de ninguna pantalla declarada falla, salvo la lista de arriba. Las páginas no se editan: la pantalla y el registro salen de la dirección.

## Pantallas ✓

Los tableros `IA-Ctx` ya tienen el aspecto del rediseño y se sumaron cuatro pares. **Ninguno está aprobado:** los aprueba Ezequiel antes de programar su parte. Las 26 capturas, en compu y celular, están en `docs/design/estudio/IA-Empresas/capturas/README.md` del front.

| Tablero | Qué muestra | Entrega |
|---|---|---|
| `IA-CtxRol` · `M-IA-CtxRol` | el panel sobre la ficha de un rol: pregunta, fuente, quitar la referencia, permiso retirado | E1 |
| `IA-CtxLista` · `M-IA-CtxLista` | el panel sobre un listado: cuenta todo, pregunta la empresa, falla, sin permiso | E1. Las filas elegidas quedan en P1 |
| `IA-CtxCosto` · `M-IA-CtxCosto` | el panel en una pantalla de consumo, y en Plataforma | E1 |
| `IA-CtxPersona` · `M-IA-CtxPersona` | el panel en el acceso personal | E1 |
| `IA-CtxCatalogo` · `M-IA-CtxCatalogo` | «Qué podés pedirme» | E1, nuevo |
| `IA-CtxConectar` · `M-IA-CtxConectar` | «Conectar por MCP» | E1, nuevo |
| `IA-CtxCanal` · `M-IA-CtxCanal` | el empleado en WhatsApp y lo que ve quien atiende Internos | E2 |
| `IA-CtxBoton` · `M-IA-CtxBoton` | la tarjeta con botón, lo guardado, lo vencido y lo que abre la pantalla | E3, nuevo |
| `IA-CtxOperador` · `M-IA-CtxOperador` | el operador: reporte y cambio con segundo factor | E4, nuevo |
| `IA-CtxBorrador`, `IA-CtxOrigen`, `IA-CtxDatos` y sus pares | solo el aspecto. Son de P4, P5 y P6 | fuera |

## Contrato ✓

Las rutas se repiten en los tres lados, como hoy. Todas exigen el uso del Asistente de su acceso.

| Método y ruta | Permiso además | Entra y sale |
|---|---|---|
| `POST …/conversations/{id}/messages` | — | suma `context` optativo: `{ screen, record: { type, id, parentId? }? }` |
| `GET …/conversations/{id}` | — | cada mensaje suma `context` y `sources`: `{ screen, label, path? }`. `path` va solo si todavía puede verla |
| `GET …/capabilities?all=` | `all=true`: `assistant.configure` o `platform.assistant.read` | grupos por pantalla con sus renglones, canales, confirmación, permiso y estado |
| `GET /api/platform/assistant/catalog` | `platform.assistant.read` | lo mismo, de los tres accesos |
| `GET /api/organization/integrations/tools?credentialId=` | `integrations.manage` | `{ address, tools: [{ name, title, description, kind, permission, example, visible? }] }` |
| `GET /api/platform/assistant/reports/{id}`, `POST …/export` | el del dataset | como en Organización |
| `GET /api/platform/assistant/proposals/{id}`, `POST …/attempts`, `POST …/applied` | el de la acción | como en Organización |

- El evento `tool` suma `label`, el texto en el idioma de quien pregunta. `labelKey` se sigue mandando un despliegue más.
- **Errores nuevos:** `Assistant.Context.Invalid` (400). Los demás son los de hoy.
- **Contratos generados:** `assistant-screens.json`, con las claves de pantalla, sus tipos y sus rutas. `assistant-actions.json` suma `confirmIn` y `channels`, y `screen` pasa a ser la clave declarada.
- Los listados de capacidades no se paginan: salen del código y son menos de 500. Si se pasan, la prueba falla y se pagina.
- **Cuotas:** una pregunta desde el ícono es una consulta más del cupo diario. Los catálogos no gastan IA.

## Datos ✓

| Cambio | Dónde | Entrega | Detalle |
|---|---|---|---|
| Columna `ContextJson`, nula | `tenant.AssistantMessages` y `platform.PlatformAssistantMessages` | E1 | en el mensaje de la persona, desde dónde preguntó: pantalla, registro o WhatsApp; en la respuesta, las pantallas de sus fuentes. Solo claves e identificadores, hasta 2 KiB. Se borra con el mensaje |
| Ninguna tabla ni columna | — | E2 y E3 | la respuesta por WhatsApp vive en la conversación privada de la persona ([detalle](spec-parte-whatsapp.md#datos-de-whatsapp)) |
| Tablas `PlatformAssistantProposals` y `PlatformAssistantReports` | `platform` | E4 | iguales a las de Organización, sin columna de organización. En el inventario van **centrales**, con las demás del chat de los operadores |

**Datos personales.** El modelo pasa a ver el correo y los roles de los miembros y qué registro cambió en la auditoría: lo mismo que esa persona ya ve en la pantalla y que MCP ya entrega. Sin eso no puede contestar «¿qué puede hacer Bruno?». No ve teléfonos, identificaciones ni lo que un cliente escribió en un formulario. El identificador de una ficha señala a una persona sin nombrarla. Las cuentas de lo que se releyó quedan como sujetos del mensaje, igual que hoy, así que una baja borra su nombre. La exportación propia dice desde qué pantalla se preguntó.

**Dos versiones conviviendo** ([0060](../../../../decisions/0060-dos-versiones-conviven.md)):

- Un turno con `context` va en la versión 6 del motor. Una copia vieja no lo toma y así no contesta ignorando la pantalla. Cuatro comparaciones exactas con la versión 5 (`AssistantHomeAuthoringPolicy`, `AssistantTurnWriter` y `TrySealAuthoringHandoff`) pasan a mirar lo sellado en el turno.
- `sources` va en una columna propia y no en `LinksJson`, porque una copia vieja leería una clave nueva como «Usuarios».
- El front viejo ignora `label`, `context` y `sources`.

**Volumen.** El ícono suma una lectura por mensaje y ninguna por pantalla: la barra usa lo que ya trae `/api/me`. El catálogo se arma una vez por proceso y se filtra con una sola lectura de permisos. No hay trabajos periódicos nuevos, ni Redis, ni tablas que crezcan solas.

## Pasos ✓

El detalle, con archivos y pruebas, está en el [plan](plan.md).

| Entrega | Qué queda andando | Depende de |
|---|---|---|
| **E1 · Preguntar desde cualquier pantalla** | primero (E1a) el ícono en los tres accesos y el catálogo sin archivos compartidos; después (E1b) «Qué podés pedirme», «Conectar por MCP» y el control automático | K1 y Carpetas en `main`; tableros aprobados |
| **E2 · Preguntar por WhatsApp** | un empleado vinculado consulta, pide un resumen y pregunta cómo se hace algo | E1 |
| **E3 · Hacer con un botón** | «invitá a Ana» en la app y por WhatsApp | E1; la parte de WhatsApp, también E2. Para prenderlo, la calificación con el modelo real |
| **E4 · Plataforma completa** | reportes y cambios preparados con segundo factor | E1 |

## Acciones del asistente ✓

La matriz por operación está en [Canales](spec-parte-canales.md#matriz-por-operación) y la clasificación de las acciones de hoy, en [Hacer con un botón](spec-parte-acciones.md#las-acciones-de-hoy).

## Amenazas y qué las frena

| Amenaza | Qué la frena |
|---|---|
| Mandar el identificador de otra organización como contexto | la lectura corre con RLS y con la organización de la sesión: responde como si no existiera |
| Un registro con instrucciones escondidas en su nombre | entra como dato, igual que cualquier lectura, y una propuesta la confirma la persona |
| Usar el contexto para saber si algo existe | la respuesta es la misma para inexistente, ajeno y sin permiso |
| Una lectura que pide menos permiso que su pantalla | `CapabilityDeclarationTests` compara con la ruta |
| Que «mis avisos» salga por una credencial | lo personal no declara MCP, y se prueba listar e invocar |
| Una función con el permiso quitado en el medio | se autoriza al listar, antes y después de ejecutar, y al entregar |
| Que el catálogo muestre más de lo debido | se filtra con los permisos de quien mira. `all` pide otro permiso y no trae datos |

## Qué verificar al arrancar ✓

| Qué | Qué asume esta spec |
|---|---|
| K1 y Carpetas en `main` | traen `AnyOfPermissions`, el parámetro de sí o no, `McpHelpTool`, cuatro lecturas y siete acciones. Lo personal y la ayuda se apoyan ahí |
| La barra del teléfono después de Carpetas | el lugar del ícono en `AppBar` y en `Topbar` |
| El cupo y los topes | siguen siendo por persona y organización, y por mes |
| Lo que dejaron los otros desarrollos | qué lecturas ya se escribieron con el [contrato](spec-parte-declaracion.md) |

## Decisiones tomadas

Técnicas, para no volver a preguntarlas:

- El contexto lleva tipo e identificador, y no filtros ni filas elegidas.
- El ícono y WhatsApp usan la conversación y el cupo del Inicio: no hay otro chat. Se descartó guardar la respuesta en el chat de Internos y esconderla: obligaba a taparla en la lista, la búsqueda, los avisos y el historial, y una copia vieja la mostraba.
- La búsqueda de ayuda pasa a ser por palabras, y el turno trae los títulos que la persona puede leer. Hoy busca el texto entero dentro del título, así que casi ninguna pregunta real lo encuentra.
- Las dos listas cerradas de pantallas (`AssistantActionScreen` y `AssistantRouteKey`) dejan de crecer.
- El motivo de un cambio de Plataforma lo escribe siempre el operador.

## Fuera de esta etapa

MCP personal, operadores por WhatsApp o MCP, datos propios de clientes, conexiones salientes, otros proveedores de IA, filtros y selección como contexto, y varias acciones encadenadas.

## Cómo se cierra ✓

Cada fila de esta tabla termina en verde o con su exclusión escrita.

| Desde | Preguntar | Pedir que haga algo |
|---|---|---|
| Asistente en Inicio | ya anda; suma fuentes y ayuda por palabras | E3, con las acciones calificadas |
| Ícono en cada pantalla | E1 | E3 |
| WhatsApp de empleados | E2 | E3 |
| WhatsApp de clientes | sin cambios: contesta lo público | sin cambios: el número no prueba quién es (P4) |
| MCP externo | sin cambios; lo personal queda afuera | E1: las diez que hoy piden un dato que no se ve. Guarda directo, como ahora |
| Operador de Plataforma | E1 consultas, E4 reportes | E4, con pantalla y segundo factor |

Pruebas propias: las [diez preguntas](spec-parte-canales.md#diez-preguntas) en los tres canales y sin el permiso; dos organizaciones y dos empresas; permiso quitado entre preguntar y contestar; módulo apagado; Asistente retirado, sin ícono ni errores; dos copias con versiones distintas; y cero consultas periódicas nuevas. Al cerrar cada entrega se actualizan las fichas de Asistente, MCP y WhatsApp, la [guía de lecturas](../../../../guides/agregar-una-herramienta-al-asistente.md) y la de acciones, el manual con su «Para probar» y las guías para quitar el Asistente y WhatsApp.

## Requisitos previos

K1 y Carpetas en `main`, y los tableros de cada entrega aprobados. No espera la E10, P0 a P7 ni K0-OAuth-MCP. Meta y la nube se vuelven a probar en destino.
