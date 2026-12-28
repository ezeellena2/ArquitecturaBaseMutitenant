# Base común de IA · Plan

**Estado:** pendiente · nada programado. Arranca con la [tanda 0](../../../plan-de-desarrollo.md#seis-desarrollos-en-tandas) completa y el aviso del coordinador.

**Quién:** lo programa Antigravity, esta entrega y las que siguen. Lo revisa quien escribió el plan, contra la especificación y la [condición de cierre](../../../../guides/condicion-de-cierre.md).

**Spec:** [principal](spec.md) · [cómo declara un área lo suyo](spec-parte-declaracion.md) · [canales](spec-parte-canales.md) · [ícono](spec-parte-icono.md) · [catálogo y MCP](spec-parte-catalogo.md) · [WhatsApp](spec-parte-whatsapp.md) · [hacer con un botón](spec-parte-acciones.md) · [operadores](spec-parte-operadores.md) · [casos](spec-parte-casos.md) · [cómo se cierra](spec-parte-cierre.md).

## Forma de trabajo

Seis entregas. Cada una deja algo que se puede usar y entra sola, con su PR del back primero y el del front después. El cierre sigue [conducir una etapa](../../../../guides/conducir-una-etapa.md). **(R)** marca lo que lleva revisión adversarial.

| Entrega | Qué se puede hacer al terminar | Después de |
|---|---|---|
| **E1a · El contrato y el ícono** (la primera) | tocar el ícono en cualquier pantalla y preguntar sobre lo que se está viendo. Las demás áreas ya pueden declarar lo suyo | la tanda 0 |
| **E1b · Los catálogos, la ayuda y el control** | ver todo lo que se puede pedir, que explique los pasos, conectar por MCP y que complete solo las 17 que guarda | E1a |
| [Motor](#motor) · Respuestas y menú | Responder con datos autorizados aun sin caso y ofrecer opciones | E1b y cierre de las entregas del 28/12 |
| E2 · Preguntar por WhatsApp | un empleado que lo permitió consulta desde su teléfono | Motor y KAN-876/877 integrados |
| E3 · Hacer con un botón | «invitá a Ana», en la app y por WhatsApp | E1a; su parte de WhatsApp, E2 |
| E4 · Plataforma completa | reportes del operador y cambios preparados | E1a; los cambios, H1 |
| E5 · Operadores fuera de la web | un operador consulta por WhatsApp o desde su propio Claude | E2 |

E1b precede al motor y este a E2. Un responsable a la vez para el catálogo y `McpToolEndpoint` y para la entrada de WhatsApp. E3 en la app y los reportes de E4 conservan sus dependencias. Regenerar en orden las migraciones necesarias, sin reservar una para el motor por anticipado.

### K0 · Al arrancar

- Qué dejó Carpetas, [según la spec](spec.md#qué-verificar-al-arrancar-), y `HelpArticleMetadata.IsVisibleTo`.
- Qué dejó K1 en `McpToolEndpoint` y `WhatsAppInboundService`.
- Si entró el período de membresía de Notificaciones (N0), que borra el chat de quien deja la organización. Si no, lo hace A4 como está en su B5: `AssistantMembershipEndParticipant`.
- Dónde quedaron la campana y las herramientas en `Topbar.tsx` y `AppBar.tsx`.
- Si algo de `main` cambió una pantalla de los tableros, aprobados el 26/12.

## Contrato

Las rutas, los campos y los errores están en [la spec](spec.md#contrato-); la declaración, en [su parte](spec-parte-declaracion.md). Se programan primero, en A1, A3 y A4: el build deja los contratos generados y con eso arranca el front.

## Back

Las rutas de `Application`, `Api`, `Infrastructure` y `Domain` son de `src/ArquitecturaBaseMultitenant.*`; las pruebas, de `tests/ArquitecturaBaseMultitenant.*`.

### E1a

| Tarea | Qué se hace y dónde | Prueba | Depende |
|---|---|---|---|
| A1 · El contrato (R) | `CapabilityExposure`, `CapabilityChannel`, `CapabilityScreen` y `CapabilitySubject` en `Application/Models/Capabilities/`. `ReadCapability`, `ReportDatasetDefinition` y `AssistantActionDefinition` suman `Exposure`, `Routes` y `Screen`; la acción, `ConfirmIn` y `AssistantActionRequirement.Self`. Se completan las fuentes de hoy. El canal se sella en el turno y viaja en `ExecutionActor`, porque cada herramienta corre en un alcance propio; `CapabilityInvoker` lo aplica. `McpCapabilityCatalog` publica por `Exposure` y no por `Access.Business`. Un permiso de empresa filtra siempre por empresa: hoy `SemanticReportExecutor` solo mira que la empresa pedida sea de la organización. Lo de Plataforma nace cerrado fuera de la web | `CapabilityDeclarationTests` (ArchitectureTests) y `CapabilityInvokerTests`, nuevas: un canal excluido no lista ni ejecuta, tampoco desde el alcance de la herramienta; una empresa sin permiso no suma | K0 |
| A2 · Textos por área | `Texts` en cada fuente. Salen `Tool.*` de `Assistant.resx` y `Read.*` de `McpTexts.resx`. `AssistantToolCatalog`, `AssistantCapabilityTool` y `McpCapabilityCatalog` los piden a la fuente. Los ejemplos arrancan de los de `catalogo.mjs`. El evento `tool` suma `label` | `ResourceParityTests`; `McpDocumentationTests` busca en todas las fichas; una fuente de prueba en `TestFeatures/` aparece sin tocar el motor | A1 |
| A3 · Pantallas | `AssistantScreen` e `IAssistantScreenSource` en el núcleo; una `<Área>ScreenSource` por área y módulo, con las rutas de hoy y [los permisos que las abren](spec-parte-declaracion.md#la-pantalla-y-el-ícono). `AssistantScreenCatalog` en el módulo: busca por acceso y dirección, y gana la escrita entera. La ficha [api-http](../../../../rules/api-http.md) y `FrontendReturnUrlTests` admiten direcciones también en `*ScreenSource.cs`. `assistant-screens.json` y `assistant-capabilities.json` los escribe el build como `assistant-actions.json`, y se comparan igual (`Program.cs`, el `.csproj`, `ci.yml` y `scripts/tocado.mjs`) | `CapabilityDeclarationTests`: cada dirección privada de `frontend-routes.json`, en cada acceso que la usa, es de una pantalla o está en la lista sin ícono, con su motivo; el registro usa una lectura que existe, con uno de los permisos de la pantalla y sin otro dato obligatorio; cada pantalla tiene textos | A1 |
| A4 · El contexto (R) | `Context` en `SendAssistantMessageRequest`. Columnas `ContextJson` y `SubjectMemberIds`, con su migración y las dos consultas de columnas fijas (`TenantAssistantTurnStore.cs`, `PlatformAssistantTurnStore.cs`). `AssistantScreenContextResolver` corre la lectura declarada por el camino de una herramienta, así las personas quedan anotadas, y completa página y tamaño. Sin permiso para esa lectura, [sigue con la pantalla sola](spec-parte-icono.md#cómo-lo-relee-el-servidor). Versión 6 en `AssistantTurnWork`, con `Assistant:Context:WritesEnabled` apagado y `context` en el estado del chat; las comparaciones exactas con la 5 miran lo sellado. La respuesta guarda sus fuentes y qué consultas usó | `AssistantContextTests` (Api.IntegrationTests): dos organizaciones, permiso quitado entre preguntar y contestar, identificador ajeno, tipo que no es, pantalla desconocida y de otro acceso; el caso IA-13; con el interruptor apagado no escribe 6; una copia 5 no lo contesta; un turno fallido se cierra en cada acceso; la baja de una cuenta, con y sin invitación pendiente, y la charla que sigue al cancelar una | A3 |
| A5 · Lo que ve el modelo (R) | Cada fuente devuelve su `CapabilityAssistantProjection`, con las personas y los textos con que se las nombró. `AssistantToolDataBuilder` queda solo para `AssistantQuickService`. Personas e invitaciones suman correo y roles; auditoría, qué registro cambió y sus filtros; `my_organizations`, si es miembro o invitado; `platform_organizations`, desde cuándo espera; todas, `partial`. Lecturas nuevas: `org_user@1`, `org_company@1`, `org_assistant_usage@1`, `platform_organization@1` y `platform_account@1`, con el servicio de su ficha | `AssistantSnapshotPrivacyTests`: después de una baja, la conversación y su exportación no la nombran; ninguna proyección lleva teléfono ni identificación; las preguntas 1, 3, 4 y 9 | A1 |

### E1b

| Tarea | Qué se hace y dónde | Prueba | Depende |
|---|---|---|---|
| B1 · Ayuda | **Los 33 artículos se reescriben con los pasos,** en es y en, desde el manual: hoy ninguno los tiene. Un `index.json` por carpeta de `Help/Articles/`, con `keywords`. `HelpArticleReadSource` busca por palabras, sin acentos y en título, claves y texto. El turno precarga los títulos que esa persona puede leer. Se escriben los de las pantallas que no tienen | `HelpArticleCatalogTests`, nueva: una pantalla sin artículo o un artículo sin pasos falla; «cómo cambio el logo», «invitar», «exportar respuestas» y diez frases reales encuentran el suyo; lo que no puede ver no aparece | A3 |
| B2 · Los catálogos | `GET …/capabilities` en los tres controllers del Asistente, `assistant_catalog@1`, `GET /api/platform/assistant/catalog` y `GET /api/organization/integrations/tools`. Un `AssistantCapabilityCatalogBuilder`, sin llamar a la IA y con una sola lectura de permisos. El motivo de lo apagado sale de `AssistantActionQualifications`, del módulo y de `Exposure`. `ForDiscoveryAsync` acepta la credencial elegida. `IntegrationCredentialActivityService` anota el uso una vez por minuto, no por hora | `AssistantCapabilitiesEndpointTests` e `IntegrationToolsEndpointTests`: con y sin permiso, módulo apagado, `all` sin su permiso da 403; una acción sin calificar sale apagada y con su motivo; nada de otro acceso; una credencial ve lo mismo que en `tools/list`, y una de otra organización da 404 | A2, A3 |
| B3 · Cuando no se puede | `CapabilityInvoker` completa `companyId` si hay una sola empresa posible y, si hay varias, devuelve `Capability.CompanyRequired` con ellas. `Choices` en la proyección, guardadas con la respuesta. Los textos fijos de [canales](spec-parte-canales.md#qué-contesta-cada-canal-cuando-no-puede) | `CapabilityInvokerTests`: ninguna, una, dos y una ajena; la pregunta 6 | A1 |
| B4 · El control | `McpWriteCoverage.tsv` se reparte en `CapabilityCoverage/<área>.tsv`. `CapabilityCoverageTests` suma los `GET` y las rutas de Plataforma, con la lista de partida que solo baja. La batería de preguntas en `TestFeatures/ChannelQuestions/<área>` por Asistente y MCP | las mismas pruebas, con una infracción de cada tipo; la función inventada, también personal: `tools/list` no la muestra y `tools/call` la rechaza | A2 |
| B5 · Que MCP pueda completar lo que guarda | Las [nueve lecturas](spec-parte-catalogo.md#lo-que-le-falta-a-mcp-para-guardar), en las `ReadSource` de Formularios y en una nueva de WhatsApp, con el servicio de su pantalla. `McpActionArguments` acepta `version` optativa en las acciones de clase `Other` con destino. `McpCapabilityCatalog` suma `readOnlyHint` y `destructiveHint`, y marca los campos con texto de terceros | por cada acción que edita o quita: MCP lista, toma `id` y `version` y guarda, sin otro dato; una versión vieja no guarda, y sin versión las tres `Other` siguen como hoy; `CapabilityDeclarationTests` cruza `Target` con `Routes` | A1, A2 |

### Motor

**Pendiente · autorizado el 28/12 a las 16:22.** Chat IA, después del cierre del día y E1b, antes de E2. [Contrato y pruebas](spec-parte-casos.md#motor-de-respuestas) · [decisión 340](../../../formularios/hoja-de-ruta.md#traspaso-23). Incorporar aquí el contraste de Auditoría al recibirlo, sin abrir otra etapa.

1. Medir con el examen existente, antes y después. Reutilizar H5 y el registro por paso. Comparar aciertos, duración, pasos y costo de cada respuesta.
2. En la selección de caso y el armado de la respuesta, contestar con fuentes habilitadas también sin caso configurado. Ofrecer opciones. Pase solo a pedido o por configuración explícita. Reusar los resultados de 876 y 877.
3. Validar el dibujo y después incorporar «Ver menú» con opciones y formularios de la organización. Verificar falla y tope con dobles, sin cobro adicional. La propuesta visual aún requiere confirmación.

### E2

| Tarea | Qué se hace y dónde | Prueba | Depende |
|---|---|---|---|
| W1 · Entrar como la persona (R) | `ILinkedAccountScope`, al lado de `CapabilityReadOnlyScope`: revalida con `IExecutionActorFactory` y entra con `IExecutionActorScope`, para escribir. `IIdempotentRequestScope.Enter` para que un consumidor tenga su clave | `LinkedAccountScopeTests`: cuenta suspendida, membresía quitada, otra organización, sin transacción abierta | A1 |
| W2 · Permitir, prender y cortar (R) | Las dos columnas, la tabla de quien no tiene espacio Personal y sus [rutas](spec.md#contrato-). El permiso está en [un solo lugar por persona](spec-parte-whatsapp.md#la-primera-vez), y pasa al vínculo cuando este nace (`WhatsAppConversationLinkWriter`). Lo mira una sola función, en `Modules/WhatsApp`, que usan la entrada, el envío y el botón. Al permitirlo se toma el último mensaje, si tiene menos de una hora | `WhatsAppAssistantAccessTests`: un vínculo de antes no alcanza; otra persona no lo permite por uno; cortarlo entre preguntar y mandar deja la respuesta sin salir; quien deja la organización y vuelve tiene que permitirlo de nuevo; quien entró por invitación lo permite desde Empresa, y al crear su espacio sigue permitido una sola vez; con dos teléfonos se permite cada uno, y el que ya no está en la cuenta no vale | W1 |
| W3 · El puerto (R) | `ILinkedPersonAssistant` en `Application/Interfaces/Integrations/Conversations/`: preguntar y leer la respuesta. Lo implementa el módulo Asistente con `AssistantTurnRequester`, en una conversación por día. `ContextJson` lleva el canal y a quién contestar; al turno le va la nota de formato corto. Al cerrar, en la misma transacción, encola `AssistantChannelAnswerReady` | `LinkedPersonAssistantTests`: mismo cupo y tope que el Inicio, una sola respuesta con el mensaje repetido, turno detenido o vencido, dos preguntas seguidas | W1, A4 |
| W4 · Clasificar | Sale de `AssistantChannelAuthoringIntentPolicy` a una pieza propia: pide `assistant.use` y el Asistente, no Formularios ni un modelo que sepa armarlos. Usa el modelo de «Conversaciones de WhatsApp». Lo raro sigue siendo «normal», salvo que lo último haya sido de su Asistente. Qué se clasifica y qué aviso va, según [la tabla](spec-parte-whatsapp.md#la-primera-vez) | sus pruebas unitarias, con «Norte», «1» y «dale»; un empleado sin permiso, sin permitirlo o un cliente reciben lo de hoy; las cuatro celdas de la tabla, y que el enlace no se repite | W2, W3 |
| W5 · Ida y vuelta (R) | En `Modules/WhatsApp`: la pregunta desde `WhatsAppAssistantTurnService`, el consumidor de la respuesta, el texto fijo en el chat y en Mensajes, las opciones como botones o lista, y el control en `WhatsAppAssistantDeliveryService.BeginAsync`, al lado del de `WhatsAppAppOnlyFormGuard`: cada consulta usada con su empresa, quién atiende y si el número está en un celular. Los dos mensajes los declara `WhatsAppQueuedMessageContributor`, `QueuedMessageFairness.Bounded`, con su ruta en `messaging.route_message`; en el núcleo va solo el tipo neutral de la respuesta. Interruptor `Assistant:Channel:PersonQuestionsEnabled`. Textos en `WhatsAppTexts` | `WhatsAppPersonQuestionTests`: otro empleado no la lee por API, búsqueda, avisos en vivo, exportación ni modelo; permiso, empresa o módulo quitado antes de mandar; número en un celular; chat tomado; con Internos atendido por personas; dos copias | W2, W4 |
| W6 · Las preguntas | la batería también por WhatsApp, con Meta y el modelo simulados | las diez preguntas, y otra vez sin el permiso | W5, B4 |

### E3

| Tarea | Qué se hace y dónde | Prueba | Depende |
|---|---|---|---|
| H1 · La propuesta (R) | `ConfirmIn` en las 33 según la [tabla](spec-parte-acciones.md#las-acciones-de-hoy), con cada condición en su fuente (`NeedsScreen`). El motor sube a pantalla la del turno que leyó texto de afuera (`ExternalText` o un adjunto). `AssistantActionValueView` suma el nombre visible y `Before`. `SealedJson`: identificadores, versiones y si pide pantalla; se compara en `attempts`. `AssistantActionInputs.Match` pregunta solo si hay varios. Una propuesta reemplaza a otra solo si la corrige. El historial del turno lleva su estado y lo que había antes. `GET …/proposals/{id}` suma título, botón, efecto y vencimiento | `AssistantActionCatalogTests`: cada condición sube a pantalla, y un permiso nuevo también; el turno que leyó la respuesta de un cliente no deja botón, y el siguiente sí; la tarjeta muestra todo lo que recibe la ruta; dos invitaciones quedan las dos; un rol que cambió no se guarda | A1 |
| H2 · Guardar del lado del servidor (R) | `ActionSaveInvoker` sale de `McpActionInvoker`, que lo usa. `IAssistantActionWriter` pasa a Application; `RoleActionWriter` y `OrganizationUserActionWriter` salen de Integraciones. `BindReceipt` reemplaza a `BindIntegration`: los tipos de recibo y quienes lo rearman pasan al núcleo, y autorizan a quien guardó. Toda acción con botón lo deja, y se mira antes que la versión. `AuditEntries.Channel` | `ActionSaveInvokerTests`: permiso quitado, versión cambiada, clave repetida también al editar, dos copias. `McpActionInvokerTests` cambia de dueño del recibo y conserva sus casos. Se actualiza [quitar Integraciones](../../../../guides/quitar-integraciones.md) | W1 |
| H3 · Las que faltan | Escritor para las tres de `formpersondata` y para `formdocuments.reopen`, sin MCP. `FormPersonDataActionSource` pasa a `IAssistantActionPreparationSource`, con `org_person_data@1`. Las dos nuevas de Usuarios, `users.invitation.resend@1` y `users.status.edit@1`, con su escritor | el mismo pedido por la ruta y por el escritor deja el mismo registro y la misma auditoría; `CapabilityCoverageTests` | H1, H2 |
| H4 · El botón en WhatsApp (R) | tarjeta con dos botones o enlace; `WhatsAppInboundService` sella y encola `SaveWhatsAppAssistantAction`, que declara el módulo WhatsApp, con su ruta; el consumidor usa `attempts`, `ActionSaveInvoker` y `applied`. Pasados diez minutos no guarda | `WhatsAppActionButtonTests`: cada fila de la [tabla](spec-parte-whatsapp.md#confirmar-con-el-botón), la app y el teléfono a la vez, y que el resultado y el error también dejan el texto fijo | H3, W5 |
| H5 · La calificación | un caso por tipo y acción en `TestFeatures/AssistantQualification/`, un comando que corre una tanda, corta al llegar al tope y escribe `qualified-actions.json` | con el modelo simulado, completo. **Con el real, hasta el [tope autorizado](spec-parte-acciones.md#cuánto-cuesta)** | H1 |

[Medición por paso y examen H5](spec-parte-casos.md#medición-por-paso-y-examen-h5).


### E4

| Tarea | Qué se hace y dónde | Prueba | Depende |
|---|---|---|---|
| P1 · Reportes | `PlatformAssistantReports`, sus dos rutas y la zona del operador en `SemanticReportExecutor`. `PlatformOrganizationDatasetSource` (`organizations@1`) | `PlatformReportEndpointTests`: permiso individual, sin organización, planilla | A1 |
| P2 · Cambios preparados (R) | `PlatformAssistantProposals`, sus tres rutas y `PlatformTenantActionSource` (`tenants.approve@1`). `OfferedActions` en `PlatformAssistantTurns`, que hoy solo existe en Organización: `AssistantTurnRequester`, `AssistantTurnWriter.Claim`, `AssistantTurnBuilder`, `AssistantProposalRepository` y el historial. `AssistantActionDeclarationTests` acepta una ruta con segundo factor solo con `Screen` y sigue rechazando las excluidas por la [0068](../../../../decisions/0068-acciones-del-asistente.md#enmiendas) | `PlatformProposalEndpointTests`: sin segundo factor no guarda, el motivo llega vacío, dos operadores a la vez | P1, H1 |

### E5

| Tarea | Qué se hace y dónde | Prueba | Depende |
|---|---|---|---|
| O1 · Permitirlo (R) | `platform.PlatformOperatorChannels` y sus rutas. Permitir y renovar se suman a `RecentPlatformProof`, que hoy solo alcanza a las de gestión; cortar, no. Cortar el de otro va en su ruta, en `PlatformOperatorsController.cs`, con `platform.operators.manage`. Hoy ese permiso pide el segundo factor en todo lo que no es `GET`: las dos rutas de cortar se exceptúan en `RecentPlatformProof.IsRequired`, por su nombre y con su prueba. El alta copia la de `PlatformIntegrationsController.cs`: `DurableReference`, `[IdempotencyDurable]` y sin caché. Cada uso compara el sello de la cuenta y el vencimiento | `PlatformOperatorChannelTests`: sin segundo factor, vencido, suspendido, autenticador restablecido, sesiones cerradas, teléfono cambiado, cortado sin segundo factor por otro que no usa el Asistente, y las demás rutas de operadores lo siguen pidiendo; el secreto no queda en la base y repetir el alta no lo muestra | A1 |
| O2 · Por WhatsApp (R) | antes del bot, en `PlatformWhatsAppInboundWriter` y en `WhatsAppSignInReplyIssuer`: si lo permitió, las piezas de E2 con el Asistente de Plataforma. La lectura `platform_organization_status@1`, sin el Dueño | la pregunta 10, con Consultas prendidas y apagadas; ninguna respuesta nombra personas, con datos; quien no lo permitió recibe lo de hoy | O1, W5 |
| O3 · Desde su programa (R) | en Integraciones, otro esquema al lado de `IntegrationCredentialAuthenticationHandler` y un `ICapabilityCaller` de Plataforma, sin organización. Reusa el secreto de una sola vez y su huella | `McpOperatorTests`: solo lo abierto de Plataforma; cruzar las dos clases de credencial no muestra ni ejecuta nada; sin Integraciones, la página no lo ofrece | O1 |

### Aparte

| Tarea | Qué | Depende |
|---|---|---|
| L1 | Lecturas de difusiones, números y plantillas | trabajo 12 |
| C1, optativa | Caché de instrucciones dentro del turno: estima bajar a la mitad el costo de cada consulta | A5 |

## Front

| Tarea | Qué se hace y dónde | Prueba | Depende |
|---|---|---|---|
| F1 · Contrato (E1a) | tipos nuevos, y `scripts/generate-contracts.mjs` trae `assistant-screens.json`. `frontend-routes.json` suma el acceso de cada dirección, con las dos pruebas del back que lo leen. `modules/assistant/api/stream.ts` y `types.ts` leen `label`, `context`, `sources` y `choices`. `ToolStatus.tsx` deja su lista cerrada. «Ver…» y las opciones en `AssistantThread.tsx` | sus pruebas; un evento sin `label` sigue andando | A2, A4 |
| F2 · Dónde está parado (E1a) | `shared/assistant-context/`: compara acceso y dirección con el contrato y toma el nombre de la miga (`useCurrentBreadcrumbLeaf`). `useAssistantContext`, para lo que no está en la dirección. Que hay un filtro lo avisa `useFilters`, y que hay cambios sin guardar, `unsavedWork.ts`: ninguna página se toca | una dirección con identificador, con parámetro y una que sirve a dos accesos dan la suya; una desconocida, ninguna | A3 |
| F3 · El ícono y el panel (E1a) | un lugar nuevo, `panel`, en `ModuleRegistration`. `Topbar.tsx`, `AppBar.tsx` y `PrivateLayoutFrame.tsx` lo muestran sin conocer el módulo. `modules/assistant/panel/AssistantPanel.tsx` reusa `AssistantThread` y `useAssistantSession`, y se baja al abrirlo. Al cambiar de organización o de acceso se cierra y se vacía | teclado, foco y lector; lo escrito atrás no se pierde; sin el módulo no hay ícono ni pedido; con `context: false` anda sin referencia; tres anchos | F1, F2 |
| F4 · «Qué podés pedirme» (E1b) | `modules/assistant/pages/AssistantCapabilitiesPage.tsx`, sus tres rutas y el catálogo de Plataforma con lo apagado. Las dos vistas de la organización, con `SegmentedControl`; los tres accesos de Plataforma, con `Picker` | buscar, tocar un ejemplo, `all` sin permiso, lo apagado con su motivo, vacío y error | B2 |
| F5 · «Conectar por MCP» (E1b) | `modules/integrations/pages/IntegrationConnectPage.tsx`, desde el listado y la ficha. «Probar la conexión» en `IntegrationSecret.tsx`, al crear y al rotar. El programa de «Configuración para pegar» se elige con `Picker` | copiar, elegir credencial, sin credenciales, el aviso si conviene separarla; el secreto no queda en la dirección, en el almacenamiento ni en los registros | B2 |
| F6 · Permitir WhatsApp (E2) | la página de Mensajes, Mi cuenta desde Empresa (`IA-CtxCuenta`), donde hoy `ModuleAccount` no muestra nada, el interruptor en la configuración del Asistente y una pestaña en la ficha del usuario (`userDetailTabs`). En Internos nada: el texto viene del servidor. En la lista, el título | permitir, con y sin una pregunta esperando; cortar; sin teléfono, con dos y con otro; sin la caja si la organización no lo prendió, sin `assistant.use` o sin un módulo; la conversación se sigue en la app | W2, W5 |
| F7 · La tarjeta (E3) | `save`, `refresh` y `Preview` optativa en `shared/assistant-actions/registry.ts`; `useAssistantProposal` guarda sin navegar; estados en `AssistantActionCard.tsx`; el canal en Auditoría | cada estado, dos tarjetas a la vez, dos pestañas, error por campo, ir a la pantalla | H1, H2 |
| F8 · El operador (E4) | reporte y propuesta en Plataforma; el diálogo de aprobar llega completo y con el motivo vacío | segundo factor cancelado o vencido | P1, P2 |
| F9 · Fuera de la web (E5) | la página para permitir, renovar y cortar | sin teléfono, vencido, el secreto se ve una vez | O1 |

Todas suman sus textos en es y en, y ninguna edita el `src` con la app levantada.

## Reglas que cruzan las tareas

| Regla | Cómo se cumple acá |
|---|---|
| Capas y módulos | Los puertos nuevos van en Application. Asistente, WhatsApp, Formularios e Integraciones no se nombran entre sí, ni los nombra el núcleo. La guía para quitar cada uno suma lo que le tocó |
| Nombres | `ScreenSource`, y `ActionWriter` en lugar de `McpWriter`, entran en la tabla de [capas y flujo](../../../../rules/capas-y-flujo.md) en el mismo commit |
| Guardado | Un servicio que escribe abre una transacción. Un `POST` que crea lleva `[Idempotent]`; un `PUT`, su versión |
| Listas | Lo que crece va por páginas, también las nueve lecturas. El catálogo, las fuentes y las opciones son listas cerradas: su motivo va en `GrowingCollectionContractTests` |
| Cuotas | Preguntar, `AssistantConversation`; la credencial del operador, `integrationCall`; lo demás, las generales |
| Formatos | Fechas, montos y tamaños que salen por WhatsApp pasan por `DisplayFormatter`, con la cultura y la zona de quien pregunta. Un teléfono se muestra a medias |
| Registros | Cada método público, con `OperationLog`. Lo que lleva nombres, preguntas o secretos redefine `ToString` (`SensitiveToStringLoggingTests`) |
| Caídas | Sin RabbitMQ, la pregunta y el botón quedan guardados y salen al volver. Sin Redis, el cupo cuenta en PostgreSQL, como hoy |
| Tablas nuevas | `WhatsAppMemberAssistantAccesses` (E2) y las tres de Plataforma (E4 y E5), con su `GRANT` a `mt_app`. Quedan en verde `RuntimeRoleTableGrantsTests`, `DataClassificationTests`, `StorageLocationTests` y `TableRetentionTests` |
| Pruebas | Ninguna línea base sube ni se afloja una prueba para pasar |
| Volver atrás | Las migraciones solo agregan. Antes de volver a la versión anterior se apaga el interruptor de esa entrega |
| Carpetas y archivos | Cada carpeta nueva, también las de pruebas, con su `AGENTS.md` y su `CLAUDE.md`. Cada clase, y cada archivo del front con lógica, dice arriba en una o dos líneas para qué existe |
| Manual | En el mismo commit que la pantalla, con su «Para probar». Desde dónde se puede pedir va en `docs/manual/asistente/index.mdx` |

## Casos y tareas

| Caso | Tareas responsables |
|---|---|
| [IA-01](spec-parte-casos.md#aceptación-de-contrato) | A3, A4, F2 |
| [IA-02](spec-parte-casos.md#aceptación-de-contrato) | A1, A4, W5 |
| [IA-03](spec-parte-casos.md#aceptación-de-contrato) | A1, B4 |
| [IA-04](spec-parte-casos.md#aceptación-de-contrato) | A2, B4 |
| [IA-05](spec-parte-casos.md#aceptación-de-contrato) | A4, W5 |
| [IA-06](spec-parte-casos.md#aceptación-de-contrato) | W5, F6 |
| [IA-07](spec-parte-casos.md#aceptación-de-contrato) | W2, F6 |
| [IA-08](spec-parte-casos.md#aceptación-de-contrato) | H2, H4, F7 |
| [IA-09](spec-parte-casos.md#aceptación-de-contrato) | H1, H4 |
| [IA-10](spec-parte-casos.md#aceptación-de-contrato) | P2, F8 |
| [IA-11](spec-parte-casos.md#aceptación-de-contrato) | O1, O3, F9 |
| [IA-12](spec-parte-casos.md#aceptación-de-contrato) | A3, W3, W5, H2, O3, F3 |
| [IA-13](spec-parte-casos.md#aceptación-de-contrato) | A3, A4 |

## Cómo arrancar cada parte

**Todas las partes.** Leé AGENTS, spec, tu entrega y «Reglas que cruzan las tareas» de ia-base-comun. Solo archivos asignados. Prueba dirigida y build por tarea. Sin WhatsApp, correo ni IA reales. Avisos al coordinador.

- **E1a, back:** «Hacé A1, A3 y A4 en ese orden; A2 y A5, después de A1. A1 cambia todas las fuentes: avisale al coordinador al empezar y al terminar, porque las demás áreas esperan eso.»
- **E1a, front:** «Hacé F1, F2 y F3 desde el contrato generado. Ninguna página se edita para el ícono: si te hace falta, algo está mal declarado en el back.»
- **E1b:** «Hacé B1 a B5 y después F4 y F5. Mientras dure, nadie más toca el catálogo ni `McpToolEndpoint`.»
- **E2:** «Comprobá primero el motor y KAN-876/877 integrados. Después hacé W1 a W6 y F6. La respuesta vive en la conversación de la persona: si te encontrás escondiendo un texto en el chat, pará. Queda apagado por configuración y por organización.»
- **E3:** «Hacé H1, H2 y F7; después H3 y, con E2 adentro, H4. H5 deja todo listo y no llama al modelo real.»
- **E4:** «Hacé P1 y, con H1 adentro, P2 y F8. Ninguna acción guarda desde el chat.»
- **E5:** «Hacé O1, O2, O3 y F9. Solo consultas, y ninguna que nombre personas.»

## Revisión y cierre

La revisión suma a su lista las [amenazas de la spec](spec.md#amenazas-y-qué-las-frena), dos copias con versiones distintas y cero consultas periódicas nuevas.

El cierre de cada entrega actualiza las fichas [Asistente](../../../../features/asistente.md) y sus partes, [MCP](../../../../features/mcp.md), [reportes](../../../../features/reportes.md) y [WhatsApp](../../../../features/whatsapp-atencion.md); la [guía de lecturas](../../../../guides/agregar-una-herramienta-al-asistente.md), la [de acciones](../../../../guides/agregar-una-accion-al-asistente.md) y la [de áreas](../../../../guides/agregar-un-area.md). Y recorre [cómo se cierra](spec-parte-cierre.md), fila por fila, contra la [condición de cierre](../../../../guides/condicion-de-cierre.md) del proyecto: la mira otro agente antes de darla por cumplida.

## Verificación de la etapa

- **E2E real:** `scripts/test-e2e-real-assistant.mjs` y `scripts/e2e/mcp.mjs` suman las diez preguntas con el modelo simulado. WhatsApp, con Meta simulado.
- **Recorrido:** el ícono en Usuarios, un rol, un formulario, Mi cuenta y una organización de Plataforma; quitar la referencia; cambiar de pantalla con el panel abierto; quitar el permiso desde otra sesión; permitir y cortar WhatsApp; «invitá a Ana» y «mandale también a Pedro», hasta verlas en el listado; apagar el módulo.
- **Galería,** a 1440, 390 y 320 y en las cuatro marcas: los tableros `IA-Ctx` de cada entrega.
- **Avisándole a Ezequiel:** un teléfono real con WhatsApp Web, y la primera tanda de la calificación, hasta los USD 5 que autorizó.

## Relación con otras etapas

- **Usa de las anteriores:** K1 y Carpetas; el Asistente, MCP, reportes y WhatsApp como están.
- **Deja para las siguientes:** el contrato para Módulos, Marca, Notificaciones, Soporte y Paneles, que declaran lo suyo en su propia entrega; y lo que [toman P1, P4 y P5](spec.md#qué-se-construye).

## Cambios al contrato

Vacía al empezar.

## Decidido

Ezequiel lo contestó el 26/12, con lo recomendado. No se vuelve a preguntar.

- La respuesta por WhatsApp la lee solo quien preguntó.
- El WhatsApp de los empleados lo prende cada organización. Viene apagado.
- La calificación con la IA real: USD 5 primero y hasta USD 60 en total.
- Los tableros de E1 a E5, aprobados.
- Quien entró por una invitación [permite WhatsApp desde Mi cuenta](spec-parte-whatsapp.md#la-primera-vez), en Empresa. Su tablero, aprobado: `IA-CtxCuenta`.
- [No hay botón](spec-parte-acciones.md#la-tarjeta) si esa respuesta leyó texto de alguien de afuera: se abre la pantalla.
