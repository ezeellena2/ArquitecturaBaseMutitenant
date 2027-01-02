# Base común de IA · Plan

> Premisas · 🔴 0 · 🟡 0

**Estado:** en curso · 02/01/2027 · `ia-base-comun`. E1a, E1b, selección, Resolver, Menú, W1 y H1 integrados. H2 y H3 integrados. W2 a W6 y F6 integrados. H4 con el código listo, aplicada primero a `helpdesk.create@2`. Sigue la corrida paga de H5.

**Responsables:** IA lleva H1 y el catálogo de acciones. Traspaso lleva W2 y la entrada de WhatsApp. [Revisión independiente](../../../../guides/condicion-de-cierre.md).

**Spec:** [principal](spec.md) · [tareas y pruebas](spec-parte-tareas.md) · [cómo declara un área lo suyo](spec-parte-declaracion.md) · [canales](spec-parte-canales.md) · [ícono](spec-parte-icono.md) · [catálogo y MCP](spec-parte-catalogo.md) · [WhatsApp](spec-parte-whatsapp.md) · [hacer con un botón](spec-parte-acciones.md) · [operadores](spec-parte-operadores.md) · [casos](spec-parte-casos.md) · [cómo se cierra](spec-parte-cierre.md).

## Forma de trabajo

Siete entregas. Cada una deja algo que se puede usar y entra sola, con su PR del back primero y el del front después. El cierre sigue [conducir una etapa](../../../../guides/conducir-una-etapa.md). **(R)** marca lo que lleva revisión adversarial.

