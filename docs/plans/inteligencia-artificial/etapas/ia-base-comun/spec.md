# Base común de IA · Especificación

**Estado:** pendiente · diseño del 26/12/2026, sin programar. [Plan](plan.md) · clave `ia-base-comun`.

Lo que se hace una sola vez para que cualquier desarrollo ande igual desde la pantalla, el Asistente, WhatsApp y MCP.

| Parte | Qué contiene |
|---|---|
| Esta página | el ícono en cada pantalla, Plataforma, el control automático, datos, pasos y el cuadro de qué funciona hoy |
| [Cómo declara un área lo suyo](spec-parte-declaracion.md) | el contrato que usan los demás desarrollos |
| [Ver el catálogo y el MCP](spec-parte-catalogo.md) | las dos pantallas que pidió Ezequiel y lo que le falta a MCP para guardar |
| [Hacer con un botón](spec-parte-acciones.md) | qué se confirma en el chat y qué en la pantalla, las acciones de hoy clasificadas y cuánto cuesta probarlas |
| [WhatsApp del empleado](spec-parte-whatsapp.md) | quién puede preguntar, cómo se permite, quién paga, la empresa, qué se ve en Internos y el botón |
| [Operadores fuera de la web](spec-parte-operadores.md) | cómo pregunta un operador por WhatsApp o desde su propio Claude |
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
- **Ver el catálogo:** una pantalla con todo lo que se le puede preguntar y pedir a la IA, por área: explicar, consultar, reportar y hacer, con un ejemplo de cada cosa y por dónde anda. Cada persona ve lo suyo. El operador ve todo, también lo apagado y por qué. Sale del catálogo real, nunca de una lista escrita a mano.
- **Ver el MCP:** la dirección para copiar, la configuración lista para pegar, qué herramientas tiene cada integración según sus roles y una prueba de conexión.
- Un sistema externo con credencial guarda directo por MCP, como hoy.
- Un operador de Plataforma pregunta por WhatsApp y desde su propio Claude, solo para consultar. Lo contestó en el chat de Paneles.

**Qué falta hoy,** comprobado en el código del 26/12: no hay ícono; la lista de acciones calificadas está vacía, así que el chat no ofrece ninguna; un empleado no puede consultar datos por WhatsApp; ninguno de los 32 artículos de ayuda dice los pasos; Plataforma lee seis cosas y no tiene reportes ni propuestas; y sumar una lectura obliga a tocar hasta ocho archivos compartidos.

**Qué se toma de P1, P4 y P5 y qué les queda:**

| Etapa | Se hace acá | Le queda |
|---|---|---|
| [P1](../ia-p1-capacidades/spec.md) | catálogo sin archivos compartidos, referencia de pantalla con tipo e identificador, empresa por WhatsApp y calificación | filtros y filas elegidas como contexto, búsqueda entre cientos de herramientas, límites del motor y «Aplicaciones conectadas» en Mi cuenta |
| [P4](../ia-p4-gestiones/spec.md) | nada | identidad del cliente, sus trámites, gestiones guiadas y edición asistida de un borrador |
| [P5](../ia-p5-mcp/spec.md) | «Conectar por MCP» con la credencial que ya existe, que lo personal nunca salga por ella y la credencial de consulta de un operador | MCP personal de los empleados con consentimiento, conexiones salientes y puente local |

## El ícono en cada pantalla

**Dónde está.** En la compu, en la barra de arriba, antes de la campana, con su nombre. En el teléfono, en la barra de la pantalla, a la derecha. Abre un panel: al costado desde 1280 px, encima del contenido por debajo de ese ancho y a pantalla completa en el teléfono. Al costado, el segundo menú se pliega y, por debajo de 1440, también el primero: las pantallas se acomodan por el ancho de la ventana y no por el que les queda, así que nunca reciben menos de 800 px. Al cerrar, los menús vuelven como estaban. La pantalla de atrás queda como estaba, con lo escrito y el desplazamiento. `Esc` y «Volver» lo cierran y el foco vuelve al ícono.

