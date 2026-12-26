# Base común de IA · Plan

**Estado:** pendiente · [spec](spec.md). Nada programado. Arranca con el aviso del coordinador, cuando K1 y Carpetas estén en `main`.

## Forma de trabajo

Cinco entregas. Cada una deja algo que se puede usar y entra sola, con su PR del back primero y el del front después. La revisión, los arreglos y el cierre siguen [conducir una etapa](../../../../guides/conducir-una-etapa.md). **(R)** marca lo que lleva revisión adversarial.

| Entrega | Qué se puede hacer al terminar | Después de |
|---|---|---|
| **E1a · El contrato y el ícono** (la primera) | tocar el ícono en cualquier pantalla y preguntar sobre lo que se está viendo. Las demás áreas ya pueden declarar lo suyo | K1 y Carpetas |
| **E1b · Los catálogos y el control** | ver todo lo que se puede pedir, conectar por MCP, que MCP complete solo las 17 que guarda y que nadie se olvide de un canal | E1a |
| **E2 · Preguntar por WhatsApp** | un empleado vinculado consulta desde su teléfono | E1a |
| **E3 · Hacer con un botón** | «invitá a Ana», en la app y por WhatsApp | E1a; su parte de WhatsApp, E2 |
| **E4 · Plataforma completa** | reportes del operador y cambios preparados | E1a |

E1b, E2, E3 en la app y E4 pueden ir a la vez en chats distintos. **Un solo dueño** en cada momento para el catálogo y `McpToolEndpoint` (E1b) y para la entrada de WhatsApp (E2, después E3). Migraciones: una en E1a y una en E4.

### K0 · Al arrancar

- Qué dejó Carpetas: `AnyOfPermissions`, el parámetro de sí o no, `McpHelpTool`, `HelpArticleMetadata.IsVisibleTo`, cuatro lecturas y siete acciones.
- Qué dejó K1 en `McpToolEndpoint` y `WhatsAppInboundService`.
- Dónde quedaron la campana y las herramientas en `Topbar.tsx` y `AppBar.tsx`.
- Los tableros de la entrega, aprobados.

## Contrato

