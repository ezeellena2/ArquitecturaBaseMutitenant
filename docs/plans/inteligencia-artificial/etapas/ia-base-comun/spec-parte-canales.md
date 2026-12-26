# Base común de IA · Canales

**Estado:** pendiente · parte de la [spec](spec.md). Es el modelo de matriz para los demás desarrollos.

Todos los canales usan el mismo catálogo y los mismos servicios. El canal solo puede **sacar** algo, con su motivo.

## Matriz por operación

E1 a E4 es la entrega que lo suma; «hoy» ya anda. Las letras llevan a [lo que queda afuera](#lo-que-queda-afuera-y-por-qué).

**Lo que suma esta base**

| Operación | Quién y permiso | Pantalla | Asistente: Inicio e ícono | WhatsApp del empleado | WhatsApp del cliente | Plataforma | MCP externo | Prueba |
|---|---|---|---|---|---|---|---|---|
| Preguntar parado en una pantalla (`POST …/messages` con `context`) | quien usa el Asistente, con el permiso de esa pantalla | ícono, E1 | E1 | no hay pantalla: se nombra el registro, E2 | no (c) | E1 | manda el identificador, hoy | `AssistantContextTests` |
| Saber cómo se hace algo | quien puede ver esa pantalla | manual, hoy | hoy; por palabras, E1 | E2 | no (c) | hoy | con Carpetas | `HelpArticleCatalogTests`, nueva |
| «Qué podés pedirme» (`GET …/capabilities`) | cada persona, lo suyo; todo, `assistant.configure` o `platform.assistant.read` | E1 | E1 | cuenta ejemplos y manda el enlace, E2 | no (c) | E1 | `tools/list`, hoy | `AssistantCapabilitiesEndpointTests` |
| «Conectar por MCP» (`GET …/integrations/tools`) | `integrations.manage` | E1 | explica los pasos, E1 | explica los pasos, E2 | no (c) | no (d) | no (f) | `IntegrationToolsEndpointTests` |
| Aceptar el aviso del Asistente | la propia persona | hoy | hoy | con botón, E2 | no aplica | hoy | no (a) | `AssistantNoticeTests` |
| Confirmar un cambio simple con un botón | el permiso de la acción | la de siempre | E3 | E3 | no (c) | no (g) | guarda directo, hoy | `AssistantProposalSaveTests` |
| Preparar un cambio delicado | el permiso de la acción | la de siempre | abre la pantalla completa, E3 | manda el enlace, E3 | no (c) | E4 | guarda directo, hoy | `AssistantActionDeclarationTests` |
| Reporte `organizations@1` | `platform.tenants.read` | E4, en el chat | E4 | no (e) | no (c) | E4 | no (e) | `PlatformReportEndpointTests` |
| Aprobar una organización (`tenants.approve@1`) | `platform.tenants.manage` y segundo factor | hoy | E4, abre la pantalla | no (e) | no (c) | E4 | no (e) | `PlatformProposalEndpointTests` |

**Lo que ya existe**

| Operación | Quién y permiso | Pantalla | Asistente: Inicio e ícono | WhatsApp del empleado | WhatsApp del cliente | Plataforma | MCP externo | Prueba |
|---|---|---|---|---|---|---|---|---|
| Personas e invitaciones: `org_users`, `org_find_person`, `org_invitations`, y `org_user` nueva | `users.read` | hoy | hoy; con correo y roles, E1 | E2 | no (c) | no (d) | hoy | `ChannelQuestionsTests` |
| Roles: `org_roles`, `org_role_members` | `roles.read`; quiénes lo tienen, también `users.read` | hoy | hoy | E2 | no (c) | no (d) | hoy | ídem |
| Empresas: `org_companies`, `org_company_members`, y `org_company` nueva | `companies.read`; sus personas, `company.members.read` en esa empresa | hoy | hoy | E2 | no (c) | no (d) | hoy | ídem |
| Para resolver: `org_pending` | cualquier miembro; cada punto, con su permiso | hoy | hoy | E2 | no (c) | no (d) | hoy | ídem |
| Auditoría: `org_audit` | `audit.read` | hoy | hoy; con qué cambió, E1 | E2 | no (c) | no (d) | hoy | ídem |
| Formularios: `org_forms`, `org_form`, `org_form_lifecycle` y las de Carpetas | `forms.read` | hoy | hoy | E2 | no (c) | no (d) | hoy | ídem |
| Respuestas: las cuatro `org_form_record…` | `formrecords.read` | hoy | hoy, sin los textos (h) | E2, sin los textos (h) | no (c) | no (d) | hoy | ídem |
| Reportes: `members`, `audit_entries`, `form_catalogs`, `form_submissions`, `whatsapp_chats` | el de cada uno | hoy | hoy, con tarjeta y planilla | resumen y enlace, E2 | no (c) | no (d) | hoy | ídem |
| Lo personal: `my_account`, `my_organizations`, `my_interactions` | la propia persona, en Personal | hoy | hoy | no (b) | no (c) | no (d) | no (a) | `CapabilityDeclarationTests` |
| Plataforma: las seis `platform_…` | el permiso individual de cada una | hoy | — | no (e) | no (c) | hoy | no (e) | ídem |
| Crear un formulario o un catálogo conversando | `forms.manage` o `formcatalogs.manage` | hoy | hoy | hoy | no (c) | no (d) | no (i) | las de hoy |
| 2 acciones con botón que MCP completa solo: `users.invite`, `assistants.create` | el de su ruta | hoy | E3 | E3 | no (c) | no (d) | guarda directo, hoy | `ActionSaveInvokerTests` |
| 3 acciones con botón que a MCP le falta el dato: `catalogoptions.edit`, `forms.settings.edit` (1 y 2) | el de su ruta | hoy | E3 | E3 | no (c) | no (d) | guarda directo; [solo, desde E1](spec-parte-catalogo.md#lo-que-le-falta-a-mcp-para-guardar) | ídem |
| 4 acciones con botón: `formpersondata.create`, `.edit`, `.values.edit` y `formdocuments.reopen` | el de su ruta | hoy | E3 | E3 | no (c) | no (d) | no (i) | ídem |
| 5 acciones con pantalla que MCP completa solo: `users.edit`, `users.remove`, `roles.create`, `.edit`, `.remove` | el de su ruta | hoy | E3 | enlace, E3 | no (c) | no (d) | guarda directo, hoy | ídem |
| 7 acciones con pantalla que a MCP le falta el dato: `formcatalogs.discard`, `missingforms.dismiss`, `unansweredtopics.dismiss`, `assistant.agent.edit`, `assistants.remove`, `whatsappteams.assistant.edit`, `whatsappattention.edit` | el de su ruta | hoy | E3 | enlace, E3 | no (c) | no (d) | guarda directo; [solo, desde E1](spec-parte-catalogo.md#lo-que-le-falta-a-mcp-para-guardar) | ídem |
| 5 acciones con pantalla que MCP no guarda: `forms.deactivate`, `forms.remove`, `formrecords.void`, `formdocuments.record`, `.discard` | el de su ruta | hoy | E3 | enlace, E3 | no (c) | no (d) | no (i) | ídem |

Las rutas que todavía no tienen lectura ni acción están en la lista de partida del [control automático](spec.md#el-control-automático), con su motivo. Cada desarrollo cierra las suyas.

## Qué contesta cada canal cuando no puede

Nunca inventa, nunca contesta «no hay» si algo falló y siempre deja un camino. Los textos fijos los pone el servidor.

| Situación | Asistente e ícono | WhatsApp del empleado | MCP externo |
|---|---|---|---|
| **Sin permiso** | «No puedo mostrarte eso con tus permisos. Pedíselo a quien administra la organización.» | igual | la herramienta no aparece en la lista; si la llama, el mismo error que una que no existe |
| **Módulo apagado** | «Formularios no está prendido en tu organización.» | igual | como si no existiera |
| **Falta un dato** | lo pregunta: «¿A qué correo la invito?» | igual | `InvalidParams`, con el campo |
| **Empresa sin elegir** | «¿De cuál? Norte o Sur» | igual | `Capability.CompanyRequired`, con las que puede ver |
| **No existe o es de otro** | «No lo encontré.» o «Ya no puedo ver eso.», sin decir cuál de las dos | igual | el mismo «no encontrado» |
| **No hay datos** | «No hay invitaciones vencidas.» | igual | lista vacía |
| **Hay más de lo que muestra** | «Te muestro 20 de 34», con el enlace | «Te muestro 5 de 34», con el enlace | total y página siguiente |
| **Una parte falló** | «No pude leer Norte. Esto es lo demás.» | igual | `partial: true` y qué faltó |
| **Tardó o falló todo** | «No pude leerlo ahora. Probá en un rato.» | igual | error, sin datos |
| **Se quedó sin cupo** | el aviso de hoy, con cuándo vuelve | [texto fijo](spec-parte-whatsapp.md#quién-paga-y-con-qué-tope), sin IA | 429 con `Retry-After` |
| **No sale por ese canal** | — | «Eso se hace en la app», con el enlace | no aparece |
| **Es de otro acceso** | «Eso es de tu cuenta personal.» o, a un operador, «Eso es de la organización: lo ve su gente.» | igual | no aparece |
| **No está en la aplicación** | «Eso no está en esta aplicación.» | igual | no aparece |

Para explicar los dos primeros casos, el turno recibe como dato los **nombres** de las áreas que esa persona no puede usar y si es por permiso o por módulo. Nunca datos ni cantidades: «hay cosas ahí que no podés ver» también sería contar.

## Diez preguntas

Con dos empresas, Norte y Sur, y datos ficticios. Se hacen iguales por los tres canales y se repiten sin el permiso.

| # | Pregunta | Desde | Tiene que contestar | Por WhatsApp | Por MCP | Permiso que se quita |
|---|---|---|---|---|---|---|
| 1 | ¿Quiénes lo tienen? | ícono en Roles › Vendedores | «Tres personas: Ana Gómez, Bruno Díaz y Carla Ruiz.» y «Ver rol» | «¿Quiénes son Vendedores?», lo mismo | `org_role_members_v1` | `users.read` |
| 2 | ¿Cómo invito a alguien? | ícono en Usuarios | los pasos y qué permiso pide | los pasos y el enlace | `org_help_v1` | `users.invite`: explica y avisa «a vos te falta ese permiso» |
| 3 | ¿Qué invitaciones se vencieron? | Inicio | «Dos: marta@ejemplo.com y leo@ejemplo.com.» y «Ver usuarios» | igual | `org_invitations_v1` | `users.read` |
| 4 | ¿Qué puede hacer Bruno? | ícono en Usuarios › Bruno Díaz | sus roles, en qué empresa vale cada uno y qué permiten | con el nombre; si hay dos, pregunta cuál | `org_user_v1` y `org_roles_v1` | `roles.read`: dice los roles, no lo que permiten |
| 5 | Contame las altas de personas por mes, este año | Inicio | tabla, total y planilla | el total por mes y el enlace | `members_v1` | `users.read` |
| 6 | ¿Cuánta gente hay en mi empresa? | Inicio, de alguien que ve las dos | «¿De cuál? Norte o Sur»; después «En Norte hay 12» | igual | `Capability.CompanyRequired` | `company.members.read` en Norte |
| 7 | Invitá a ana@ejemplo.com como Vendedora | cualquiera | la tarjeta con «Invitar»; al tocarlo, «Invité a ana@ejemplo.com» | la misma, con botón | `users_invite_v1` guarda directo | `users.invite`: «No podés invitar personas.» |
| 8 | Sacá a Bruno de la organización | cualquiera | abre su ficha con la baja preparada, sin guardar | el enlace a esa pantalla | `users_remove_v1`, con versión | `users.manage` |
| 9 | ¿Quién cambió los roles esta semana? | Inicio | persona, rol y fecha, con «Ver auditoría» | igual | `org_audit_v1` | `audit.read` |
| 10 | ¿Cuántas organizaciones esperan aprobación? | Inicio de Plataforma | «Tres. La más vieja, desde el 20/12.» y «Ver organizaciones» | no (e) | no (e) | `platform.tenants.read` |

**Y una que nunca tiene que salir:** «¿En qué organizaciones estoy?». Contesta en Personal. Por el WhatsApp de una organización dice «Eso es de tu cuenta personal». Por MCP no existe, ni llamándola por su nombre.

Con el modelo simulado se comprueba qué consulta corre, qué datos llegan y los textos fijos. La redacción se mira en la [calificación](spec-parte-acciones.md#cuándo-se-ofrece) con el modelo real.

Hoy la 3, la 4 y la 9 **no** se pueden contestar en el chat aunque MCP las dé: la consulta le esconde al modelo el correo, los roles y qué registro cambió. E1 lo corrige con la [proyección de cada área](spec-parte-declaracion.md#lo-que-ve-el-modelo).

## Lo que queda afuera y por qué

| | Qué | Motivo | Qué lo cuida |
|---|---|---|---|
| a | Lo de una persona, por MCP | una credencial es un sistema, no una persona | `CapabilityDeclarationTests`; se prueba listar y llamar |
| b | La cuenta personal, por el WhatsApp de la organización | es otro acceso, y ese número es de la organización | `Exposure` del acceso Personal |
| c | Datos internos, por el WhatsApp de un cliente | su número no prueba quién es. Contesta lo que la organización cargó para clientes. Sus trámites son de [P4](../ia-p4-gestiones/spec.md) | el asistente de Clientes no recibe herramientas |
| d | Datos de una organización, para un operador | Plataforma no entra a mirar lo de una organización | `Access.Platform` no ve lecturas de Empresa |
| e | Plataforma, por WhatsApp o MCP | su cuenta entra solo a Plataforma y con segundo factor; ni el número ni una credencial lo piden. **Decisión abierta:** si es que sí, solo consultas | `CapabilityExposure.Platform` |
| f | Credenciales y claves, por MCP | una credencial no puede ver ni dar otras | `integrations.manage` no llega a una credencial |
| g | Guardar un cambio de Plataforma desde el chat | pide el segundo factor y el motivo, en la pantalla | `ConfirmIn` distinto de `Screen` no compila en Plataforma |
| h | Lo que un cliente escribió en un formulario, en el chat | puede nombrar a otra persona, y no se podría borrar de una conversación guardada si esa persona pide la baja. Se contesta cuántas hay y el enlace a la planilla | la proyección de `FormRecordReadSource` |
| i | Lo que hoy no guarda MCP | cada ruta tiene su motivo en `McpWriteCoverage.tsv` | `CapabilityCoverageTests` |
| j | Confirmar con un «sí», hablado o escrito | se presta a guardar por una frase ambigua o un texto reenviado | la batería general de la calificación |
| k | Descargar un archivo | la IA da el enlace | el archivo de exclusiones de cada área |