**Qué muestra al abrir.** «Estás en Roles · Vendedores», con una ✕ para quitar la referencia; hasta tres preguntas sugeridas de esa pantalla; «Qué podés pedirme»; y la caja de escribir, con audio donde ya hay. Abrirlo no gasta. Es la misma conversación del Inicio: se puede seguir allá.

**Qué viaja.** Con cada mensaje va `context`: la clave de la pantalla y, si es la ficha de algo, el tipo y el identificador. Suma dos avisos de sí o no, hay un filtro puesto y hay cambios sin guardar, que salen de piezas compartidas (`useFilters` y `unsavedWork`) y no de cada página. Con ellos aclara «Conté todos, sin tu filtro» o «Es lo guardado, sin lo que estás cambiando». **Nunca** viajan el nombre, lo que se ve, lo escrito, cuál es el filtro, el HTML ni una captura.

**Cómo lo relee el servidor.** Al empezar el turno:

1. Busca la pantalla en el catálogo. Tiene que ser del acceso de quien pregunta, con su permiso y su módulo prendido.
2. Si hay registro, corre la lectura que esa pantalla declaró, por el mismo camino que una herramienta: con los permisos de ese momento, en solo lectura y dejando anotadas las personas que nombra.
3. Le pasa al modelo el resultado y los títulos de ayuda de esa pantalla, como dato y nunca como instrucción.

| Si… | Pasa |
|---|---|
| el registro no existe, es de otra organización o ya no tiene permiso | el turno sigue sin él y se contesta «Ya no puedo ver eso». No se dice cuál de las tres fue |
| la pantalla no existe en esta versión, o es de otro acceso | se contesta sin referencia, y el mensaje no la muestra. No se dice cuál de las dos fue |
| el tipo no es el de la pantalla | 400 `Assistant.Context.Invalid` |
| la persona cambia de pantalla con el panel abierto | la conversación sigue, y el mensaje siguiente lleva la pantalla nueva |
| cambia de organización o de acceso, o cierra la sesión | el panel se cierra y no deja nada a la vista |

**De dónde salió la respuesta.** Debajo va hasta tres «Ver…» a las pantallas de las lecturas que se usaron. Los arma el servidor.

**En qué pantallas va.** En todas las privadas de Organización, Personal y Plataforma. **No va** en:

| Pantalla | Motivo |
|---|---|
| Ingreso, registro, invitación, recuperación, legales y página pública | no hay sesión, y el Asistente exige una cuenta |
| Aceptar términos y cuenta en baja | el Asistente pide los documentos aceptados y una cuenta activa |
| Inicio y la sección Asistente del teléfono | el chat ya está ahí. En el Inicio el ícono lleva a la caja |
| Páginas de error e impresión | no hay una pantalla de la que hablar |

En las pantallas con claves (credenciales, métodos de ingreso, configuración de la IA) va sin registro: explica, y ninguna lectura devuelve un secreto. Con un diálogo abierto, el ícono queda atrás.