Las rutas, los campos y los errores están en [la spec](spec.md#contrato-); la declaración, en [su parte](spec-parte-declaracion.md). Se programan primero, en A1, A3 y A4, y se regeneran `openapi.json`, `assistant-actions.json` y `assistant-screens.json`. Con eso arranca el front.

## Back

Las rutas de `Application`, `Api`, `Infrastructure` y `Domain` son de `src/ArquitecturaBaseMultitenant.*`; las pruebas, de `tests/ArquitecturaBaseMultitenant.*`.

### E1a

| Tarea | Qué se hace y dónde | Prueba | Depende |
|---|---|---|---|
| **A1 · El contrato** (R) | `CapabilityExposure` y `CapabilityChannel` en `Application/Models/Capabilities/`. `ReadCapability`, `SemanticDataset` y `AssistantActionDefinition` suman `Exposure`, `Routes` y `Screen`; la acción, `ConfirmIn`. Se completan las fuentes de hoy. `ICapabilityCaller` suma su canal y `CapabilityInvoker` lo aplica. `McpCapabilityCatalog` publica por `Exposure` y no por `Access.Business` | `CapabilityDeclarationTests` (ArchitectureTests) y `CapabilityInvokerTests`, nuevas: un canal excluido no lista ni ejecuta | K0 |
| **A2 · Textos por área** | `Texts` en cada fuente. Salen `Tool.*` de `Assistant.resx` y `Read.*` de `McpTexts.resx`. `AssistantToolCatalog`, `AssistantCapabilityTool` y `McpToolEndpoint` los piden a la fuente. Los ejemplos arrancan de los de `catalogo.mjs`. El evento `tool` suma `label` | `ResourceParityTests`; `McpDocumentationTests` busca en todas las fichas; una fuente de prueba en `TestFeatures/` aparece sin tocar el motor | A1 |
| **A3 · Pantallas** | `AssistantScreen` e `IAssistantScreenSource` en el núcleo; una `<Área>ScreenSource` por área y módulo, con las rutas de hoy. `AssistantScreenCatalog` en el módulo. `assistant-screens.json` lo escribe el generador que ya hace `assistant-actions.json` (`Api/OpenApi/AssistantActionContractWriter.cs`). El sufijo `ScreenSource` va a [capas y flujo](../../../../rules/capas-y-flujo.md) | `CapabilityDeclarationTests`: el registro usa una lectura que existe, con el permiso de la pantalla, y cada pantalla tiene ayuda y textos | A1 |
| **A4 · El contexto** (R) | `Context` en `SendAssistantMessageRequest`. Columna `ContextJson` y su migración. `AssistantScreenContextResolver` corre la lectura declarada con `CapabilityInvoker` y la precarga como hacen `PreloadActionsAsync` y `PreloadReportsAsync`. Versión 6 en `AssistantTurnWork`; las comparaciones exactas con la 5 (`AssistantTurnWriter.Claim`, `.HomeAuthoring`, `TrySealAuthoringHandoff` y `AssistantHomeAuthoringPolicy`) miran lo sellado. La respuesta guarda sus pantallas y `GET …/conversations/{id}` las devuelve si todavía puede verlas | `AssistantContextTests` (Api.IntegrationTests): dos organizaciones, permiso quitado entre preguntar y contestar, identificador ajeno, tipo que no es, clave desconocida; un turno 6 no lo toma una copia 5; la baja de una cuenta | A3 |
| **A5 · Lo que ve el modelo** (R) | Cada fuente devuelve su `CapabilityAssistantProjection` y se retira `AssistantToolDataBuilder`. Personas e invitaciones suman correo y roles; auditoría, qué tipo de registro cambió; todas, `partial`. Lecturas nuevas: `org_user@1`, `org_company@1`, `platform_organization@1` y `platform_account@1`, con el servicio de su ficha | `AssistantSnapshotPrivacyTests`: los correos y nombres quedan como sujetos y una baja los borra; ninguna proyección lleva teléfono ni identificación; las preguntas 1, 3, 4 y 9 | A1 |

### E1b

| Tarea | Qué se hace y dónde | Prueba | Depende |
|---|---|---|---|
| **B1 · Ayuda** | Un `index.json` por carpeta de `Help/Articles/`, con `keywords`. `HelpArticleReadSource` busca por palabras, sin acentos y en título, claves y texto. El turno precarga los títulos que esa persona puede leer. Se escriben los artículos de las pantallas que no tienen, desde el manual | `HelpArticleCatalogTests`, nueva: una pantalla sin artículo falla; «cómo cambio el logo», «invitar» y diez frases reales encuentran el suyo; lo que no puede ver no aparece | A3 |
| **B2 · Los catálogos** | `GET …/capabilities` en los tres controllers del Asistente, `GET /api/platform/assistant/catalog` y `GET /api/organization/integrations/tools`. Un `AssistantCapabilityCatalogBuilder`, sin llamar a la IA y con una sola lectura de permisos. El motivo de lo apagado sale de `AssistantActionQualifications`, del módulo y de `Exposure` | `AssistantCapabilitiesEndpointTests` e `IntegrationToolsEndpointTests`: con y sin permiso, módulo apagado, `all` sin su permiso da 403; una acción sin calificar sale apagada y con su motivo; una credencial ve lo mismo que en `tools/list`; ningún dato de otra organización | A2, A3 |
| **B3 · Cuando no se puede** | `CapabilityInvoker` completa `companyId` si hay una sola empresa posible y, si hay varias, devuelve `Capability.CompanyRequired` con ellas. El turno recibe los nombres de las áreas que no puede usar | `CapabilityInvokerTests`: ninguna, una, dos y una ajena; la pregunta 6 | A1 |
| **B4 · El control** | `McpWriteCoverage.tsv` se reparte en `CapabilityCoverage/<área>.tsv`. `CapabilityCoverageTests` suma los `GET` y las rutas de Plataforma, con la lista de partida que solo baja. La batería de preguntas en `TestFeatures/ChannelQuestions/<área>` por Asistente y MCP | las mismas pruebas, con una infracción de cada tipo; la función inventada, también personal: `tools/list` no la muestra y `tools/call` la rechaza | A2 |
| **B5 · Que MCP pueda completar lo que guarda** | Las [siete lecturas](spec-parte-catalogo.md#lo-que-le-falta-a-mcp-para-guardar), en las `ReadSource` de Formularios y en una nueva de WhatsApp, con el servicio de su pantalla. Cada una dice en qué ficha está el registro, y así el ícono también lo reconoce. `McpActionArguments` acepta `version` optativa en las acciones de clase `Other` con destino | por cada acción que edita o quita: MCP lista, toma `id` y `version` y guarda, sin otro dato; una versión vieja no guarda, y sin versión las tres `Other` siguen como hoy; `CapabilityDeclarationTests` cruza `Target` con `Routes` | A1, A2 |

### E2

| Tarea | Qué se hace y dónde | Prueba | Depende |
|---|---|---|---|
| **W1 · Entrar como la persona** (R) | `ILinkedAccountScope`, al lado de `CapabilityReadOnlyScope`: revalida con `IExecutionActorFactory` y entra con `IExecutionActorScope`, para escribir. `IIdempotentRequestScope.Enter` para que un consumidor tenga su clave | `LinkedAccountScopeTests`: cuenta suspendida, membresía quitada, otra organización, sin transacción abierta | A1 |
| **W2 · El puerto** (R) | `ILinkedPersonAssistant` en `Application/Interfaces/Integrations/Conversations/`: preguntar, leer la respuesta, aceptar el aviso. Lo implementa el módulo Asistente con `AssistantTurnRequester`. `ContextJson` lleva el canal y a quién contestar; al turno le va la nota de formato corto. Al cerrar, en la misma transacción, encola `AssistantChannelAnswerReady` | `LinkedPersonAssistantTests`: mismo cupo y tope que el Inicio, una sola respuesta con el mensaje repetido, turno detenido o vencido | W1, A4 |
| **W3 · Clasificar** | `AssistantChannelAuthoringIntentPolicy` suma «consulta» y se ofrece con `assistant.use`, tenga o no permisos de autoría. Lo raro sigue siendo «normal» | sus pruebas unitarias; un empleado sin permiso, sin vincular o un cliente reciben lo de hoy | W2 |
| **W4 · Ida y vuelta** (R) | En `Modules/WhatsApp`: pregunta desde `WhatsAppAssistantTurnService`, consumidor de la respuesta, texto fijo en el chat y en Mensajes, y control en `WhatsAppAssistantDeliveryService.BeginAsync`. Interruptor `Assistant:Channel:PersonQuestionsEnabled` | `WhatsAppPersonQuestionTests`: otro empleado no la lee por API, búsqueda, avisos en vivo, exportación ni modelo; permiso, vínculo o módulo quitado antes de mandar; dos copias | W3 |
| **W5 · Aviso, vínculo y topes** | el aviso con «Entendido», la invitación a vincular una vez por día y los textos fijos, en `WhatsAppTexts` y su par en inglés | la pregunta queda esperando y se contesta al aceptar; vale para la app y al revés | W4 |
| **W6 · Las preguntas** | la batería también por WhatsApp, con Meta y el modelo simulados | las diez preguntas, y otra vez sin el permiso | W5, B4 |

### E3

| Tarea | Qué se hace y dónde | Prueba | Depende |
|---|---|---|---|
| **H1 · La propuesta** | `ConfirmIn` en las 26 (33 con Carpetas) según la [tabla](spec-parte-acciones.md#las-acciones-de-hoy), `NeedsScreen` en `AssistantActionResolution`, `Before` en `AssistantActionValueView`. `GET …/proposals/{id}` suma título, botón, efecto y vencimiento | `AssistantActionCatalogTests`: cada condición sube a pantalla; la tarjeta muestra todo lo que recibe la ruta | A1 |
| **H2 · Guardar del lado del servidor** (R) | `ActionSaveInvoker` sale de `McpActionInvoker`, que lo usa. `IAssistantActionWriter` pasa a Application; `RoleActionWriter` y `OrganizationUserActionWriter` salen de Integraciones. `BindReceipt` reemplaza a `BindIntegration`. La reserva usa la ruta de la acción, así `ReadAttemptsAsync` la reconoce | `McpActionInvokerTests` sigue igual; `ActionSaveInvokerTests`: permiso quitado, versión cambiada, clave repetida, dos copias | W1 |
| **H3 · Los cuatro que faltan** | escritor para las tres de `formpersondata` y para `formdocuments.reopen`, sin MCP | el mismo pedido por la ruta y por el escritor deja el mismo registro y la misma auditoría | H2 |
| **H4 · El botón en WhatsApp** (R) | tarjeta con dos botones o enlace; `WhatsAppInboundService` sella y encola `SaveWhatsAppAssistantAction`; el consumidor usa `attempts`, `ActionSaveInvoker` y `applied` | `WhatsAppActionButtonTests`: cada fila de la [tabla](spec-parte-whatsapp.md#confirmar-con-el-botón), y la app y el teléfono a la vez | H3, W4 |
| **H5 · La calificación** | un caso por tipo y acción en `TestFeatures/AssistantQualification/`, un comando que corre una tanda, corta al llegar al tope y escribe `qualified-actions.json` | con el modelo simulado, completo. **Con el real, solo con el visto bueno de Ezequiel** | H1 |

### E4

| Tarea | Qué se hace y dónde | Prueba | Depende |
|---|---|---|---|
| **P1 · Reportes** | `PlatformAssistantReports`, sus dos rutas y la zona del operador en `SemanticReportExecutor`. `PlatformOrganizationDatasetSource` (`organizations@1`) | `PlatformReportEndpointTests`: permiso individual, sin organización, planilla | A1 |
| **P2 · Cambios preparados** (R) | `PlatformAssistantProposals`, sus tres rutas y `PlatformTenantActionSource` (`tenants.approve@1`). `AssistantActionDeclarationTests` acepta una ruta con segundo factor solo con `Screen` y sigue rechazando las excluidas por la [0068](../../../../decisions/0068-acciones-del-asistente.md#enmiendas) | `PlatformProposalEndpointTests`: sin segundo factor no guarda, el motivo llega vacío, dos operadores a la vez | P1, H1 |

Las dos tablas van con su fila en el [inventario](../../../almacenamiento/10-almacenamiento-hibrido/inventario.md) (centrales) y entran en la baja de un operador.

### Aparte

| Tarea | Qué | Depende |
|---|---|---|
| **L1** | Lecturas de difusiones, números y plantillas de WhatsApp | trabajo 12 |
| **C1**, optativa | Caché de instrucciones dentro del turno: estima bajar a la mitad el costo de cada consulta | A5 |

## Front

| Tarea | Qué se hace y dónde | Prueba | Depende |
|---|---|---|---|
| **F1 · Contrato** (E1a) | tipos nuevos; `modules/assistant/api/stream.ts` y `types.ts` leen `label`, `context` y `sources`. `ToolStatus.tsx` deja su lista cerrada. «Ver…» con las fuentes en `AssistantThread.tsx` | sus pruebas; un evento sin `label` sigue andando | A2, A4 |
| **F2 · Dónde está parado** (E1a) | `shared/assistant-context/`: compara la dirección con `assistant-screens.json` y toma el nombre de la miga (`useCurrentBreadcrumbLeaf`). `useAssistantContext`, solo para lo que no está en la dirección | `screens.architecture.test.ts`: cada ruta privada de `layouts/navigation/` y de los módulos es de una pantalla o está en la lista sin ícono, con su motivo | A3 |
| **F3 · El ícono y el panel** (E1a) | un lugar nuevo, `panel`, en `ModuleRegistration`. `Topbar.tsx`, `AppBar.tsx` y `PrivateLayoutFrame.tsx` lo muestran sin conocer el módulo. `modules/assistant/panel/AssistantPanel.tsx` reusa `AssistantThread` y `useAssistantSession`, y se baja al abrirlo | teclado, foco y lector; lo escrito atrás no se pierde; sin el módulo no hay ícono ni pedido; tres anchos | F1, F2 |
| **F4 · «Qué podés pedirme»** (E1b) | `modules/assistant/pages/AssistantCapabilitiesPage.tsx`, sus tres rutas y el catálogo de Plataforma con lo apagado | buscar, tocar un ejemplo, `all` sin permiso, lo apagado con su motivo, vacío y error | B2 |
| **F5 · «Conectar por MCP»** (E1b) | `modules/integrations/pages/IntegrationConnectPage.tsx`, desde el listado y la ficha. «Probar la conexión» en `IntegrationSecret.tsx`, al crear y al rotar | copiar, elegir credencial, sin credenciales; la prueba anda, falla y se repite; el secreto no queda en la dirección, en el almacenamiento ni en los registros | B2 |
| **F6 · Por WhatsApp** (E2) | nada en Internos: el texto viene del servidor. En la lista, el título. En Mi cuenta › Mensajes, para qué sirve vincular | la conversación se sigue en la app | W4 |
| **F7 · La tarjeta** (E3) | `save` y `refresh` en `shared/assistant-actions/registry.ts`; `useAssistantProposal` guarda sin navegar; estados en `AssistantActionCard.tsx` | cada estado, dos pestañas, error por campo, ir a la pantalla | H1 |
| **F8 · El operador** (E4) | reporte y propuesta en Plataforma; el diálogo de aprobar llega completo y con el motivo vacío | segundo factor cancelado o vencido | P1, P2 |

Todas suman sus textos en es y en, y ninguna edita el `src` con la app levantada.

## Texto para los chats

**Para todos:** «Trabajás en la base común de IA. Leé `AGENTS.md`, la spec y la parte de tu entrega en `docs/plans/inteligencia-artificial/etapas/ia-base-comun/`. Tocá solo los archivos de tus tareas. Cada una termina con su prueba dirigida y el build. Sin WhatsApp, correo ni IA reales.»

- **E1a, back:** «Hacé A1, después A2, A3 y A5 en el orden que quieras, y A4 al final. A1 cambia todas las fuentes: avisá al empezar y al terminar, porque las demás áreas esperan eso.»
- **E1a, front:** «Hacé F1, F2 y F3 desde el contrato generado. Ninguna página se edita para el ícono: si te hace falta, algo está mal declarado en el back.»
- **E1b:** «Hacé B1 a B5 y después F4 y F5. Sos el único que toca el catálogo y `McpToolEndpoint` mientras dure.»
- **E2:** «Hacé W1 a W6 y F6. La respuesta vive en la conversación de la persona: si te encontrás escondiendo un texto en el chat, pará. Queda apagado por configuración.»
- **E3:** «Hacé H1, F7 y H2; con E2 adentro, H3 y H4. H5 deja todo listo y no llama al modelo real.»
- **E4:** «Hacé P1 y P2 y después F8. Ninguna acción guarda desde el chat.»

## Revisión y cierre

La revisión suma a su lista: un identificador ajeno en el contexto; texto con instrucciones en un nombre, un artículo o un mensaje; una lectura con menos permiso que su pantalla; lo personal por MCP; una respuesta de WhatsApp leída por otro; dos copias con versiones distintas; y cero consultas periódicas nuevas.

El cierre de cada entrega actualiza las fichas [Asistente](../../../../features/asistente.md) y sus partes, [MCP](../../../../features/mcp.md), [reportes](../../../../features/reportes.md) y [WhatsApp](../../../../features/whatsapp-atencion.md); la [guía de lecturas](../../../../guides/agregar-una-herramienta-al-asistente.md), la [de acciones](../../../../guides/agregar-una-accion-al-asistente.md) y la [de áreas](../../../../guides/agregar-un-area.md); [capas y flujo](../../../../rules/capas-y-flujo.md); el manual con su «Para probar»; y las guías para quitar el Asistente, WhatsApp e Integraciones.

## Verificación de la etapa

- **E2E real:** `scripts/test-e2e-real-assistant.mjs` y `scripts/e2e/mcp.mjs` suman las diez preguntas con el modelo simulado. WhatsApp, con Meta simulado.
- **Recorrido:** abrir el ícono en Usuarios, un rol, un formulario, Mi cuenta y una organización de Plataforma; quitar la referencia; cambiar de pantalla con el panel abierto; quitar el permiso desde otra sesión; pedir «invitá a Ana», confirmarla y verla en el listado; apagar el módulo.
- **Galería,** a 1440, 390 y 320: los tableros `IA-Ctx` de cada entrega.
- **Con el visto bueno de Ezequiel:** un teléfono real con WhatsApp Web y la primera tanda de la calificación, con su tope.

## Relación con otras etapas

- **Usa de las anteriores:** K1 y Carpetas; el Asistente, MCP, reportes y WhatsApp como están.
- **Deja para las siguientes:** el contrato para Módulos, Marca, Notificaciones, Soporte y Paneles; el contexto con tipo e identificador para P1; `ILinkedPersonAssistant` y la empresa por canal para P4; la separación entre lo personal y lo de la organización para P5.
- Cada área declara lo suyo en su propia entrega. Las que ya están escritas antes de E1a suman una línea por lectura.

## Cambios al contrato

Vacía al empezar.

## Para decidir

Se escribió con lo recomendado. Ninguna frena E1a.

| Decisión | Ejemplo | Recomendado |
|---|---|---|
| ¿Quién lee en Internos lo que el Asistente le contestó a un empleado? | Ana pregunta por WhatsApp quiénes tienen invitaciones vencidas. Bruno atiende ese chat y no puede ver usuarios | solo Ana. Bruno ve la pregunta y «El Asistente le respondió en privado» |
| ¿Los operadores de Plataforma preguntan por WhatsApp o desde su propio Claude? | «¿Cuántas organizaciones esperan aprobación?», desde el teléfono | sí, después de E4 y solo para consultar. Cambiar algo, siempre en la app con segundo factor |
| ¿Cuánto se gasta para probar las acciones con la IA de verdad? | una tanda de tres acciones de Usuarios cuesta unos USD 5; las 33, unos USD 41 | USD 5 primero; si da lo esperado, hasta USD 50 en total |
| Los tableros del ícono, los catálogos, WhatsApp y el botón | capturas en el front | aprobarlos por entrega |
