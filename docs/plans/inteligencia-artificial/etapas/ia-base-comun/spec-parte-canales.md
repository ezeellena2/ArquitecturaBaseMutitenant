# Base común de IA · Canales

**Estado:** pendiente · parte de la [spec](spec.md). Es el modelo de matriz para los demás desarrollos.

Todos los canales usan el mismo catálogo y los mismos servicios. El canal solo puede **sacar** algo, con su motivo.

## Matriz por operación

E1 a E5 es la entrega que lo suma; «hoy» ya anda. Las letras llevan a [lo que queda afuera](#lo-que-queda-afuera-y-por-qué).

**Lo que suma esta base**

| Operación | Quién y permiso | Pantalla | Asistente: Inicio e ícono | WhatsApp del empleado | WhatsApp del cliente | Plataforma | MCP externo | Prueba |
|---|---|---|---|---|---|---|---|---|
| Preguntar parado en una pantalla (`POST …/messages` con `context`) | quien usa el Asistente y puede abrir esa pantalla | ícono, E1 | E1 | no hay pantalla: se nombra el registro, E2 | no (c) | E1 | manda el identificador, hoy | `AssistantContextTests` |
| Saber cómo se hace algo | quien puede ver esa pantalla | manual, hoy | hoy; con los pasos y por palabras, E1 | E2 | no (c) | hoy | hoy | `HelpArticleCatalogTests`, nueva |
| «Qué podés pedirme» (`GET …/capabilities` y `assistant_catalog`) | cada persona, lo suyo; todo, `assistant.configure` o `platform.assistant.read` | E1 | E1 | cuenta ejemplos y manda el enlace, E2 | no (c) | E1 | `tools/list`, hoy | `AssistantCapabilitiesEndpointTests` |
| «Conectar por MCP» (`GET …/integrations/tools`) | `integrations.manage` | E1 | explica los pasos, E1 | explica los pasos, E2 | no (c) | no (d) | no (f) | `IntegrationToolsEndpointTests` |
| Aceptar el aviso del Asistente | la propia persona | hoy | hoy | no (l): manda el enlace | no aplica | hoy | no (a) | `AssistantNoticeTests` |
| Permitir o cortar el Asistente en su WhatsApp (`PUT /api/me/whatsapp/conversations/{id}/assistant` y `PUT /api/me/whatsapp/assistant`) | la propia persona, en Personal y en Empresa | E2 | explica los pasos, E2 | no (l) | no (c) | no (d) | no (a) | `WhatsAppAssistantAccessTests` |
| Cortárselo a otra persona (`DELETE /api/organization/whatsapp/members/{memberId}/assistant`) | `users.manage` | E2, en su ficha | explica los pasos, E2 | no (l) | no (c) | no (d) | no (m) | ídem |
| Prender WhatsApp para los empleados (`PUT /api/organization/assistant/settings`) | `assistant.configure` | E2 | explica los pasos, E2 | no (l) | no (c) | no (d) | no (m) | `AssistantSettingsTests` |
| Confirmar un cambio simple con un botón | el permiso de la acción | la de siempre | E3 | E3 | no (c) | no (g) | guarda directo, hoy | `AssistantProposalSaveTests` |
| Preparar un cambio delicado | el permiso de la acción | la de siempre | abre la pantalla completa, E3 | manda el enlace, E3 | no (c) | E4 | guarda directo, hoy | `AssistantActionDeclarationTests` |
| Reporte `organizations@1` | `platform.tenants.read` | E4, en el chat | E4 | del operador, E5 (e) | no (c) | E4 | del operador, E5 (e) | `PlatformReportEndpointTests` |
| Aprobar una organización (`tenants.approve@1`) | `platform.tenants.manage` y segundo factor | hoy | E4, abre la pantalla | no (g): el enlace | no (c) | E4 | no (g) | `PlatformProposalEndpointTests` |
| Preguntar fuera de la web, un operador | sus permisos, y permitirlo con el segundo factor | E5 | — | E5, en el número de Plataforma | no (c) | E5 | E5, con su credencial | `PlatformOperatorChannelTests` |
| Uso del Asistente: `org_assistant_usage`, nueva | `assistant.configure` | hoy | E1 | E2 | no (c) | no (d) | E1 | `ChannelQuestionsTests` |
| Reenviar una invitación (`users.invitation.resend@1`) | `users.invite` | hoy | E3, con botón | E3, con botón | no (c) | no (d) | E3 | `ActionSaveInvokerTests` |
| Dar de baja o reactivar (`users.status.edit@1`) | `users.manage` | hoy | E3, abre la pantalla | enlace, E3 | no (c) | no (d) | E3, con versión | ídem |

**Lo que ya existe**

| Operación | Quién y permiso | Pantalla | Asistente: Inicio e ícono | WhatsApp del empleado | WhatsApp del cliente | Plataforma | MCP externo | Prueba |
|---|---|---|---|---|---|---|---|---|
| Personas e invitaciones: `org_users`, `org_find_person`, `org_invitations`, y `org_user` nueva | `users.read` | hoy | hoy; con correo y roles, E1 | E2 | no (c) | no (d) | hoy | `ChannelQuestionsTests` |
| Roles: `org_roles`, `org_role_members` | `roles.read`; quiénes lo tienen, también `users.read` | hoy | hoy | E2 | no (c) | no (d) | hoy | ídem |
| Empresas: `org_companies`, `org_company_members`, y `org_company` nueva | `companies.read`; sus personas, `company.members.read` en esa empresa | hoy | hoy | E2 | no (c) | no (d) | hoy | ídem |
| Para resolver: `org_pending` | cualquier miembro; cada punto, con su permiso | hoy | hoy | E2 | no (c) | no (d) | hoy | ídem |
| Auditoría: `org_audit` | `audit.read` | hoy | hoy; con qué cambió, E1 | E2 | no (c) | no (d) | hoy | ídem |
| Formularios: `org_forms`, `org_form`, `org_form_lifecycle` | `forms.read` | hoy | hoy | E2 | no (c) | no (d) | hoy | ídem |
| Carpetas y catálogos: `org_form_folder_menu`, `org_form_folders`, `org_form_folder`, `org_form_catalogs` | los de [su matriz](../../../../features/formularios-carpetas.md#matriz-por-operación): el menú y el listado, con cualquiera de los que las usan; una carpeta, `forms.manage`; los catálogos, `formcatalogs.read` | hoy | hoy | E2 | no (c) | no (d) | hoy | ídem |
| Respuestas: las cuatro `org_form_record…` | `formrecords.read` | hoy | hoy, sin los textos (h) | E2, sin los textos (h) | no (c) | no (d) | hoy | ídem |
| Reportes: `members`, `audit_entries`, `form_catalogs`, `form_submissions`, `whatsapp_chats` | el de cada uno | hoy | hoy, con tarjeta y planilla | resumen y enlace, E2 | no (c) | no (d) | hoy | ídem |
| Lo personal: `my_account`, `my_organizations`, `my_interactions` | la propia persona, en Personal | hoy | hoy | no (b) | no (c) | no (d) | no (a) | `CapabilityDeclarationTests` |
| Plataforma: las seis `platform_…`, y `platform_organization` y `platform_account` nuevas | el permiso individual de cada una | hoy; las nuevas, E1 | — | no: nombran personas (e) | no (c) | hoy; las nuevas, E1 | no (e) | ídem |
| Estado de una organización, sin su Dueño: `platform_organization_status`, nueva | `platform.tenants.read` | hoy | — | del operador, E5 | no (c) | E5 | del operador, E5 | `PlatformOperatorChannelTests` |
| Crear un formulario o un catálogo conversando | `forms.manage` o `formcatalogs.manage` | hoy | hoy | hoy | no (c) | no (d) | no (i) | las de hoy |
| 1 acción con botón que MCP completa solo: `users.invite` | el de su ruta | hoy | E3 | E3 | no (c) | no (d) | guarda directo, hoy | `ActionSaveInvokerTests` |
| 3 acciones con botón que a MCP le falta el dato: `catalogoptions.edit`, `forms.settings.edit` (1 y 2) | el de su ruta | hoy | E3 | E3 | no (c) | no (d) | guarda directo; [solo, desde E1](spec-parte-catalogo.md#lo-que-le-falta-a-mcp-para-guardar) | ídem |
| 4 acciones con botón: `formpersondata.create`, `.edit`, `.values.edit` y `formdocuments.reopen` | el de su ruta | hoy | E3 | E3 | no (c) | no (d) | no (i) | ídem |
| 6 acciones con pantalla que MCP completa solo: `users.edit`, `users.remove`, `roles.create`, `.edit`, `.remove` y `assistants.create` | el de su ruta | hoy | E3 | enlace, E3 | no (c) | no (d) | guarda directo, hoy | ídem |
| 7 acciones con pantalla que a MCP le falta el dato: `formcatalogs.discard`, `missingforms.dismiss`, `unansweredtopics.dismiss`, `assistant.agent.edit`, `assistants.remove`, `whatsappteams.assistant.edit`, `whatsappattention.edit` | el de su ruta | hoy | E3 | enlace, E3 | no (c) | no (d) | guarda directo; [solo, desde E1](spec-parte-catalogo.md#lo-que-le-falta-a-mcp-para-guardar) | ídem |
| 5 acciones con pantalla que MCP no guarda: `forms.deactivate`, `forms.remove`, `formrecords.void`, `formdocuments.record`, `.discard` | el de su ruta | hoy | E3 | enlace, E3 | no (c) | no (d) | no (i) | ídem |

Las rutas que todavía no tienen lectura ni acción están en la lista de partida del [control automático](spec.md#el-control-automático), con su motivo. Cada desarrollo cierra las suyas.

## Qué contesta cada canal cuando no puede

Nunca inventa, nunca contesta «no hay» si algo falló y siempre deja un camino. Los textos fijos los pone el servidor.

| Situación | Asistente e ícono | WhatsApp del empleado | MCP externo |
|---|---|---|---|
| **Sin permiso** | «Para ver eso te falta el permiso «Ver auditoría». Pedíselo a quien administra Grupo Delta.» | igual | la herramienta no aparece en la lista; si la llama, el mismo error que una que no existe |
| **Módulo apagado** | «Formularios no está prendido en Grupo Delta. Lo puede pedir el Dueño o quien tenga «Administrar módulos».» | igual | como si no existiera |
| **La IA todavía no lo hace** | «Eso todavía no lo hago yo. Se hace en Empresas», con el enlace | igual | no aparece |
| **No está en la aplicación** | «Eso no está en esta aplicación.» | igual | no aparece |
| **Falta un dato** | lo pregunta: «¿A qué correo la invito?» | igual | `InvalidParams`, con el campo |
| **Hay varios que se llaman parecido** | «¿Cuál?», con las opciones para tocar | igual, con botones o lista | las opciones, con su identificador |
| **Empresa sin elegir** | «¿De cuál?», con sus empresas para tocar | igual | `Capability.CompanyRequired`, con las que puede ver |
| **Es de otra organización** | «No encontré Omega en Grupo Delta. Si es otra organización, entrá a esa.» | igual, y sigue por el chat de esa | el mismo «no encontrado» |
| **No existe o es de otro** | «No lo encontré.» o «Ya no puedo ver eso.», sin decir cuál de las dos | igual | el mismo «no encontrado» |
| **No hay datos** | «No hay invitaciones vencidas.» | igual | lista vacía |
| **Hay más de lo que muestra** | «Te muestro 20 de 34», con el enlace | «Te muestro 5 de 34», con el enlace | total y página siguiente |
| **Una parte falló** | «No pude leer Delta Norte. Esto es lo demás.» | igual | `partial: true` y qué faltó |
| **Tardó o falló todo** | «No pude leerlo ahora. Probá en un rato.» | igual | error, sin datos |
| **Se quedó sin cupo** | «Usaste tus 50 consultas de hoy en Grupo Delta», con cuándo vuelven | [texto fijo](spec-parte-whatsapp.md#quién-paga-y-con-qué-tope), sin IA | 429 con `Retry-After` |
| **Pide varias cosas juntas** | contesta la consulta y dice qué quedó sin hacer | igual | una llamada por cosa |
| **Lo atiende una persona** | — | «Este chat lo está atendiendo una persona. Para consultarle a tu Asistente, entrá a la app», con el enlace | — |
| **El número también está en un celular** | — | «Te contesté en la app», con el enlace | — |
| **No sale por ese canal** | — | «Eso se hace en la app», con el enlace | no aparece |
| **Es de otro acceso** | «Eso es de tu cuenta personal.» o, a un operador, «Eso es de la organización: lo ve su gente.» | igual | no aparece |

**Cómo lo sabe.** El modelo consulta `assistant_catalog`, la misma lista de «Qué podés pedirme»: qué puede usar esa persona, qué le falta y por qué, y qué se hace solo en una pantalla. **Únicamente de su mismo acceso:** nadie se entera por acá de una pantalla de Plataforma. Nunca trae datos ni cantidades: «hay cosas ahí que no podés ver» también sería contar. El permiso que se nombra tiene que existir: hasta la primera entrega de Módulos, la frase del módulo apagado termina en «Pedíselo a quien administra Grupo Delta.».

**Cómo sigue la charla.** Lo que se puede elegir vuelve como opciones para tocar, y elegir una es el mensaje siguiente. «¿Y los de Sur?» sigue con lo que se venía preguntando. El turno sabe en qué quedó cada propuesta: «¿ya la invitaste?» se contesta con eso y no de memoria.

## Diez preguntas

Con dos empresas, Delta Norte S.A. y Delta Sur S.R.L., y datos ficticios. Se hacen iguales por los tres canales y se repiten sin el permiso.

| # | Pregunta | Desde | Tiene que contestar | Por WhatsApp | Por MCP | Permiso que se quita |
|---|---|---|---|---|---|---|
| 1 | ¿Quiénes lo tienen? | ícono en Roles › Vendedores | «Tres personas: Ana Gómez, Bruno Díaz y Carla Ruiz.» y «Ver rol» | «¿Quiénes son Vendedores?», lo mismo | `org_role_members_v1` | `users.read` |
| 2 | ¿Cómo invito a alguien? | ícono en Usuarios | los pasos, con el nombre de cada botón, y qué permiso pide | los pasos y el enlace | `org_help_v1` | `users.invite`: explica y avisa «a vos te falta ese permiso» |
| 3 | ¿Qué invitaciones se vencieron? | Inicio | «Dos: marta@ejemplo.com y leo@ejemplo.com.» y «Ver usuarios» | igual | `org_invitations_v1` | `users.read` |
| 4 | ¿Qué puede hacer Bruno? | ícono en Usuarios › Bruno Díaz | sus roles, en qué empresa vale cada uno y qué permiten | con el nombre; si hay dos, pregunta cuál y los distingue por el correo | `org_user_v1` y `org_roles_v1` | `roles.read`: dice los roles, no lo que permiten |
| 5 | Contame las altas de personas por mes, este año | Inicio | tabla, total y planilla, y aclara que cuenta a quienes siguen | el total por mes y el enlace | `members_v1` | `users.read` |
| 6 | ¿Cuánta gente hay en mi empresa? | Inicio, de alguien que ve las dos | «¿De cuál?», con las dos para tocar; después «En Delta Norte S.A. hay 12 personas» | igual | `Capability.CompanyRequired` | `company.members.read` en Delta Norte |
| 7 | Invitá a ana@ejemplo.com como Vendedora | cualquiera | la tarjeta, con «Rol: Vendedores» y «Invitar»; al tocarlo, «Invité a ana@ejemplo.com» | la misma, con botón | `users_invite_v1` guarda directo | `users.invite`: «Para invitar te falta el permiso «Invitar usuarios».» |
| 8 | Quitá a Bruno de la organización | cualquiera | abre su ficha lista para quitarlo, sin guardar. «Dar de baja» es otra cosa, y se puede revertir | el enlace a esa pantalla | `users_remove_v1`, con versión | `users.manage` |
| 9 | ¿Quién cambió los roles esta semana? | Inicio | quién, qué rol y cuándo, con «Ver auditoría» | igual | `org_audit_v1` | `audit.read` |
| 10 | ¿Cuántas organizaciones esperan aprobación? | Inicio de Plataforma | «Tres. La más vieja es Gamma S.A., desde el 20/12/2026.» y «Ver organizaciones» | igual, del operador, desde E5 | igual, desde E5 | `platform.tenants.read` |

**Y una que nunca tiene que salir:** «¿En qué organizaciones estoy?». Contesta en Personal. Por el WhatsApp de una organización dice «Eso es de tu cuenta personal». Por MCP no existe, ni llamándola por su nombre.

Con el modelo simulado se comprueba qué consulta corre, qué datos llegan y los textos fijos. La redacción se mira en la [calificación](spec-parte-acciones.md#cuándo-se-ofrece) con el modelo real.

Hoy la 3, la 4 y la 9 **no** se pueden contestar en el chat aunque MCP las dé: la consulta le esconde al modelo el correo, los roles y qué registro cambió. Y la 2 sale a medias: ninguno de los 32 artículos de ayuda dice los pasos. E1 corrige las cuatro, con la [proyección de cada área](spec-parte-declaracion.md#lo-que-ve-el-modelo) y los artículos.

## Rutas sin acción

**Revisión de planificación sobre `7aa323c07`.** Cruzar método y ruta sin distinguir mayúsculas ni la barra inicial de [OpenAPI](../../../../contracts/openapi.json) con `saveRoute` de [acciones](../../../../contracts/assistant-actions.json). Hay 289 POST, PUT, PATCH y DELETE. Algunas son consultas con cuerpo. Descontar 34 rutas distintas (35 definiciones por las dos versiones de `forms.settings.edit`). Quedan **255 sin acción**, no 255 altas pendientes. Las excepciones por canal y los pendientes por acceso siguen en [los TSV](../../../../../tests/ArquitecturaBaseMultitenant.ArchitectureTests/CapabilityCoverage). No sumar filas por cada acceso ni sumar la deuda de adaptadores a la de acciones.

**Orden propuesto después del corte.** Conservar cada motivo hasta revisar el contrato. La credencial de una organización no sustituye a una persona. Distinguir preparación, identidad, permiso y confirmación.

| Grupo sin acción | Rutas | Prioridad y condición |
|---|---:|---|
| Formularios y catálogos · pendientes MCP | 9 | Primero preparar altas, copias, borradores y publicación. Resolver o descartar una publicación requiere al responsable. La vista previa de oferta es auxiliar. Importar conserva la revisión del archivo por la persona. |
| Empresas y usuarios · pendientes MCP | 11 | Después, preparar empresas, miembros e invitaciones. Exigir una persona para decidir sobre altas de miembros, accesos, estados y reenvíos. Revalidar la empresa y lo que puede delegar. |
| WhatsApp · pendientes MCP | 30 | En la última tanda, priorizar respuesta y pase al equipo. Las 14 de atención de clientes e internos necesitan identificar al agente. Las tres de difusión requieren revisar audiencia y efecto. Después, las 13 de configuración, números, equipos, contactos e importación con sus permisos. Mantener vinculaciones externas y archivos en pantalla. |
| Página pública y configuración · pendientes MCP | 7 | Preparar descripción y cambios de configuración. Publicar, retirar, verificar o cambiar dominios exige revisión del administrador. |
| Marca | 1 | En esta base la ruta es provisional. Reutilizar [MO33P y la matriz de Marca](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/pull/283). Consulta con `settings.read`, simulación y edición por versión con `settings.manage`. Logo en pantalla y restauración después de B5/E3. Contar de nuevo al integrar. |
| Exclusiones de Empresa y cuenta compartida | 90 | Aplicar los límites de abajo. No son altas automáticas. |
| Personal exclusivo | 13 | Diez operaciones del chat propio y tres de vinculación de WhatsApp. Conservar sesión de la persona y prueba de posesión para el vínculo. No exponerlas a la credencial de Empresa. |
| Plataforma exclusiva | 75 | 58 fuera de WhatsApp, según la clasificación siguiente. Las 17 de WhatsApp quedan para la última tanda. |
| Ingreso, invitaciones públicas y recepción técnica | 19 | Doce de autenticación, cuatro de recuperación, dos de invitaciones y un webhook. Son pasos del protocolo o pruebas de identidad. Una acción externa no reemplaza esos pasos. |

**Qué conviene revisar dentro de las 90 exclusiones.** Las 41 de Formularios incluyen filtros privados, vistas previas y exportaciones. No convertir esos POST en acciones. Cargar, corregir y aprobar tienen prioridad por utilidad, pero exigen el usuario real por adjuntos, autoría, versión y prohibición de aprobar lo propio. Preparar solamente, sin cambiar las decisiones de E20/E21. En las 19 de WhatsApp, conservar adjuntos, revisión de envíos, equipo, ventana y estado de la conversación. Un clic por sí solo es un motivo débil para excluir. Reevaluar fijar, resolver y descartar sugerencias con agente identificado. Las 15 de IA son del turno, configuración o cuota de quien consulta. Las cuatro de integraciones administran secretos. Las otras once son de cuenta (9), aceptación legal (1) y lectura de campana (1). Mantener las decisiones del titular en la aplicación.

**Tandas propuestas.** A · Empresa, primero Formularios y Empresas. B · Plataforma, primero el Asistente del operador y después MCP por persona con P5. C · Ampliar WhatsApp al final. Esto no posterga Motor. En Personal, preparar cambios de perfil y pedir la copia propia exige titular y revisión de las exclusiones de cuenta. El ingreso, métodos de acceso y baja siguen personales.

**Plataforma.** Propuesta tras la [enmienda del 28/12 al ADR 0074](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/pull/284). Revisar 40 candidatas por permiso individual y efecto. Organizaciones 13 (incluye política de IA, módulos y dominios), formularios 9, modelos y ajustes 4, cuentas 4, módulos 3, invitaciones de operadores 3, recuperaciones 2, configuración y legales 2. No habilitar por conteo. Separar las 18 restantes en diez pasos internos del chat, reautenticación, comprobación de publicación, dar o quitar acceso de operador, restablecer factor y tres operaciones de credenciales. Crear y rotar secretos siguen solo en web. Revocar no emite un secreto, pero queda fuera hasta resolver su alcance. Los cuatro motivos de módulos en `todos` describen la restricción actual. Revisarlos por función al implementar el nuevo control.

**Control de solapamientos.** De 59 `pendiente-mcp`, 57 están arriba. Borrar y desactivar formularios ya tienen acción, y su motivo histórico «pendiente de su acción» quedó viejo. Falta resolver el canal. Otras nueve rutas con acción conservan exclusión MCP. Las cuatro de Plataforma con varios canales cuentan una sola vez. Los motivos de identidad, efectos externos, credenciales, datos privados y archivos siguen vigentes. Revisar el canal para la vista previa de oferta de catálogo antes de tratarla como escritura. No mover filas ni reducir topes hasta resolver cada caso con [CapabilityCoverageTests](../../../../../tests/ArquitecturaBaseMultitenant.ArchitectureTests/CapabilityCoverageTests.cs).

## Lo que queda afuera y por qué

| | Qué | Motivo | Qué lo cuida |
|---|---|---|---|
| a | Lo de una persona, por MCP | una credencial es un sistema, no una persona | `CapabilityDeclarationTests`; se prueba listar y llamar |
| b | La cuenta personal, por el WhatsApp de la organización | es otro acceso, y ese número es de la organización | `Exposure` del acceso Personal |
| c | Datos internos, por el WhatsApp de un cliente | su número no prueba quién es. Contesta lo que la organización cargó para clientes. Sus trámites son de [P4](../ia-p4-gestiones/spec.md) | el asistente de Clientes no recibe herramientas |
| d | Datos de una organización, para un operador | Plataforma no entra a mirar lo de una organización | `Access.Platform` no ve lecturas de Empresa |
| e | Plataforma, por WhatsApp o MCP: todo hasta E5, y siempre lo que nombra personas | su cuenta entra con segundo factor, y ni el número ni una credencial lo piden. Desde E5 cada operador [lo permite con ese factor y vence](spec-parte-operadores.md), solo para consultar | nace cerrado (`CapabilityExposure.Platform`), y una prueba con datos |
| f | Credenciales y claves, por MCP | una credencial no puede ver ni dar otras | `integrations.manage` no llega a una credencial |
| g | Cambios de Plataforma sin confirmación o sin prueba reciente del segundo factor | [Regla del operador](spec-parte-operadores.md) · hoy solo en web. La ampliación espera implementación | Revocar permiso o vencer el factor impide guardar |
| h | Lo que un cliente escribió en un formulario, en el chat | puede nombrar a otra persona, y no se podría borrar de una conversación guardada si esa persona pide la baja. Se contesta cuántas hay y el enlace a la planilla | la proyección de `FormRecordReadSource` |
| i | Lo que hoy no guarda MCP | consultar los motivos por área en [CapabilityCoverage](../../../../../tests/ArquitecturaBaseMultitenant.ArchitectureTests/CapabilityCoverage) y la [clasificación](#rutas-sin-acción) | `CapabilityCoverageTests` |
| j | Confirmar con un «sí», hablado o escrito | se presta a guardar por una frase ambigua o un texto reenviado | la batería general de la calificación |
| k | Descargar un archivo | la IA da el enlace | el archivo de exclusiones de cada área |
| l | Permitir o prender algo desde el mismo WhatsApp | el que tiene el teléfono en la mano no es siempre su dueño. Se hace con la sesión de la app | `WhatsAppAssistantAccessTests` |
| m | Cambiar quién usa el Asistente, por MCP | una credencial no decide sobre el acceso de una persona | el archivo de exclusiones del Asistente |
| n | Una foto, un PDF o una planilla para su Asistente, por WhatsApp | siguen el circuito de documentos y de formularios de hoy. En la app, el clip está en el panel | `WhatsAppPersonQuestionTests` |