**Fichas que ya se pueden releer:** rol, formulario y respuesta. Para que ande en las demás se suman lecturas por identificador: `org_user@1`, `org_company@1`, `platform_organization@1` y `platform_account@1`. Con las que le [faltan a MCP para guardar](spec-parte-catalogo.md#lo-que-le-falta-a-mcp-para-guardar) entran también catálogos, asistentes y equipos de WhatsApp. Donde falte la lectura, el ícono sabe la pantalla y no el registro. Difusiones, números, plantillas y plazos de conservación no tienen ninguna: van en una tarea propia, después del trabajo 12. Con ella una organización puede preguntar «¿por qué no salió mi difusión?» y «¿cuándo se borran mis chats?».

## Ver el catálogo y el MCP

Dos pantallas, con su detalle en [su parte](spec-parte-catalogo.md):

- **«Qué podés pedirme»:** todo lo que se le puede preguntar y pedir a la IA, por área, con un ejemplo y por dónde anda. Cada persona ve lo suyo; el operador, todo, con lo apagado y por qué.
- **«Conectar por MCP»:** la dirección, la configuración lista para pegar, qué herramientas ve cada credencial y una prueba de conexión.

Y las ocho consultas que faltan para que las [17 herramientas que guardan](spec-parte-catalogo.md#lo-que-le-falta-a-mcp-para-guardar) anden solas: hoy andan siete.

## Plataforma

- **Consultas:** las seis de hoy, la ayuda y las que traiga cada panel. Mismo catálogo, con el permiso individual del operador.
- **Reportes:** el motor ya corre sin organización. Se suman las rutas, el reporte guardado y la zona horaria del operador en vez de UTC. El primero es `organizations@1`: «¿cuántas organizaciones se dieron de alta por mes?».
- **Cambios preparados:** la IA prepara y **siempre** abre la pantalla. El operador escribe el motivo, que llega vacío, y pone su segundo factor. El código nunca pasa por el chat. La primera es `tenants.approve@1`: «aprobá Gamma S.A.».
- **Nunca entra a una organización.** Contesta «Eso es de la organización: lo ve su gente» y ofrece la ficha.
- **Por WhatsApp y desde su propio Claude,** el operador solo consulta, después de permitirlo con su segundo factor. Es la [última entrega](spec-parte-operadores.md).

## El control automático

Hoy se controla que cada escritura de Empresa tenga escritor de MCP o un motivo. Se suma:

1. **No compila** una lectura, un reporte o una acción sin sus canales. Una acción, tampoco sin cómo se confirma.
2. **`CapabilityDeclarationTests`:** lo personal no declara MCP; una lectura pide al menos los permisos de las rutas que copia; una con permiso de empresa filtra por empresa; los nombres llevan su prefijo; el registro de una pantalla se relee con su solo identificador; cada pantalla tiene ayuda con pasos, y cada texto está en es y en.
3. **`CapabilityCoverageTests`, también lecturas y Plataforma:** cada ruta nueva está en el catálogo o en el archivo de exclusiones del área con su motivo. Lo que falta hoy queda en una lista de partida que solo baja.
4. **Una acción que edita o quita** tiene una lectura, por sus mismos canales, que devuelve el `id` y la `version` de lo que cambia.
5. **Una función inventada** en el proyecto de pruebas aparece en los canales que declara, desaparece al apagar su módulo y nunca exige tocar el motor. Con una personal, `tools/list` no la muestra y `tools/call` la rechaza.
6. **La batería de preguntas:** cada área carga las suyas y se hacen por los tres canales con el modelo simulado, y otra vez sin el permiso.
7. **En el front,** una ruta privada que no es de ninguna pantalla declarada falla, salvo la lista de arriba. Las páginas no se editan: la pantalla y el registro salen de la dirección.

## Pantallas ✓

Los tableros `IA-Ctx` ya tienen el aspecto del rediseño y se sumaron cuatro pares. **Ninguno está aprobado:** los aprueba Ezequiel antes de programar su parte. Las 42 capturas, en compu y celular, están en `docs/design/estudio/IA-Empresas/capturas/README.md` del front.

| Tablero | Qué muestra | Entrega |
|---|---|---|
| `IA-CtxRol` · `M-IA-CtxRol` | el panel sobre la ficha de un rol: pregunta, fuente, quitar la referencia, permiso retirado | E1 |
| `IA-CtxLista` · `M-IA-CtxLista` | el panel sobre un listado: cuenta todo aunque haya un filtro, pregunta la empresa, falla, sin permiso, lo que todavía no hace | E1. Las filas elegidas quedan en P1 |
| `IA-CtxCosto` · `M-IA-CtxCosto` | el panel en una pantalla de consumo, y en Plataforma | E1 |
| `IA-CtxPersona` · `M-IA-CtxPersona` | el panel en el acceso personal | E1 |
| `IA-CtxCatalogo` · `M-IA-CtxCatalogo` | «Qué podés pedirme»: lo mío, toda la organización y el operador con lo apagado | E1, nuevo |
| `IA-CtxConectar` · `M-IA-CtxConectar` | «Conectar por MCP»: dirección, configuración, lista por credencial, prueba y el aviso si conviene separarla | E1, nuevo |
| `IA-CtxCanal` · `M-IA-CtxCanal` | el empleado en WhatsApp y lo que ve quien atiende Internos; permitirlo desde la app, prenderlo en la organización y cortárselo a alguien | E2 |
| `IA-CtxBoton` · `M-IA-CtxBoton` | la tarjeta con botón, dos a la vez, lo guardado, deshacer, lo vencido y lo que abre la pantalla | E3, nuevo |
| `IA-CtxOperador` · `M-IA-CtxOperador` | el operador: reporte y cambio con segundo factor (E4), y preguntar fuera de la web (E5) | nuevo |
| `IA-CtxBorrador`, `IA-CtxOrigen`, `IA-CtxDatos` y sus pares | solo el aspecto. Son de P4, P5 y P6 | fuera |

## Contrato ✓

Las rutas se repiten en los tres lados, como hoy. Todas exigen el uso del Asistente de su acceso.

| Método y ruta | Permiso además | Entra y sale |
|---|---|---|
| `POST …/conversations/{id}/messages` | — | suma `context` optativo: `{ screen, record: { type, id, parentId? }?, filtered?, unsaved? }` |
| `GET …/assistant` | — | suma `context`: si se puede mandar. En `false`, el panel anda sin la referencia |
| `GET …/conversations/{id}` | — | cada mensaje suma `context`, `sources`: `{ screen, label, path? }`, y `choices`: `{ id, label }`, para tocar. `path` va solo si todavía puede verla |
| `GET …/capabilities?all=` | `all=true`: `assistant.configure` | por área: `{ kind: explain\|read\|report\|action, example, description, confirmIn?, permission?, channels: [{ channel, on, reason? }] }` |
| `GET /api/platform/assistant/catalog` | `platform.assistant.read` | lo mismo, de los tres accesos, con lo apagado |
| `GET /api/organization/integrations/tools?credentialId=` | `integrations.manage` | `{ address, lastUsedAtUtc?, tools: [{ name, title, description, saves, permission, example, visible? }] }` |
| `PUT /api/me/whatsapp/conversations/{id}/assistant` | la propia persona | `{ allowed, noticeVersion? }`. Permite o corta (E2) |
| `DELETE /api/organization/whatsapp/members/{memberId}/assistant` | `users.manage` | se lo corta a otra persona (E2) |
| `GET` y `PUT /api/organization/assistant/settings` | `assistant.configure` | suma `employeeWhatsAppEnabled` (E2) |
| `GET /api/platform/assistant/reports/{id}`, `POST …/export` | el del dataset | como en Organización |
| `GET /api/platform/assistant/proposals/{id}`, `POST …/attempts`, `POST …/applied` | el de la acción | como en Organización |
| `GET` y `POST /api/platform/assistant/channels`, `PUT` y `DELETE …/{id}` | la propia persona, con segundo factor reciente para escribir; cortar el de otra, `platform.operators.manage` | permitir, renovar y cortar WhatsApp o una credencial (E5) |

- La auditoría suma `channel` a cada fila y a sus filtros (E3).
- El evento `tool` suma `label`, el texto en el idioma de quien pregunta. `labelKey` se sigue mandando un despliegue más.
- **La prueba de conexión no suma rutas:** la pantalla llama a `/mcp` con el secreto que tiene a la vista.
- **Errores nuevos:** `Assistant.Context.Invalid` (400). Los demás son los de hoy.
- **Contratos generados:** `assistant-screens.json`, con las claves de pantalla, sus tipos y sus rutas. `assistant-actions.json` suma `confirmIn` y `channels`, y `screen` pasa a ser la clave declarada.
- Los listados de capacidades no se paginan: salen del código y son menos de 500. Si se pasan, la prueba falla y se pagina.
- **Cuotas:** una pregunta desde el ícono es una consulta más del cupo diario. Los catálogos no gastan IA.

## Datos ✓

| Cambio | Dónde | Entrega | Detalle |
|---|---|---|---|
| Columnas `ContextJson` y `SubjectMemberIds`, nulas | `tenant.AssistantMessages` y `platform.PlatformAssistantMessages` | E1a | la primera: en el mensaje de la persona, desde dónde preguntó (pantalla, registro o WhatsApp); en la respuesta, sus fuentes y qué consultas usó. Solo claves e identificadores, hasta 2 KiB. La segunda: las invitaciones nombradas, de quien todavía no tiene cuenta |
| `AssistantAllowedAtUtc` y `EmployeeWhatsAppEnabled` | `engagement.WhatsAppConversationLinks` y `tenant.AssistantOrganizationSettings` | E2 | nula y apagada para todo lo que ya existe |
| Columna `SealedJson`, nula | `tenant.AssistantProposals` | E3 | los identificadores, las versiones y si pide la pantalla |
| Columna `Channel`, nula | `tenant.AuditEntries` | E3 | por dónde se hizo el cambio. Nula es la web |
| Tablas `PlatformAssistantProposals` y `PlatformAssistantReports`; columna `OfferedActions` en `PlatformAssistantTurns` | `platform` | E4 | iguales a las de Organización, sin columna de organización |
| Tabla `PlatformOperatorChannels` | `platform` | E5 | qué permitió cada operador y hasta cuándo |

Las tablas nuevas van **centrales** en el inventario, con las demás de los operadores. Cada mensaje de cola nuevo suma su ruta en `messaging.route_message`, con su migración: dos en E2 y uno en E3.

**Datos personales.** El modelo pasa a ver el correo y los roles de los miembros y qué registro cambió en la auditoría: lo mismo que esa persona ya ve en la pantalla y que MCP ya entrega. Sin eso no puede contestar «¿qué puede hacer Bruno?». No ve teléfonos, identificaciones ni lo que un cliente escribió en un formulario. El identificador de una ficha señala a una persona sin nombrarla. Las personas de lo que se releyó quedan anotadas en el mensaje, con los textos con que se las nombró, así que una baja borra su nombre. Vale también para una invitación sin cuenta. La exportación propia dice desde qué pantalla se preguntó.

**Dos versiones conviviendo** ([0060](../../../../decisions/0060-dos-versiones-conviven.md)):

- **Un turno con `context` va en la versión 6 del motor,** para que una copia vieja no conteste ignorando la pantalla. Pero la copia vieja consume el aviso de la cola, no lo corre y nadie lo encola de nuevo: el turno vencería. Por eso `Assistant:Context:WritesEnabled` se prende un despliegue después, como `HomeHandoffWritesEnabled`. Hasta entonces el estado del chat dice `context: false`. Las comparaciones exactas con la versión 5 (`AssistantHomeAuthoringPolicy`, `AssistantTurnWriter` y `TrySealAuthoringHandoff`) pasan a mirar lo sellado en el turno.
- `sources` va en una columna propia y no en `LinksJson`, porque una copia vieja leería una clave nueva como «Usuarios».
- El front viejo ignora `label`, `context`, `sources` y `choices`. WhatsApp tiene [su interruptor](spec-parte-whatsapp.md#datos-de-whatsapp).

**Volumen.** El ícono suma una lectura por mensaje y ninguna por pantalla: la barra usa lo que ya trae `/api/me`. Lo que se precarga agrega entre 600 y 1.500 tokens por llamada: menos de un centavo de dólar por pregunta. El catálogo se arma una vez por proceso y se filtra con una sola lectura de permisos. No hay trabajos periódicos nuevos, ni Redis, ni tablas que crezcan solas.

## Pasos ✓

El detalle, con archivos y pruebas, está en el [plan](plan.md).

| Entrega | Qué queda andando | Depende de |
|---|---|---|
| **E1 · Preguntar desde cualquier pantalla** | primero (E1a) el ícono en los tres accesos y el catálogo sin archivos compartidos; después (E1b) la ayuda con pasos, «Qué podés pedirme», «Conectar por MCP» y el control automático | K1 y Carpetas en `main`; tableros aprobados |
| **E2 · Preguntar por WhatsApp** | un empleado que lo permitió consulta, pide un resumen y pregunta cómo se hace algo | E1 |
| **E3 · Hacer con un botón** | «invitá a Ana» en la app y por WhatsApp | E1; la parte de WhatsApp, también E2. Para prenderlo, la calificación con el modelo real |
| **E4 · Plataforma completa** | reportes y cambios preparados con segundo factor | E1; los cambios, también E3 |
| **E5 · Operadores fuera de la web** | un operador consulta por WhatsApp o desde su propio Claude | E2 |

## Acciones del asistente ✓

La matriz por operación está en [Canales](spec-parte-canales.md#matriz-por-operación) y la clasificación de las acciones de hoy, en [Hacer con un botón](spec-parte-acciones.md#las-acciones-de-hoy).

## Amenazas y qué las frena

| Amenaza | Qué la frena |
|---|---|
| Mandar el identificador de otra organización como contexto | la lectura corre con RLS y con la organización de la sesión: responde como si no existiera |
| Un registro con instrucciones escondidas en su nombre | entra como dato, igual que cualquier lectura, y una propuesta la confirma la persona |
| Lo mismo, por MCP, donde el programa de afuera guarda directo | el texto de terceros va marcado, cada herramienta dice si guarda o borra, y se avisa si una credencial lee a clientes y además guarda. La última defensa es de ese programa |
| Usar el contexto para saber si algo existe | la respuesta es la misma para inexistente, ajeno y sin permiso |
| Una lectura que pide menos permiso que su pantalla | `CapabilityDeclarationTests` compara con la ruta |
| Un permiso de una empresa usado para ver otra | la lectura filtra por las empresas donde la persona lo tiene, y la prueba rechaza la que no lo hace |
| Un número de WhatsApp que también está en un celular | no sale ningún dato: solo el enlace. Se mira al mandar |
| Un teléfono prestado o robado | [se permite desde la app y se corta desde dos lugares](spec-parte-whatsapp.md#la-primera-vez), y lo delicado pide la pantalla |
| Confirmar algo distinto de lo que se vio | la propuesta sella identificadores y versiones, y se comparan al guardar |
| Que «mis avisos» salga por una credencial | lo personal no declara MCP, y se prueba listar e invocar |
| Una función con el permiso quitado en el medio | se autoriza al listar, antes y después de ejecutar, y al entregar |
| Que el catálogo muestre más de lo debido | se filtra con los permisos de quien mira, y nunca nombra algo de otro acceso. `all` pide otro permiso y no trae datos |

## Qué verificar al arrancar ✓

| Qué | Qué asume esta spec |
|---|---|
| K1 y Carpetas en `main` | traen `AnyOfPermissions`, el parámetro de sí o no, `McpHelpTool`, cuatro lecturas y siete acciones. Lo personal y la ayuda se apoyan ahí |
| La barra del teléfono después de Carpetas | el lugar del ícono en `AppBar` y en `Topbar` |
| El cupo y los topes | siguen siendo por persona y organización, y por mes |
| Lo que dejaron los otros desarrollos | qué lecturas ya se escribieron con el [contrato](spec-parte-declaracion.md) |

## Decisiones tomadas

Técnicas, para no volver a preguntarlas:

- El contexto lleva tipo e identificador, y si hay filtro o cambios sin guardar. No lleva cuál es el filtro ni las filas elegidas.
- El ícono y WhatsApp usan la conversación y el cupo del Inicio: no hay otro chat. Se descartó guardar la respuesta en el chat de Internos y esconderla: obligaba a taparla en la lista, la búsqueda, los avisos y el historial, y una copia vieja la mostraba.
- Permitir WhatsApp es aparte del vínculo del chat, que se puede hacer con un botón desde el mismo teléfono y muchos ya hicieron para otra cosa.
- La búsqueda de ayuda pasa a ser por palabras, y el turno trae los títulos que la persona puede leer. Hoy busca el texto entero dentro del título, así que casi ninguna pregunta real lo encuentra.
- Las dos listas cerradas de pantallas (`AssistantActionScreen` y `AssistantRouteKey`) dejan de crecer.
- El motivo de un cambio de Plataforma lo escribe siempre el operador.

## Fuera de esta etapa

MCP personal de los empleados, fotos y documentos para el Asistente por WhatsApp, datos propios de clientes, conexiones salientes, otros proveedores de IA, filtros y selección como contexto, y varias acciones encadenadas.

## Cómo se cierra ✓

### Qué funciona hoy y qué falta

Es el criterio de cierre. Cada fila termina en verde o con su exclusión escrita. Se actualiza con cada entrega de los seis desarrollos. La foto es del 26/12/2026, sobre `main` en `34a43b6ec`.

| Desde dónde | Preguntar, hoy | Cómo termina | Pedir que haga algo, hoy | Cómo termina |
|---|---|---|---|---|
| Asistente en Inicio | Sí: explica, consulta y reporta. Los pasos de cómo se hace algo, no | suma fuentes, ayuda con pasos y las preguntas que hoy no contesta (E1) | 26 acciones programadas, apagadas. Solo crea formularios y catálogos | E3: cada acción se prende cuando pasa su calificación |
| Ícono en cada pantalla | No: diseñado, sin programar | E1 | No | E3 |
| WhatsApp de empleados | No contesta datos del sistema | E2, si la organización lo prende y la persona lo permite | Solo crea formularios y catálogos | E3, con botón o enlace |
| WhatsApp de clientes | Sí, con lo que cargó la organización | igual | Sí: ofrece formularios o pasa a una persona | igual. Afuera lo demás: el número no prueba quién es (P4) |
| MCP externo | Sí | igual; lo personal queda afuera | 7 de 17 andan solas. A 10 les falta un dato que MCP no muestra | E1: las 17 solas |
| Operador de Plataforma | Seis consultas y la ayuda, solo en la web | E1 las consultas, E4 los reportes, E5 por WhatsApp y su Claude | No | E4, siempre en la pantalla y con segundo factor |

### Las pruebas

Las [diez preguntas](spec-parte-canales.md#diez-preguntas) en los tres canales y sin el permiso; dos organizaciones y dos empresas; permiso quitado entre preguntar y contestar; módulo apagado; Asistente retirado, sin ícono ni errores; dos copias con versiones distintas; y cero consultas periódicas nuevas.

Al cerrar cada entrega se actualizan este cuadro, las fichas de Asistente, MCP y WhatsApp, la [guía de lecturas](../../../../guides/agregar-una-herramienta-al-asistente.md) y la de acciones, el manual con su «Para probar» y las guías para quitar el Asistente y WhatsApp.

## Requisitos previos

K1 y Carpetas en `main`, y los tableros de cada entrega aprobados. No espera la E10, P0 a P7 ni K0-OAuth-MCP. Meta y la nube se vuelven a probar en destino.