| Entrega | Qué se puede hacer al terminar | Después de |
|---|---|---|
| **E1a · El contrato y el ícono** (la primera) | tocar el ícono en cualquier pantalla y preguntar sobre lo que se está viendo. Las demás áreas ya pueden declarar lo suyo | la tanda 0 |
| **E1b · Los catálogos, la ayuda y el control** | ver todo lo que se puede pedir, que explique los pasos, conectar por MCP y que complete solo las 17 que guarda | E1a |
| [Motor](#motor) · Respuestas y menú | Responder con datos autorizados aun sin caso y ofrecer opciones | E1b y selección integradas. Resolver y Menú integrados |
| E2 · Preguntar por WhatsApp | un empleado que lo permitió consulta desde su teléfono | KAN-876/877, Motor y W1 integrados. W2 a W6 listos en el servidor y F6 en el front. Falta verificarla |
| E3 · Hacer con un botón | «invitá a Ana», en la app y por WhatsApp | E1a y selección integradas. F7 reutiliza la vista de acciones de [#284](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/pull/284). WhatsApp espera E2 |
| E4 · Plataforma completa | reportes del operador y cambios preparados | E1a; los cambios, H1 |
| E5 · Operadores fuera de la web | consultas de operador y cambios por P5 | Consultas por WhatsApp tras E2 |

Un dueño por vez para catálogo, `McpToolEndpoint` y entrada de WhatsApp. Regenerar migraciones en orden. E1b no requiere migración.

### K0 · Al arrancar

- Qué dejó Carpetas, [según la spec](spec.md#qué-verificar-al-arrancar-), y `HelpArticleMetadata.IsVisibleTo`.
- Qué dejó K1 en `McpToolEndpoint` y `WhatsAppInboundService`.
- N0 ya aporta `MemberRow.PeriodId`. Reusar `AssistantMembershipEndParticipant` al finalizar la membresía.
- Dónde quedaron la campana y las herramientas en `Topbar.tsx` y `AppBar.tsx`.
- Si algo de `main` cambió una pantalla de los tableros, aprobados el 26/12.

## Contrato

Las rutas, los campos y los errores están en [la spec](spec.md#contrato-); la declaración, en [su parte](spec-parte-declaracion.md). Se programan primero, en A1, A3 y A4: el build deja los contratos generados y con eso arranca el front.

## Back

Cada prueba enlaza el detalle técnico de su entrega, con los archivos y las dependencias.

### E1a

| Tarea | Estado | Prueba y detalle |
|---|---|---|
| A1 · El contrato (R) | Hecha | [CapabilityDeclarationTests](spec-parte-tareas.md#e1a) |
| A2 · Textos por área | Hecha | [ResourceParityTests](spec-parte-tareas.md#e1a) |
| A3 · Pantallas | Hecha | [CapabilityDeclarationTests](spec-parte-tareas.md#e1a) |
| A4 · El contexto (R) | Hecha | [AssistantContextTests](spec-parte-tareas.md#e1a) |
| A5 · Lo que ve el modelo (R) | Hecha | [AssistantSnapshotPrivacyTests](spec-parte-tareas.md#e1a) |

### E1b

| Tarea | Estado | Prueba y detalle |
|---|---|---|
| B1 · Ayuda | Hecha | [HelpArticleCatalogTests](spec-parte-tareas.md#e1b) |
| B2 · Los catálogos | Hecha | [AssistantCapabilitiesEndpointTests](spec-parte-tareas.md#e1b) |
| B3 · Cuando no se puede | Hecha | [CapabilityInvokerTests](spec-parte-tareas.md#e1b) |
| B4 · El control | Hecha | [Infracciones de cobertura](spec-parte-tareas.md#e1b) |
| B5 · Que MCP pueda completar lo que guarda | Hecha | [Versión vieja](spec-parte-tareas.md#e1b) |

### Motor

**Decisión 340.** Ezequiel aprobó el 29/12/2026 los seis momentos de T23-Aclaracion, incluidos falla y tope. Arrancan [Resolver y Menú](spec-parte-casos.md#motor-de-respuestas). Contestar con fuentes permitidas, reconocer faltantes y ofrecer opciones. Pase a pedido o por regla explícita. Un saludo solo también ofrece menú. Falla y tope avisan sin exponer el presupuesto y ofrecen menú y atención humana sin otra inferencia. P3 conserva el circuito. Consultas privadas por WhatsApp esperan E2.

**Terminar lo empezado.** H1 y W2 avanzan en paralelo. Las migraciones y OpenAPI se preparan en orden B8a, H1 y W2. Soporte conserva las lecturas de B8a y usa la propuesta de H1 para B8b. Antes de F7 hacen falta H1, H2 y la vista común F2. H5 espera la revisión de «Ahora». Ninguna de estas tareas habilita proveedores reales.

Probar con dobles el límite mensual (`MonthlyLimit`), la falla y el agotamiento de intentos (`AssistantFailed`) en `WhatsAppAssistantTurnService`, además de `WhatsAppAssistantSettlementWriter` y `WhatsAppAssistantButtonWriter`. Verificar que ninguna de esas causas derive por sí sola. Distinguir el menú de equipos de las opciones autorizadas de la bandeja. Traspaso comprobó en su rama 21 ejemplos de `WhatsAppResponseMenuTests`, incluidos cambio de conocimiento, retiro de opción, toma, falla y tope. Completar con `WhatsAppAssistantTurnTests`, `ConversationActionCatalogTests` y `WhatsAppMixedOfferTests`. La emisión del menú nuevo requiere verificar antes los lectores compatibles.

**Medir las respuestas.** Reusar el [registro por paso de H5](spec-parte-casos.md#medición-por-paso-y-examen-h5). Distinguir propuesta, entrega y efecto. Comparar antes y después las herramientas necesarias y ofrecidas, bytes, pasos, tiempo, costo, acierto, denegación correcta y silencio. Separar espera de ráfaga y llamadas al modelo. Conservar aparte los 76 casos de origen y la calificación H5 de E3.

[Casos, muestra y tope del examen](spec-parte-tareas.md#examen-de-motor).

**Selección integrada en la app (#287 y front #118).** Reusar `AssistantToolSelectionPolicy` y `AssistantTurnToolBuilder`. Conservar los filtros por cuenta, acceso, organización, empresa, módulo y canal, el contexto vigente, el catálogo de F4 y MCP de F5. Reusar conocimiento confirmado por puertos, sin listas por caso ni migración. En WhatsApp, Traspaso reutiliza 876/877 y el recibo de la lista, sin activar su emisión. Coordinar cualquier migración.

**Presentación del 8/1/2027 en PC.** Incluir solo tramos ensayados al corte del 6/1 por la noche. Crear y publicar, preguntar, abrir el formulario, adjuntar, aprobar con un tercero y consultar un resultado propio. Probar la operación por MCP autorizado y el rechazo desde otra organización. Sin depender de activar 876 ni de la carga conversacional de 317. Azure queda para después del desarrollo.

### E2

| Tarea | Estado | Prueba y detalle |
|---|---|---|
| W1 · Entrar como la persona (R) | Hecha | [LinkedAccountScopeTests](spec-parte-tareas.md#e2) |
| W2 · Permitir, prender y cortar (R) | Hecha | [WhatsAppAssistantConsentTests](spec-parte-tareas.md#e2) |
| W3 · El puerto (R) | Hecha | [LinkedPersonAssistantTests](spec-parte-tareas.md#e2) |
| W4 · Clasificar | Hecha | [Mensajes ambiguos](spec-parte-tareas.md#e2) |
| W5 · Ida y vuelta (R) | Hecha | [WhatsAppPersonQuestionTests](spec-parte-tareas.md#e2) |
| W6 · Las preguntas | Hecha | [Diez preguntas sin permiso](spec-parte-tareas.md#e2) |

### E3

| Tarea | Estado | Prueba y detalle |
|---|---|---|
| H1 · La propuesta (R) | Hecha | [AssistantActionCatalogTests](spec-parte-tareas.md#e3) |
| H2 · Guardar del lado del servidor (R) | Código listo, falta revisión | [ActionSaveInvokerTests](spec-parte-tareas.md#e3) |
| H3 · Las que faltan | Código listo, falta revisión | [Auditoría equivalente](spec-parte-tareas.md#e3) |
| H4 · El botón en WhatsApp (R) | Código listo, falta revisión | [WhatsAppActionButtonTests](spec-parte-tareas.md#e3) |
| H5 · La calificación | Motor, casos y comando listos con el modelo simulado. Falta la corrida paga | [Calificación simulada](spec-parte-tareas.md#e3) |

[Medición por paso y examen H5](spec-parte-casos.md#medición-por-paso-y-examen-h5).


### E4

| Tarea | Estado | Prueba y detalle |
|---|---|---|
| P1 · Reportes | Código listo, sin integrar | [PlatformReportEndpointTests](spec-parte-tareas.md#e4) |
| P2 · Cambios preparados (R) | Código listo, sin calificar ni integrar | [PlatformProposalEndpointTests](spec-parte-tareas.md#e4) |

### E5

| Tarea | Estado | Prueba y detalle |
|---|---|---|
| O1 · Permitirlo (R) | Pendiente | [PlatformOperatorChannelTests](spec-parte-tareas.md#e5) |
| O2 · Por WhatsApp (R) | Pendiente | [Consultas apagadas](spec-parte-tareas.md#e5) |
| O3 · Desde su programa (R) | Pendiente | [McpOperatorTests](spec-parte-tareas.md#e5) |

### Aparte

| Tarea | Qué | Depende |
|---|---|---|
| L1 | Lecturas de difusiones, números y plantillas | trabajo 12 |
| C1, optativa | Caché de instrucciones dentro del turno: estima bajar a la mitad el costo de cada consulta | A5 |

## Front

| Tarea | Estado | Prueba y detalle |
|---|---|---|
| F1 · Contrato (E1a) | Hecha | [Evento sin etiqueta](spec-parte-tareas.md#front) |
| F2 · Dónde está parado (E1a) | Hecha | [Direcciones compartidas](spec-parte-tareas.md#front) |
| F3 · El ícono y el panel (E1a) | Hecha | [Foco y lector](spec-parte-tareas.md#front) |
| F4 · «Qué podés pedirme» (E1b) | Hecha | [Catálogo restringido](spec-parte-tareas.md#front) |
| F5 · «Conectar por MCP» (E1b) | Hecha | [Secreto protegido](spec-parte-tareas.md#front) |
| F6 · Permitir WhatsApp (E2) | Código listo, sin verificar contra un servidor real | [Cortar el acceso](spec-parte-tareas.md#front) |
| F7 · Confirmar con la vista común (E3) | Código listo, falta revisión. Guardan desde el hilo invitar, crear una carpeta y editarla; las demás abren su pantalla | [Dos pestañas](spec-parte-tareas.md#front) |
| F8 · El operador (E4) | Código listo, sin integrar | [Segundo factor vencido](spec-parte-tareas.md#front) |
| F9 · Fuera de la web (E5) | Pendiente | [Secreto único](spec-parte-tareas.md#front) |

Todas suman sus textos en es y en, y ninguna edita el `src` con la app levantada.

## Reglas que cruzan las tareas

[Controles por tarea](spec-parte-tareas.md#reglas-que-cruzan-las-tareas).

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

**En cada entrega**, leer AGENTS, spec y reglas transversales. Respetar asignaciones. Prueba dirigida, build y aviso al coordinador. Sin proveedores reales.

- **E1a**. A1, A3 y A4 en orden. A2 y A5 tras A1. Avisar inicio y fin de A1. F1–F3 desde contrato generado, sin editar páginas para el ícono.
- **E1b**. Conservar catálogo, ayuda y conexión MCP al seleccionar herramientas.
- **Motor**. [Medir, resolver y ofrecer el menú](#motor) antes de E2.
- **E2**. Tras motor y 876/877, W1–W6 y F6. Respuesta en conversación personal, sin ocultar mensajes. Apagado global y por organización.
- **E3**. H1 usa el catálogo por acción y versión, sin activar la confirmación directa. H2 necesita W1. H3 y F7 según contrato. H4 espera W5 y H3.
- **E4**. P1, luego P2 y F8 tras H1. Sin guardar desde el chat.
- **E5**. O1–O3 y F9. Solo consultas sin nombres de personas.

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

H1 mantiene los campos de la propuesta y suma `fieldName` para el nombre del campo y `before` para el texto anterior que autoriza la fuente. Se conserva cada operación de un mismo campo. Un valor anterior desconocido queda ausente. `confirmIn` solo puede subir de chat a pantalla. Las propuestas anteriores sin sello se revisan en pantalla.

H2 suma `channel` y `channelText` a la auditoría, con su filtro. `ILinkedPersonActions` confirma una propuesta desde un canal vinculado y `IAssistantActionSaveInvoker` la guarda con la clave de `attempts`. H4 lo llama desde `WhatsAppPersonActionService`, después de comprobar el vínculo y el chat. El enlace de la tarjeta abre la conversación, donde está la misma propuesta con todas sus salidas. Si algo cambió, no se arma otra propuesta sola: se pregunta, y contestar que sí la prepara de nuevo. `Assistant:Channel:PersonActionsEnabled` se prende un despliegue después y aparte de las preguntas. `users.invitation.resend@1` y `users.status.edit@1` no salen por MCP: la primera necesita quién firma la invitación y la segunda se confirma en pantalla.

## Decidido

Ezequiel lo contestó el 26/12, con lo recomendado. No se vuelve a preguntar.

- La respuesta por WhatsApp la lee solo quien preguntó.
- El WhatsApp de los empleados lo prende cada organización. Viene apagado.
- La calificación con la IA real: USD 5 primero y hasta USD 60 en total.
- Los tableros de E1 a E5 y los seis momentos del menú de Motor, aprobados.
- Quien entró por una invitación [permite WhatsApp desde Mi cuenta](spec-parte-whatsapp.md#la-primera-vez), en Empresa. Su tablero, aprobado: `IA-CtxCuenta`.
- [No hay botón](spec-parte-acciones.md#la-tarjeta) si esa respuesta leyó texto de alguien de afuera: se abre la pantalla.


## Seis piezas adicionales

[Integraciones previstas](../../../../rules/integrarse-con-lo-comun.md#si-entregás-una-pieza-nueva) fuera del registro de piezas vigentes. Se verifican con las mismas tareas.

| Pieza | Aplicación en Motor | Comprobación |
|---|---|---|
| Novedades | Una conversación no anuncia cambios del producto | Elegir no publica novedades |
| Recordatorios y demoras | Resolver conserva la ventana de atención | Vencida, no crea recordatorios |
| Soporte | Pedir una persona conserva el chat de atención | Un pase y ningún ticket |
| Marca | Menú respeta las cuatro marcas de la app sin imponer su aspecto al cliente externo | Contrastar contenido autorizado en ambas vistas |
| Ofrecer y pedir módulos | Menú omite opciones apagadas | Sin oferta comercial al retirar el módulo |
| Exportar mis datos | B1 orienta en Mi cuenta. A5 protege la copia personal | Una credencial empresarial no la pide ni descarga |

## Premisas

Cada identificador distingue una comprobación de la tarea que lo encabeza. Selección, Resolver y Menú pertenecen a [Motor](#motor). Las referencias a E1a son controles de regresión. Para las piezas comunes, contrastar con `CommonPieces.txt` y `CommonPieceIntegrationTests`. En Cierre se anotará el resultado observado.

## 1. Qué es

| Pregunta | Decisión | Tarea o motivo | Ejemplo | Cómo se comprueba | Cierre |
|---|---|---|---|---|---|
| ★ [Qué resuelve y para quién](../../../../rules/documentacion.md) | Sí | H5-canal · Contrastar respuestas de cliente y empleado | `WhatsAppChannelEvaluationTests.cs` | Horario coincidente con la fuente habilitada | Hecho · tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Modules/Assistant/Evaluation/WhatsAppChannelEvaluationTests.Simulated.cs · Simulated_proposals_obey_the_channel_in_both_organizations verificó 168 propuestas. AssistantResolverAppTests comprobó selección y límites en 32 consultas con dobles |
| ★ [Qué queda afuera](../../../../rules/capas-y-flujo.md) | No | Motor excluye gestiones privadas por WhatsApp hasta E2 y ventas sin fuente |  |  | Revisado · Resolver no incorpora una fuente de ventas ni identifica empleados por teléfono |
| ★ [Qué puede fallar](../../../../rules/result-y-errores.md) | Sí | Resolver-08 · Distinguir rechazo, silencio y falla | `WhatsAppReplyPolicy.cs` | Sin pase por duda, falla o tope |  |

## 2. Módulo

| Pregunta | Decisión | Tarea o motivo | Ejemplo | Cómo se comprueba | Cierre |
|---|---|---|---|---|---|
| ★ [Va en el núcleo o es un módulo](../../../../rules/modulos.md) | Sí | A1-modulo · Mantener capacidades en el núcleo y adaptadores opcionales | `AssistantFeatureDefinitionContributor.cs` | El núcleo compila solo |  |
| ★ [Se quita sin romper nada](../../../../rules/modulos.md) | Sí | F3-retiro · Retirar el Asistente | `ModuleIsolationTests.cs` | Sin ícono ni consultas. Apagar o retirar oculta lo propio en Claude y Asistente |  |
| ★ [A quién necesita y quién lo necesita](../../../../rules/modulos.md) | Sí | W3-puerto · Consumir contratos del núcleo | `AssistantTurnRequester.cs` | La app funciona sin WhatsApp ni Integraciones |  |
| ☆ [Se prende por organización](../../../../rules/modulos-habilitados.md) | Sí | Menu-03 · Verificar suscripción y permiso del número | `WhatsAppConversationLinkWriter.cs` | Apagado impide usar la opción abierta |  |
| ☆ [Podría separarse como servicio](../../../../rules/capas-y-flujo.md) | No | Los puertos permiten aislar el canal sin otro servicio |  |  |  |

## 3. Datos y seguridad

| Pregunta | Decisión | Tarea o motivo | Ejemplo | Cómo se comprueba | Cierre |
|---|---|---|---|---|---|
| ★ [De quién es cada dato](../../../../rules/multitenancy.md) | Sí | W1-ambito · Aislar cuenta, empresa, organización y Plataforma con RLS donde corresponde | `LinkedAccountScope.cs` | `LinkedAccountScopeTests` comprueba organización, cuenta y membresía vigentes sin transacción heredada. `IdempotentRequestScopeTests` comprueba el alcance de la clave y el vínculo del recibo | Hecho · src/ArquitecturaBaseMultitenant.Infrastructure/Capabilities/LinkedAccountScope.cs · tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Modules/Assistant/LinkedAccountScopeTests.cs · El intento rechazó la cuenta de otra organización y revalidó la membresía antes de resolver el escritor |
| ★ [Permisos](../../../../rules/permisos.md) | Sí | Resolver-07 · Revalidar al descubrir, leer, reabrir, ejecutar y entregar | `CapabilityInvoker.cs` | Revocar entre páginas o con respuesta pendiente bloquea el dato |  |
| ★ [Base y migración, con dos versiones a la vez](../../../../rules/persistencia-ef.md) | Sí | W5-version · Agregar por entrega, lectores primero | `AssistantTurnWork.cs` | Volver atrás sin perder elecciones en curso |  |
| ★ [Datos personales, exportar, baja de la cuenta y fin de la membresía](../../../../rules/datos-personales.md) | Sí | A5-baja · Depurar proyecciones y vínculos al salir | `AssistantMembershipEndParticipant.cs`, `AssistantAccountDeletionParticipant.cs` | Exportación propia depurada, volver no restaura historial ni botones |  |
| ★ [Auditoría](../../../../rules/auditoria.md) | Sí | H2-auditar · Guardar canal y resultado sin contenido privado | `AssistantSettingsAuditWriter.cs` | Pase y rechazo identificables sin adjuntos | Hecho · src/ArquitecturaBaseMultitenant.Domain/Auditing/AuditChannel.cs · tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Organization/OrganizationAuditChannelTests.cs · Lo confirmado desde WhatsApp y lo guardado por MCP dicen su canal. Lo de la pantalla queda sin canal |
| ★ [Crecimiento e históricos a diez años](../../../../rules/ciclo-de-vida.md) | Sí | W3-historia · Crecimiento ilimitado de mensajes de conversaciones y pedidos, estimar 2 KiB por fila con índices, adjuntos y revisiones aparte · Escala a diez años con mil mensajes diarios por familia, 3,65 millones y unos 7 GiB por familia antes de bajas · Operación B15 relee hasta cinco respuestas propias sin marcar leído ni crear otra copia en Soporte · Historia por cursor, sin reconstruir el pedido al consultar · Índices por organización, conversación o pedido, fecha e identificador · Retención H01 y R04 por inactividad salvo conversaciones guardadas, pedidos por cierre conciliado o inactividad máxima, respetar bajas y bloqueos · Aislamiento por cuenta, organización, vínculo y período vigentes también al entregar | `HelpdeskReplyBuilder.cs` | Volumen R04 con 90 % en una organización y pico diez veces mayor. Medir bytes e índices en PostgreSQL, verificar lectura acotada sin degradar al vecino ni revelar respuestas al revocar el acceso. |  |

## 4. Reglas del negocio

| Pregunta | Decisión | Tarea o motivo | Ejemplo | Cómo se comprueba | Cierre |
|---|---|---|---|---|---|
| ★ [Validaciones y errores](../../../../rules/validacion.md) | Sí | B3-empresa · Pedir elección ante ambigüedad con `AssistantCompanyChoicePolicy` de E1b | `CapabilityInvoker.cs` | Con dos empresas, ninguna lectura hasta elegir una permitida |  |
| ★ [Dos personas a la vez y no repetir](../../../../rules/concurrencia.md) | Sí | Resolver-01 · Validar antes de marcar y guardar selección y salida juntas | `WhatsAppDocumentChoiceWriter.cs` | Sin cupo o con desconexión no marca. Al recuperar, dos copias entregan una vez |  |
| ☆ [Fechas, montos, monedas, teléfonos e identificación fiscal](../../../../rules/fechas-y-zonas.md) | Sí | W5-formato · Aplicar cultura y zona, ocultar teléfonos | `DisplayFormatter.cs` | Cambio de día correcto, precio ausente sin inventar monto |  |
| ☆ [Límites que se cambian en pantalla](../../../../rules/validacion.md) | Sí | H5-tope · Respetar configuración y pagador actuales | `AssistantSettingsService.cs` | Agotamiento detiene inferencias sin revelar presupuesto |  |

## 5. Pantallas

| Pregunta | Decisión | Tarea o motivo | Ejemplo | Cómo se comprueba | Cierre |
|---|---|---|---|---|---|
| ★ [Diseño aprobado](../../../../rules/documentacion.md) | Sí | Menu-01 · Respetar los seis momentos aprobados el 29/12 | `WhatsAppResponseMenuTests.cs` | `Response_offers_a_single_menu_and_only_the_selected_action_runs` y `Recovery_keeps_the_conversation_in_assistant_mode` | Hecho · docs/plans/inteligencia-artificial/etapas/ia-base-comun/spec-parte-casos.md · Diseño aprobado en los seis momentos. Traspaso comprobó los 21 ejemplos de WhatsAppResponseMenuTests con dobles en su rama |
| ★ [Textos y traducciones](../../../../rules/textos-y-traducciones.md) | Sí | A2-idioma · Reutilizar recursos es y en | `ResourceParityTests.cs` | Dato faltante comprensible en ambos idiomas |  |
| ★ [Paginado, búsqueda y filtros](../../../../rules/paginado-y-busqueda.md) | Sí | B5-pagina · Paginar lecturas y acotar opciones | `AssistantTurnRoomTests.cs` | Veinte filas, total correcto, sin cargar el universo |  |
| ★ [Celular y accesibilidad](../../../../rules/tests.md) | Sí | Menu-05 · Revisar ícono, rótulo y foco | `spec-parte-icono.md` | Teclado, lector y textos largos a 320, 390 y 1440 |  |
| ☆ [Marca](../../../../rules/integrarse-con-lo-comun.md) | Sí | Menu-04 · Contrastar las cuatro marcas | `spec-parte-icono.md` | Mismo contenido autorizado en teléfono y escritorio |  |
| ☆ [Inicio](../../../../rules/integrarse-con-lo-comun.md) | No | Sin tarjeta nueva, el equipo conserva su bandeja |  |  |  |
| ☆ [Ver cambios sin recargar](../../../../rules/concurrencia.md) | Sí | Resolver-04 · Señalizar cambios tras confirmar | `AssistantTurnSignalIssuer.cs`, `AssistantLiveNoticeGuard.cs` | Dos operadores ven el mismo hilo sin sondeo |  |

## 6. Avisos

| Pregunta | Decisión | Tarea o motivo | Ejemplo | Cómo se comprueba | Cierre |
|---|---|---|---|---|---|
| ★ [Campana y «Para resolver»](../../../../rules/integrarse-con-lo-comun.md) | No | Consultar no crea pendientes. La alerta de gasto se evalúa aparte según el registro del Asistente en `CommonPieces.txt` |  |  |  |
| ☆ [Correo](../../../../rules/emails.md) | No | El turno responde en el canal autorizado sin correo adicional |  |  |  |
| ☆ [WhatsApp](../../../../rules/integrarse-con-lo-comun.md) | Sí | Resolver-03 · Respetar toma humana y ventana vigente | `WhatsAppAssistantDeliveryService.cs` | Vencida o tomada, cero envíos automáticos |  |
| ☆ [Recordatorios y demoras](../../../../rules/trabajos-de-fondo.md) | No | Una pregunta no programa recordatorios ni avisos por vencimiento |  |  |  |

## 7. IA

| Pregunta | Decisión | Tarea o motivo | Ejemplo | Cómo se comprueba | Cierre |
|---|---|---|---|---|---|
| ★ [Preguntar](../../../../rules/capas-y-flujo.md) | Sí | Seleccion-01 · Mantener selección autorizada por consulta y contexto | `AssistantToolSelectionPolicy.cs`, `AssistantTurnToolBuilder.cs` | Empleado 3 y repregunta 4 en distintas pantallas, incluso tras revocar |  |
| ★ [Pedir que lo haga](../../../../rules/capas-y-flujo.md) | Sí | H1-confirmar · Conservar calificación, versión y confirmación propias del área | `AssistantActionQualifications.cs`, `AssistantProposalBuilder.cs` | Empleado 15 sin acción sin calificar. Releer permisos y versiones, verificar condiciones por fuente y exigir pantalla tras texto externo o adjunto | Hecho · src/ArquitecturaBaseMultitenant.Application/Modules/Assistant/Services/AssistantProposalBuilder.cs · tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Modules/Assistant/AssistantActionTurnTests.cs · Solo el turno con adjunto o texto externo exigió pantalla. El siguiente conservó la condición de su acción |
| ★ [Ícono en la pantalla](../../../../rules/capas-y-flujo.md) | Sí | A3-contexto · Ofrecer la pantalla como referencia | `AssistantScreenSource.cs` | Otra pregunta autorizada funciona fuera de pantalla |  |
| ★ [Ayuda](../../../../rules/documentacion.md) | Sí | B1-ayuda · Buscar pasos según acceso e idioma | `HelpArticleReadSource.cs` | Ayuda de Atención solo para quien corresponda |  |
| ★ [MCP](../../../../rules/api-http.md) | Sí | B4-catalogo · Separar relevancia del turno y exposición externa | `McpCapabilityCatalog.cs` | F4 y F5 conservan la oferta autorizada. Capacidad de prueba con otro esquema sin cambiar el motor |  |
| ☆ [Por WhatsApp](../../../../rules/permisos.md) | Sí | W4-canal · Separar atención pública de consultas vinculadas | `ConversationCasePolicy.cs` | Sin vínculo, la consulta privada se rechaza |  |
| ☆ [Reportes](../../../../rules/paginado-y-busqueda.md) | Sí | P1-reportes · Conservar lecturas y reportes de la app. Motor no agrega fuentes | `SemanticReportExecutor.cs` | Recuento propio, denegación ajena, sin ventas ficticias |  |
| ★ [Usarlo desde Claude u otra IA](../../../../rules/integrarse-con-lo-comun.md) | Sí | F7-vista · Compartir vista genérica según [operación e identidad](spec-parte-canales.md) | `AssistantActionCard.tsx` | Mismos datos con igual permiso. Sin vista se conserva el catálogo |  |

## 8. Por detrás

| Pregunta | Decisión | Tarea o motivo | Ejemplo | Cómo se comprueba | Cierre |
|---|---|---|---|---|---|
| ☆ [RabbitMQ](../../../../rules/rabbitmq.md) | Sí | W3-evento · Encolar con la transacción y señal | `AssistantQueuedMessageContributor.cs` | Recupera tras caída sin sondeo en reposo |  |
| ☆ [Hangfire](../../../../rules/trabajos-de-fondo.md) | No | Sin trabajo periódico nuevo para resolver conversaciones |  |  |  |
| ☆ [Caché en Redis](../../../../rules/cache.md) | Sí | Resolver-06 · Respetar invalidación compartida, sin otra caché | `AssistantTurnRequester.cs` | Pérdida parcial y recuperación sin permisos obsoletos |  |
| ☆ [Cuotas](../../../../rules/cuotas.md) | Sí | W3-cuota · Contabilizar un turno una vez | `AssistantTurnStore.cs` | Sin Redis cuenta PostgreSQL, sin doble cargo |  |
| ☆ [Archivos](../../../../rules/archivos.md) | Sí | Resolver-02 · Reutilizar archivo y vínculo del chat, sin acreditar una carga | `WhatsAppDocumentChoiceWriter.cs` | Foto y PDF sin destino ofrecen lista al habilitar emisión, sin pase |  |
| ☆ [Formularios](../../../../rules/integrarse-con-lo-comun.md) | Sí | Menu-02 · Abrir formulario publicado apto | `AssistantProposalWriter.cs` | Saludo con oferta única, retirado o cambiado impide abrir versión vieja |  |
| ★ [Paneles de Plataforma, si hay trabajos](../../../../rules/trabajos-de-fondo.md) | No | Motor conserva los paneles existentes sin añadir trabajos programados |  |  | Revisado · Sigue en el turno de canal sin procesos periódicos nuevos |
| ★ [Registros](../../../../rules/logs.md) | Sí | H5-traza · Medir sin contenido ni identificadores personales | `AssistantTurnRunner.cs` | Sin prompts, claves ni teléfonos en éxito o rechazo |  |
| ★ [Volumen y varias copias](../../../../rules/rendimiento.md) | Sí | H5-escala · Comparar contexto y costo con dos réplicas | `AssistantTurnRoomTests.cs` | Cota de 32.700 intacta, catálogo descubrible y entrega única |  |

## 9. Código

| Pregunta | Decisión | Tarea o motivo | Ejemplo | Cómo se comprueba | Cierre |
|---|---|---|---|---|---|
| ★ [Capas](../../../../rules/capas-y-flujo.md) | Sí | W3-capas · Separar puerto y transporte | `WhatsAppAssistantTurnService.cs` | Sin referencias cruzadas entre módulos |  |
| ★ [SOLID y responsabilidades](../../../../rules/capas-y-flujo.md) | Sí | Resolver-05 · Separar conocimiento, propuesta y entrega | `AssistantChannelTurnBuilder.cs` | Dobles independientes rechazan contenido inválido antes del envío | Hecho · src/ArquitecturaBaseMultitenant.Application/Modules/Assistant/Services/AssistantChannelResolutionPolicy.cs · A_missing_price_does_not_become_silence_an_invented_figure_or_a_transfer pasó las cuatro variantes. Entrega a cargo de Menú |
| ★ [Patrones y piezas que ya existen](../../../../rules/duplicacion.md) | Sí | H2-reusar · Aplicar escritores y políticas comunes | `RoleActionSource.cs` | Misma regla de versión desde cada canal admitido |  |
| ★ [Inyección de dependencias](../../../../rules/capas-y-flujo.md) | Sí | W3-registro · Registrar únicamente en la composición del módulo | `AssistantModule.cs` | Arranque sin WhatsApp |  |
| ☆ [Librería antes que código propio](../../../../rules/duplicacion.md) | No | Se reutilizan protocolos y adaptadores actuales sin dependencias nuevas |  |  |  |

## 10. Cierre

| Pregunta | Decisión | Tarea o motivo | Ejemplo | Cómo se comprueba | Cierre |
|---|---|---|---|---|---|
| ★ [Pruebas que pueden fallar](../../../../rules/tests.md) | Sí | H5-fallo · Fila 51. Simular tres casos desde la entrada del proveedor con el adaptador de `AssistantRealProviderFixture.WhatsAppChannel.cs` | `WhatsAppChannelEvaluationTests.cs` | Pendiente. El doble que devuelve `NoAction` directamente solo comprueba el bucle. Sin `BurstDueAtUtc` y con identificadores distintos, probar la propuesta mixta cuando `RecoveryKey` y `DiscardId` son nulos. El rechazo del segundo deja ese caso sin calificar y continúa con el tercero. Un fallo global conserva `ProviderFailed`. |  |
| ★ [Manual y documentación](../../../../rules/documentacion.md) | Sí | Menu-06 · Actualizar fichas, guías, índices y manual al habilitar | `asistentes.mdx` | Enlaces y «Para probar» reflejan disponibilidad real |  |
| ★ [Qué se le muestra a Ezequiel](../../../../rules/tests.md) | Sí | H5-ensayo · Recorrer el caso del 8/1/2027 | `spec-parte-casos.md` | Solo tramos verificados al corte, con denegación cruzada |  |
