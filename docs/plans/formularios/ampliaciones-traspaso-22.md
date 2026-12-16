# Ampliaciones del traspaso 22 · spec complementaria

**Estado:** pendiente · Producto, [diseño](#diseño-aprobado-del-traspaso-22) y [orden](#secuencia-de-implementación) aprobados el 16/12/2026. Falta implementar y verificar cada una en su entrega. Esta spec complementa los contratos de las áreas existentes, sin constituir una etapa. [Hoja de ruta](../2026-09-27-plan-de-desarrollo.md) · [Decisiones 317–324](../2026-10-12-formularios-dinamicos-hoja-de-ruta.md#decisiones-del-traspaso-22).

## Qué leer ✓

1. [Comparación y ejemplos de origen](../2026-12-16-traspaso-22.md). El alcance vigente sale de las decisiones y de los contratos multitenant. Las rutas nuevas de esta spec son diseño técnico para validar en el contrato de cada entrega.
2. [Canal de WhatsApp](../../features/whatsapp-flows.md), [entrega](../../features/whatsapp-entrega.md), [Asistente del canal](../../features/asistente-whatsapp.md), [configuración de IA](../../features/asistente-configuracion.md), [catálogos](../../features/formularios-catalogos.md) y [respuestas](../../features/formularios-respuestas.md). Los archivos y pruebas de referencia están en Pasos.
3. [Permisos](../../rules/permisos.md), [aislamiento](../../rules/multitenancy.md) y [módulos](../../rules/modulos-habilitados.md) determinan quién actúa y ve el resultado. Aplicar [guardado](../../rules/guardado.md), [idempotencia](../../rules/idempotencia.md), [archivos](../../rules/archivos.md), [concurrencia](../../rules/concurrencia.md), [caché](../../rules/cache.md) y [trabajos](../../rules/trabajos-de-fondo.md) a la ejecución y la recuperación.

## Qué se construye

### Secuencia de implementación

Rige el [orden aprobado el 16/12/2026](../2026-09-27-plan-de-desarrollo.md#orden-aprobado-del-traspaso-22). Contrato primero en cada entrega. El trabajo con datos ficticios puede adelantar validaciones sin activar proveedores. Registrar en [H01](../2026-12-12-etapa-10-almacenamiento-hibrido.md) el destino, las transacciones y la recuperación antes de cerrar cambios de persistencia. La prueba integral del bloque conserva su alcance original.

| Decisión | Cuándo avanzar | Condición para habilitar |
|---|---|---|
| 324 · KAN-664 | Desde ahora, en el visor de respuestas. El detalle ya entrega `submittedAtUtc`. | Validar Respuestas y Mis respuestas, dos fotos, zona y ausencia de metadatos. Sin nueva API ni migración. |
| 320 · Catálogos | En paralelo con 324. Relevar referencias actuales e históricas antes de permitir el borrado. | Bloquear si falta evidencia de que nunca se usó. Probar alta de uso concurrente y conservar el descarte de propuestas. |
| 318 · Asistente | Siguiente prioridad, en paralelo con 321. Configuración, claves y capacidades → prueba de herramientas → chat OpenAI → Gemini. Mantener Anthropic y voz actual. | Lectores de ambas versiones compatibles antes de escribir valores nuevos. Calificar por proveedor y capacidad en piloto autorizado, con prueba de rotación, límites y recuperación sin doble cargo. |
| 321 · WhatsApp | Primero resolver [KAN-667](https://ezequielellena0003.atlassian.net/browse/KAN-667) en el envío existente. Después agregar retomar y enviar Flow por plantilla. | Dos operadores y pérdida de respuesta deben recuperar el mismo envío por identidad. Verificar plantilla, ventana, baja y costo con Meta en I1 o piloto autorizado antes de activar. |
| 317 · Formularios | Después de 321 por prioridad. Dentro de ventana funciona con Anthropic sin depender de Gemini ni de la plantilla. | Modo y publicación → texto → resumen, corrección y confirmación → pausa, descarte y límites → audio, foto y documentos. Probar cortes y duplicados en cada paso, aislamiento, traslado y piloto antes de activar. |
| 322 · KAN-784 | El [K0 de KAN-477](../2026-12-07-bases-externas-por-tunel.md#kan-784--alcance-por-empresa) puede avanzar desde ahora. KAN-341 está verificada. Tras K0, ADR definitiva y K1 propio. | Validar los cinco puntos, aislamiento de empresa, suspensión y recuperación. KAN-803/804 consumen después las consultas autorizadas. La disponibilidad de SQL no condiciona N0. |
| 319 · E10 | H01 → [K1 de E10](../2026-10-16-etapa-10-contrato.md#tareas-configurables-de-plataforma). Integrar B5 y F4 con el calendario de J1–J3. | En I1 probar que guardar no ejecuta y que el disparo manual y el vencimiento coincidentes producen un solo efecto entre réplicas. |
| 323 · KAN-825 | En [MS](modulos-y-suscripciones-parte-pasos-y-verificar.md#kan-825--reactivación-de-whatsapp), tras validar K0 y fijar K1. B4 determina el último derecho, B10/B11 retienen y revalidan, F2 refleja el estado. | Antes de reanudar, impedir que consumidores antiguos procesen entradas retenidas. Solo el operador autorizado resuelve una vez. Reutilizar 321 fuera de ventana. |

### Conversación y ventana

- **321.** Dentro de ventana conservar el envío directo. Fuera de ventana ofrecer por separado retomar con respuesta rápida y enviar el Flow. Mostrar destinatario, número, idioma, plantilla, vista previa y posible cargo. Si cierra mientras se edita, conservar los datos y pedir nueva confirmación. Nunca convertir un texto en envío pago por cuenta del operador.
- Comprobar cuenta, finalidad, baja, número, idioma, estado aprobado, identificación exacta del Flow, versión y pantalla inicial antes de reservar y al despachar. Separar falta de aprobación, indisponibilidad temporal y revocación. Si solo admite conversación, no ofrecer la plantilla de Flow. El envío no abre la ventana. Conservar también la opción de retomar y esperar la respuesta. No sustituir el número de la organización por el de Plataforma.
- **317.** Mantener «Solo en la app» y el alcance de destinatarios. Para WhatsApp elegir Flow, conversación o ambos por versión. Las versiones previas conservan su modo. Validar compatibilidad de las preguntas por canal antes de publicar. Mostrar qué lo impide. Si solo se conversa no crear un Flow vacío. Cuando haya ambos, identificar la modalidad elegida y evitar dos capturas por el mismo intento.
- **Participante.** Respetar número, equipo, formulario y versión. Internos requiere identidad vinculada y habilitada para cargar. Clientes admite contacto sin cuenta cuando corresponda. Vincular una cuenta Personal no otorga acceso a la organización. Procesar la ráfaga en orden. Resolver botones deterministas sin llamada al modelo. Para texto, audio, foto o documento, usar solo capacidades habilitadas, asociar cada archivo a su pregunta y pedir aclaración ante ambigüedad.
- **Confirmación.** Preguntar faltantes visibles, presentar resumen, corregir, quitar adjuntos o cancelar sin cerrar el chat. Conservar la carga manual de ítems (181) y la validación por fila. La excepción de carga automática de documentos no autoriza confirmar una conversación. Una corrección invalida el resumen anterior. Si cambia la versión, comprobar primero si ya se guardó. Si no se guardó, conservar solo datos compatibles y exigir otro resumen. Si el permiso o canal se pierde, impedir la captura.
- **Operador.** Ver estado en la bandeja autorizada. Para ver valores exigir además lectura de respuestas. Descartar solo en pausa con control de la conversación, confirmación y revisión vigente. Derivar al alcanzar el límite del agente dentro del techo de Plataforma. Un recibo incierto impide descartar, reiniciar o prometer cancelación hasta conciliar.

### Proveedores y modelos

Conservar Anthropic y la selección actual de voz. Habilitar primero chat OpenAI y después Gemini. Evaluar DeepSeek, Alibaba y otros con la misma batería de calidad, latencia, costo, privacidad y errores. No habilitar destinos arbitrarios ni sustituciones automáticas de proveedor. El piloto usa datos ficticios y requiere autorización para consumo real.

Plataforma mantiene catálogo, capacidades, precios, esfuerzos y modelos ofrecidos. La organización configura su clave o elige entre los modelos habilitados de Plataforma según su derecho. Personal usa únicamente la oferta de Plataforma. Separar texto, herramientas, esfuerzo, voz, visión y documentos. Probar herramientas con un ejemplo controlado y comprobar el resultado, además de la conexión. Un modelo sin la capacidad necesaria no se ofrece para esa tarea.

Cambiar proveedor, región o destino invalida la reutilización de la clave. Mostrar solo estado de credencial. Sellar en el turno el propietario de la clave, conexión, revisión, modelo y tarifa. Si cambia la autorización, impedir el siguiente paso y conciliar el ya intentado. Recuperar un corte por identificador de solicitud sin repetir cargos. Mantener límites, política de clave propia y registro de consumo.

### Catálogos

BC1-A solo cubre catálogos locales sin uso comprobado. Excluir orígenes externos, propuestas pendientes e historial incompleto. Incluir borradores, versiones anteriores, inactivas o retiradas, reglas, respuestas, opciones dependientes y atributos de personas. Si se admite eliminar, informar cuántas opciones propias desaparecerán. Sin permisos sobre una dependencia, indicar el bloqueo sin revelar nombres ni datos. Mantener la baja de una opción guardada (117) y el descarte de una propuesta.

Revalidar la revisión y todas las referencias bajo el mismo orden de bloqueos que las altas de uso. Ante conflicto preservar el catálogo y actualizar la explicación. Eliminar dependientes propios y registrar la operación en una transacción. No usar el índice de referencias actuales como única prueba del historial.

### Visor de respuestas

En Respuestas y Mis respuestas, `RecordFiles.tsx` usa `location.submittedAtUtc` aunque la propiedad del visor se llame `takenAtUtc`. Mostrar «Fecha de respuesta» y «Response date» con el formato y zona de la persona. Varias fotos de una misma respuesta comparten esa fecha. No modificar por defecto las demás pantallas de `PhotoViewer`. En una carga sin enviar no atribuir fecha de respuesta. Sin dato mostrar el estado de ausencia previsto por el sistema visual.

KAN-664 no requiere extraer metadatos, conservar EXIF ni adquirir nuevos datos personales. Una fecha de captura solo se muestra separada si ya existe un dato fiable y puede explicarse su procedencia. La fecha de recepción o subida nunca la reemplaza.

## Pantallas ✓

### Diseño aprobado del traspaso 22

**Aprobación del usuario · 16/12/2026.** Los [32 tableros del manifiesto](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/f434fe936b75d4363d041e8bd2d4a862a6ef5eb7/docs/design/estudio/T22-Modalidad/canvas.json) corresponden al [corte presentado](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/tree/a5dd2f524cbe15ab0df2e822d2bcc8593c8f4b0c/docs/design/estudio/T22-Modalidad). Son 16 pares de escritorio y teléfono en Genérico, Nexobyte, Tower Travel y Del Sud, con 128 combinaciones de tablero y marca. Cada ID de la tabla incluye su par con prefijo `M-`. La revisión de cada uno figura en `controles.*.revisiones`.

Los [16 recorridos de Diseño](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/tree/f434fe936b75d4363d041e8bd2d4a862a6ef5eb7/docs/design/recorridos) tienen 64 pasos. Para cada decisión usar `traspaso22-<número>-escritorio.json` y `traspaso22-<número>-telefono.json`. Los números identifican decisiones, sin crear etapas. Conservar [el lienzo versionado](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/tree/e3da0f55/docs/design/lienzo) para el resto de cada pantalla. Aplicar Tinta compacta y los componentes propios.

| Decisión | Tableros aprobados | Qué contrastar al implementar |
|---|---|---|
| 317 · Formularios y WhatsApp | `T22-Modalidad`, `T22-Participante`, `T22-Carga`, `T22-Limites` | Modo, compatibilidad y publicación por versión. Contacto sin navegación interna, corrección, adjuntos y confirmación única del resumen vigente. Franja en Chats, lectura restringida, pausa y descarte. En Límites, ubicar junto a los demás topes el de mensajes de la persona por carga y comprobar la derivación. |
| 318 · Asistente | `T22-Proveedor`, `T22-Modelos` | Credencial propia o de Plataforma, cambio de destino, capacidades, prueba de herramientas, costo e incertidumbre. Personal solo recibe la oferta habilitada. |
| 319 · E10 | `T22-Tareas`, `T22-Horario` | Lista, programación, permisos independientes, historial y confirmación para ejecutar. Separar aceptación de resultado y contemplar coincidencias de horario. |
| 320 · Catálogos | `T22-Catalogos` | Acción en el menú, motivo accesible sin revelar dependencias privadas, cantidad de opciones propias, confirmación y uso concurrente. |
| 321 · WhatsApp | `T22-Plantilla` | Retomar o enviar el Flow exacto. Revisar destinatario, número, idioma, vista previa y costo. Conservar el borrador si se cierra la ventana. |
| 322 · KAN-784 en KAN-477 | `T22-Bases`, `T22-Conexion`, `T22-Asistencia` | Mantener el selector BX de túnel. Mostrar alcance en lista, edición, prueba y asistencia. Verificar cambio de empresa, suspensión y resultados antiguos. |
| 323 · KAN-825 | `T22-Reactivar`, `T22-Pendientes` | Módulos refleja el derecho efectivo. La bandeja autorizada resuelve entradas anteriores vigentes. Distinguir vencimiento, resolución concurrente y entrega incierta. |
| 324 · KAN-664 | `T22-Visor` | Fecha de respuesta en ambas vistas y al cambiar de foto. Cubrir borrador, zona, ausencia de dato y captura solo con fuente fiable. |

Son ejemplos los datos, importes, nombres de pilotos, horarios y topes. Las copias locales y revisiones posteriores quedan fuera de este alcance. Si cambia una fuente o el tema, comparar con la revisión aprobada y presentar solo las diferencias visuales que correspondan. Se conservan Soporte, los 61 diseños del Centro y los demás tableros de Módulos.

## Contrato ✓

Prefijos de la matriz bajo `/api`. O representa `organization`, P representa `platform` y C representa `organization/whatsapp/{bandeja}/conversations/{id}`. Los segmentos alternativos de C son las bandejas existentes `customers` e `internal`. Usar DTO y OpenAPI propios. No cambiar las rutas de contratos publicados para darles otra semántica.

| Operación | Entrada y salida previstas |
|---|---|
| O/forms/{id}/draft y publications | PUT del borrador con selección de modos y revisión. POST de publicación con configuración sellada. Devolver incompatibilidades localizadas y estado por canal. |
| C/load y C/load/{loadId}/discard | GET de estado con detalle condicionado al permiso. POST de descarte con revisión. Entrada y confirmación del contacto por el webhook existente, sin ruta anónima de captura. |
| C/forms, C/template-options y C/templates | Reutilizar lecturas autorizadas y envío de plantilla. Para Flow extender el POST de forms con selección explícita, versión, idioma e identidad de plantilla. Previsualización sin efecto. Si falta la selección conservar el rechazo fuera de ventana. |
| C/pending-inputs y C/pending-inputs/{entryId}/resolution | GET paginado de vigentes. POST de resolución manual con versión y decisión. Vincular la respuesta a una sola salida normal o por plantilla. No reutilizar la revisión de entrega incierta como resolución de una entrada pendiente. |
| O/assistant/settings y P/assistant/settings | Extender configuración y PUT versionado. Catálogo en P/assistant/models. Bajo cada configuración, POST checks y GET checks/{requestId} para prueba, GET changes/{requestId} para recuperar un cambio del mismo operador y ámbito. |
| O/forms/catalogs/{id}/deletion | GET de elegibilidad con versión y motivos filtrados. DELETE con versión para eliminación definitiva. El DELETE de O/forms/catalogs/{id} sigue descartando propuestas. |
| O/forms/{id}/records y own-records | Sin cambio de API para KAN-664. Usar la fecha existente del detalle, con los controles actuales de miniatura y descarga. |
| Tareas y SQL | [Contrato de Plataforma](../2026-10-16-etapa-10-contrato.md#tareas-configurables-de-plataforma) y [K1 de KAN-477](../2026-12-07-bases-externas-por-tunel.md#kan-784--alcance-por-empresa). K0 precede al contrato SQL definitivo. |

POST que crea, ejecuta o envía con Idempotency-Key por operación, actor y ámbito, comparando el contenido. Webhooks por identidad estable del proveedor y cuenta. PUT con revisión e identificador recuperable para cambios de conexión. No registrar payloads, claves, enlaces o identificadores personales. ProblemDetails con code y traceId. Usar errores existentes donde coincidan. Distinguir entrada inválida (400), permiso ausente (403), recurso ajeno o módulo ausente (404), edición o resolución concurrente (409), límite (429) y dependencia temporalmente indisponible (503). Una aceptación pendiente devuelve su identificador y estado consultable.

## Datos ✓

Diseño lógico sujeto a H01 y al contrato de cada entrega. PostgreSQL conserva la autoridad. Organización desde el contexto autenticado o la resolución confiable del canal. Ningún identificador del cliente elige base ni organización. Datos operativos privados con ITenantOwned, RLS y protección de cambio de organización. Plataforma entra a pedido con autorización, motivo y SecurityEvent antes de ITenantScope. Conservar la separación de sus datos globales.

| Dueño | Persistencia e invariantes |
|---|---|
| Formularios y WhatsApp | Modos de versión aditivos. Carga con identificadores UUID de conversación, versión y recibo, estado, revisión, resumen protegido y vencimiento UTC. Una activa por organización, número y conversación. Un recibo por efecto. Referencias a StoredFiles. Índice por estado y vencimiento. El módulo de captura valida por puerto neutral. |
| Reactivación y salida | Identificar período de suspensión, entrada y resolución única. Conservar solo durante la retención aplicable. Reutilizar la cola de salida y su clave de efecto para la plantilla, con identidad de cuenta, versión e idioma. No duplicar cuerpos privados en la auditoría. |
| Asistente | Catálogo global y conexiones separadas por propietario. Secretos cifrados, revisión y comprobantes de prueba y cambio por ámbito y solicitud. Conservar la liquidación del turno y su identidad al recuperar. |
| Catálogos y fotos | Reutilizar referencias, revisión e historial. Si falta evidencia histórica bloquear el borrado. Sin tablas para el rótulo del visor. |
| Plataforma y SQL | Política y ejecuciones según K1 de E10. CompanyId opcional con integridad dentro de la organización en KAN-477. Al retirar la empresa, mantener la restricción y suspender. |

Agregar y leer antes de escribir modos o proveedores nuevos. Un cliente antiguo no puede borrar modalidades, ampliar alcance, reactivar mensajes o descartar una credencial por omisión. Antes de activar KAN-825 impedir que un consumidor antiguo procese entradas retenidas. Migrar por familia y conservar un productor activo. En el retorno mantener las entradas protegidas hasta contar con un lector compatible.

Para trabajo nuevo usar el puerto común, outbox y señal RabbitMQ según [ADR 0083](../../decisions/0083-transporte-rabbitmq.md). Entrada y resumen se ordenan por conversación. Salida por destinatario y efecto. Revisión por organización e intervalo de suspensión. Tareas por destino y ocurrencia. SQL por conexión, alcance y revisión. Sin consultas periódicas de descubrimiento. Reservas breves, proveedor fuera de transacción y cierre por token vigente. Reentregar recupera el recibo. Si el resultado externo es incierto bloquear repetición y conciliar. Las lecturas del visor y los cambios locales de catálogo no necesitan un consumidor nuevo.

Redis comparte caché por generaciones, destino, ámbito y revisión. Su pérdida en una réplica no concede permisos, duplica cargos ni libera reservas. Aplicar [traslado y recuperación](../2026-12-12-etapa-10-almacenamiento-hibrido.md) antes de abrir el destino.

## Pasos ✓

Seguir la [secuencia aprobada](#secuencia-de-implementación) con estas referencias por responsable. Cada fila comienza por contrato y prueba dirigida. Las clases indicadas son referencias para ampliar, no evidencia de que las pruebas nuevas ya pasaron.

| Entrega | Back y referencia | Front y referencia | Prueba dirigida |
|---|---|---|---|
| 324 | Confirmar el DTO de fecha existente | RecordFiles, PhotoViewer y recursos es/en | PhotoViewer.test y FormRecordsPage.test, dos fotos, fechas distintas, cambio de zona y ausencia de metadatos |
| 320 | BusinessFormCatalogsController y FormCatalogRepository | CatalogEditorPage y RowActions | Ampliar FormCatalogProposalTests y CatalogEditorPage.test, uso concurrente, dependencia privada y descarte intacto |
| 318 | AssistantModelCompatibilityPolicy, AssistantChannelModelPolicy y adaptadores por capacidad | AssistantSettingsEditor y ajustes de Plataforma | AssistantModelCatalogTests, AssistantProviderAdapterTests y AssistantSettings.test, rotación en vuelo y modelo sin herramientas |
| 321 | WhatsAppFormSendPolicy, WhatsAppConversationsControllerBase y salida existente | SendFormDialog y selector de plantillas | WhatsAppFormSendServiceTests.ReplyLoss y SendFormDialog.test, KAN-667 con dos operadores, cierre de ventana y revocación al confirmar |
| 317 | Versión, IStructuredFormSource, WhatsAppFlowPrefillPolicy, ConversationAgentService. Primero texto, después medios | Editor, detalle de chat y límites de agente | Extender WhatsAppFormSendServiceTests.ChatPrefill y ChatsPage.test, corregir, republicar y repetir confirmación en dos copias |
| 322 | KAN-477 K0, K1 y B1–B6. Preparar el alcance para KAN-803/804 | F1–F3 y BX-Conexion | Prueba Norte y Sur de KAN-784 y AV-10B |
| 319 | E10 B5, ScheduledJobRegistration y ScheduledJobLocks | F4, patrón de ajustes de Plataforma y diálogo con revisión | ScheduledJobClusterTests e I1, dos operadores, mismo vencimiento y horario repetido |
| 323 | B4, B10 y B11, WhatsAppModuleActivationObserver y WhatsAppInboundService | F2 y bandeja autorizada | WhatsAppOrganizationInboundTests y ChatsPage.test, dos reactivaciones y una resolución por entrada |

## Acciones del asistente ✓

Aplicar [0068](../../decisions/0068-acciones-del-asistente.md) y [0074](../../decisions/0074-ia-integral-reportes-y-mcp.md). Cada decisión remite a su fila de Pasos y al contrato anterior. Se conservan acciones y datasets autorizados del área. Estas ampliaciones no dan acceso implícito a secretos, conversaciones o mandatos programados.

| Operación | Acceso y permiso | Acción y confirmación | Lectura y reporte | MCP externo | Prueba |
|---|---|---|---|---|---|
| Borrador de modos | Forms, B2B, forms.manage | Extender la preparación del editor, guardar allí | Modos de versión con forms.read, sin datos de respuestas | No publicar desde la propuesta | 317, lector anterior |
| Publicar | Forms, forms.publish | Confirmación en editor | Estado autorizado de versión | Sin nuevo disparo remoto del canal | 317, pregunta incompatible |
| Proponer y confirmar carga | Participante habilitado del canal y formulario | El modelo propone, el contacto confirma | Solo la respuesta final entra en reportes existentes | Sin suplantar al contacto | 317, botón viejo |
| Leer o descartar carga | WhatsApp, permiso de bandeja y equipo. Valores con formrecords.read, descarte bajo control manual | Sin acción autónoma sobre borradores privados | Sin dataset de carga en curso | Excluido por privacidad | 317, cambio de equipo |
| Previsualizar o enviar | whatsapp.customers o whatsapp.internal y autorizaciones del formulario y número | Operador confirma el envío con costo | Estado de entrega y consumo existente | Sin envío nuevo por máquina | 321, plantilla retirada |
| Configurar o probar IA | assistant.configure o platform.assistant.configure según titular | Solo administrador por credencial y costo | Capacidades autorizadas y gasto existente, sin secretos | Sin redirección de claves | 318, otra organización |
| Consultar, programar y ejecutar | Plataforma, permisos independientes de K1 | Gestión humana por efecto operativo | Historial técnico filtrado, sin dataset de negocio | Excluido por privilegio de operación | 319, operador lector |
| Verificar y borrar catálogo | formcatalogs.manage, motivos filtrados por acceso | Solo humano para el borrado irreversible | Sin divulgar dependencias privadas | Mantener únicamente las capacidades anteriores | 320, historial insuficiente |
| Configurar y probar SQL | externaldatabases.manage y empresa efectiva, o asistencia auditada | Credenciales e identidad solo en configuración | Metadatos autorizados sin filas | Sin publicar credenciales ni SQL | 322, retiro de empresa |
| Consultar SQL | Mandato de lectura aprobado y ámbito vigente | Inicio usa consulta declarada, sin SQL libre | Solo resultados permitidos, sin dataset general del ERP | Sin reexportación automática | 322, revocación |
| Revisar y resolver mensajes | Operador de bandeja y equipo vigentes | Exclusivo del operador, sin bot retroactivo | Estado y motivo autorizados, sin exportar contenido | Sin resolución técnica | 323, doble acción |
| Ver foto | formrecords.read o acceso propio a la respuesta | Sin acción nueva por ser presentación | Fecha del detalle existente | Sin acceso nuevo a archivos | 324, respuesta ajena |

## Qué verificar al arrancar ✓

Contrastar cada fila con el OpenAPI actual, registro de capacidades, permisos efectivos, tableros y estado de transporte en el corte de su entrega. Comprobar las capacidades contratadas de cada proveedor, inventario de referencias históricas, ventanas y retención vigentes. K0 sigue siendo obligatorio para SQL. Si un antecedente ya satisface el caso, conservarlo y completar solo pruebas faltantes.

## Decisiones tomadas

Rigen 317–324. No reabrir los dos modos de túnel, KAN-476, las decisiones de Soporte ni las pantallas del Centro. La aprobación funcional no equivale a la certificación del proveedor.

## Fuera de esta etapa

No se incorpora prellenado automático de bloques, proveedores arbitrarios, SQL libre, publicación autónoma, extracción de metadatos ni un segundo programador de trabajos. Las propuestas del origen ajenas a estas ocho decisiones conservan sus responsables.

## Cómo se cierra ✓

Cada dueño verifica contrato, aislamiento en dos organizaciones y dos empresas, cambio a Personal, revocación con trabajo en vuelo, apagado y retiro del módulo. Probar competencia de dos copias, fallo parcial de Redis, versiones simultáneas, traslado y recuperación por efecto. Comprobar 404 ajeno y 403 por permiso insuficiente. Medir consultas y consumo en reposo. Para interfaz, contrastar las vistas de la entrega con las cuatro marcas a 1440 y 390, comprobar 768 y 320, teclado, lector, ambos idiomas, vacío, fallo, reintento y conflicto sin perder el borrador. La aprobación visual no certifica las traducciones, los proveedores ni la implementación.

Actualizar ficha, matriz, manual y casos del área al implementar. Ejecutar la integración de Meta y de IA solo con autorización y en el hito correspondiente. Los dobles no certifican el proveedor real. Registrar el cierre en la entrega responsable sin repetir verificaciones del bloque anterior.
